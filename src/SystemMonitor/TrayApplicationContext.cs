using System.Drawing.Drawing2D;
using SystemMonitor.Configuration;
using SystemMonitor.Services;
using SystemMonitor.UI;

namespace SystemMonitor;

/// Всё, что трею нужно снаружи. Параметров стало много — держим их одним объектом.
internal sealed class TrayOptions
{
    public required string Url { get; init; }
    public required Action ExitApp { get; init; }
    public AlertService? Alerts { get; init; }
    public GameModeService? GameMode { get; init; }
    public AppConfig? Config { get; init; }
    /// Завершается, когда HTTP-сервер начал слушать — до этого окну некуда идти.
    public Task? ServerReady { get; init; }
    public Action? SaveConfig { get; init; }
    public OverlayBridge? OverlayBridge { get; init; }
}

internal sealed class TrayApplicationContext : ApplicationContext
{
    private readonly NotifyIcon _icon;
    private readonly ToolStripMenuItem _consoleItem;
    private readonly ToolStripMenuItem _autoStartItem;
    private readonly ToolStripMenuItem _alertSoundItem;
    private readonly ToolStripMenuItem _gameModeItem;
    private readonly string _url;
    private readonly Action _exitApp;
    private readonly AlertService? _alerts;
    private readonly GameModeService? _gameMode;
    private readonly Control _sync;
    private readonly MainWindow? _window;
    private OverlayWindow? _overlay;
    private readonly TrayOptions _options;
    private bool _exiting;
    private bool _consoleVisible;

    public TrayApplicationContext(TrayOptions options)
    {
        _options = options;
        _url = options.Url;
        _exitApp = options.ExitApp;
        _alerts = options.Alerts;
        _gameMode = options.GameMode;
        // контекст создаётся на UI-потоке — этот скрытый control служит маршалёром для тревог
        _sync = new Control();
        _sync.CreateControl();

        var cfg = options.Config;
        if (cfg is { Window.Enabled: true } && options.ServerReady != null)
        {
            _window = new MainWindow(cfg, _url, options.ServerReady, options.SaveConfig ?? (() => { }), AppIcon())
            {
                Balloon = Notify
            };
            if (cfg.Window.ShowOnStart) _window.Show();
        }

        // "off" с самого старта — окно вообще не создаём (WebView2 не поднимается,
        // экономит память); "always"/"game-only" держат его созданным и только
        // переключают видимость, см. OverlayWindow.ApplyVisibility
        if (options.OverlayBridge != null) options.OverlayBridge.ConfigChanged += OnOverlayConfigChanged;
        EnsureOverlay();

        var menu = new ContextMenuStrip();
        _ = menu.Items.Add(new ToolStripMenuItem("Открыть дашборд", null, (_, _) => OpenDashboard()) { Font = new Font("Segoe UI", 9f, FontStyle.Bold) });
        if (_window != null)
        {
            _ = menu.Items.Add(new ToolStripMenuItem("Открыть в браузере", null, (_, _) => BrowserLauncher.Open(_url)));
            _ = menu.Items.Add(new ToolStripMenuItem("Перезагрузить интерфейс", null, (_, _) => _window.ReloadUi(hard: true)));
        }
        // консоли при старте нет вовсе — она создаётся по требованию, см. ConsoleWindow
        _consoleVisible = ConsoleWindow.Visible;
        _consoleItem = new ToolStripMenuItem(_consoleVisible ? "Скрыть журнал" : "Показать журнал", null, (_, _) => ToggleConsole());
        _ = menu.Items.Add(_consoleItem);
        _ = menu.Items.Add(new ToolStripSeparator());
        _autoStartItem = new ToolStripMenuItem("Запускаться при входе в систему", null, (_, _) => ToggleAutoStart())
        {
            CheckOnClick = false
        };
        _ = menu.Items.Add(_autoStartItem);
        _alertSoundItem = new ToolStripMenuItem("Звук тревог", null, (_, _) => ToggleAlertSound());
        _ = menu.Items.Add(_alertSoundItem);
        _gameModeItem = new ToolStripMenuItem("Игровой режим (без драйвера)", null, (_, _) => ToggleGameMode());
        _ = menu.Items.Add(_gameModeItem);
        var overlayMenu = new ToolStripMenuItem("Оверлей");
        var editItem = new ToolStripMenuItem("Режим редактирования", null, (_, _) => _overlay?.ToggleEditMode());
        overlayMenu.DropDownItems.Add(editItem);
        overlayMenu.DropDownItems.Add(new ToolStripSeparator());
        var modes = new[]
        {
            (Mode: OverlayDisplayMode.Always, Text: "Показывать всегда"),
            (Mode: OverlayDisplayMode.GameOnly, Text: "Показывать только в игре"),
            (Mode: OverlayDisplayMode.Off, Text: "Не показывать")
        };
        var modeItems = modes.Select(mode => new ToolStripMenuItem(mode.Text, null, (_, _) =>
        {
            if (cfg == null) return;
            cfg.Overlay.DisplayMode = mode.Mode;
            options.SaveConfig?.Invoke();
            options.OverlayBridge?.NotifyConfigChanged();
        })).ToArray();
        overlayMenu.DropDownItems.AddRange(modeItems);
        void RefreshOverlayItems()
        {
            overlayMenu.Enabled = cfg != null;
            editItem.Text = $"Режим редактирования ({cfg?.Overlay.Hotkey})";
            editItem.Enabled = _overlay is { IsDisposed: false, Visible: true };
            editItem.Checked = _overlay?.EditMode == true;
            for (var i = 0; i < modes.Length; i++)
                modeItems[i].Checked = OverlayDisplayMode.Normalize(cfg?.Overlay.DisplayMode) == modes[i].Mode;
        }
        menu.Items.Add(overlayMenu);
        overlayMenu.DropDownOpening += (_, _) => RefreshOverlayItems();
        menu.Opening += (_, _) => { RefreshAutoStartItem(); RefreshAlertSoundItem(); RefreshGameModeItem(); RefreshOverlayItems(); };
        RefreshAutoStartItem();
        RefreshAlertSoundItem();
        RefreshGameModeItem();
        if (_alerts != null) _alerts.Raised += OnAlert;
        _ = menu.Items.Add(new ToolStripSeparator());
        _ = menu.Items.Add(new ToolStripMenuItem("Выход", null, (_, _) => Exit()));

        _icon = new NotifyIcon
        {
            Icon = AppIcon(),
            Text = "System Monitor",
            ContextMenuStrip = menu,
            Visible = true
        };
        // ЛКМ по значку открывает дашборд — как у любого приложения в трее;
        // журнал остался в меню, он нужен куда реже
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) OpenDashboard();
        };
    }

    private void EnsureOverlay()
    {
        // Существующее окно само подтвердит применение после ReapplyConfig.
        if (_overlay != null) return;
        var version = _options.OverlayBridge?.RequestedVersion ?? 0;
        if (_exiting || _options.Config is not { } cfg || _options.ServerReady == null
            || OverlayDisplayMode.Normalize(cfg.Overlay.DisplayMode) == OverlayDisplayMode.Off)
        {
            _options.OverlayBridge?.MarkApplied(version);
            return;
        }
        OverlayWindow? window = null;
        try
        {
            window = new OverlayWindow(cfg, _url, _options.ServerReady, _gameMode, _options.OverlayBridge);
            _overlay = window;
            window.FormClosed += (_, _) => { if (ReferenceEquals(_overlay, window)) _overlay = null; };
            window.Show();
            window.ApplyVisibility();
        }
        catch (Exception ex)
        {
            window?.Dispose();
            _overlay = null;
            AppLog.Error("overlay: окно не создано", ex);
        }
        finally
        {
            _options.OverlayBridge?.MarkApplied(version);
        }
    }

    // Выключение (режим "off") закрывает окно само (OverlayWindow.ReapplyConfig); здесь — создание при включении.
    private void OnOverlayConfigChanged()
    {
        if (_overlay == null && OverlayDisplayMode.Normalize(_options.Config?.Overlay.DisplayMode) == OverlayDisplayMode.Off)
        {
            _options.OverlayBridge?.MarkApplied(_options.OverlayBridge.RequestedVersion);
            return;
        }
        try
        {
            if (!_exiting && _sync.IsHandleCreated) _sync.BeginInvoke(new Action(EnsureOverlay));
        }
        catch (Exception ex) { AppLog.Debug($"overlay: применение настроек: {ex.Message}"); }
    }

    /// Окно приложения, если оно есть; иначе браузер.
    private void OpenDashboard()
    {
        if (_window != null) _window.ShowWindow();
        else BrowserLauncher.Open(_url);
    }

    private void ToggleConsole()
    {
        _consoleVisible = ConsoleWindow.Toggle();
        _consoleItem.Text = _consoleVisible ? "Скрыть журнал" : "Показать журнал";
    }

    private void RefreshAutoStartItem()
    {
        try
        {
            var st = AutoStart.Query();
            _autoStartItem.Checked = st.Enabled;
            _autoStartItem.ToolTipText = st.Enabled
                ? $"{(st.Mode == AutoStartMode.Task ? "Задача планировщика" : "Ключ Run (HKCU)")}: {st.RegisteredPath}"
                : "Сейчас выключен";
        }
        catch (Exception ex)
        {
            AppLog.Error("autostart query failed", ex);
        }
    }

    private void ToggleAutoStart()
    {
        try
        {
            if (AutoStart.Query().Enabled)
            {
                AutoStart.Disable();
                Notify("Автозапуск выключен");
            }
            else
            {
                var (st, error) = AutoStart.Enable();
                Notify(error == null
                    ? (st.Mode == AutoStartMode.Task
                        ? "Автозапуск включён (задача планировщика, без запроса UAC)"
                        : "Автозапуск включён (ключ Run; при логине возможен запрос UAC)")
                    : $"Не удалось включить автозапуск: {error}");
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("autostart toggle failed", ex);
            Notify("Не удалось изменить автозапуск, подробности в логе");
        }
        RefreshAutoStartItem();
    }

    private void RefreshAlertSoundItem()
    {
        if (_alerts == null)
        {
            _alertSoundItem.Enabled = false;
            return;
        }
        _alertSoundItem.Checked = _alerts.Settings.Sound && _alerts.Settings.Enabled;
        _alertSoundItem.Enabled = _alerts.Settings.Enabled;
        _alertSoundItem.ToolTipText = _alerts.Settings.Enabled
            ? $"Правил: {_alerts.Rules().Count}"
            : "Тревоги выключены в дашборде";
    }

    private void ToggleAlertSound()
    {
        if (_alerts == null) return;
        _alerts.UpdateSettings(null, !_alerts.Settings.Sound);
        RefreshAlertSoundItem();
        if (_alerts.Settings.Sound) _alerts.TestSound();
    }

    private void RefreshGameModeItem()
    {
        if (_gameMode == null)
        {
            _gameModeItem.Enabled = false;
            return;
        }
        _gameModeItem.Checked = _gameMode.Active;
        _gameModeItem.ToolTipText = _gameMode.Active
            ? $"Включён ({_gameMode.Trigger}): драйверный источник выгружен, температуры CPU недоступны"
            : "Выгрузить источник с драйвером — для игр с анти-читом (Dota 2, CS2, EAC)";
    }

    private void ToggleGameMode()
    {
        if (_gameMode == null) return;
        _gameMode.SetManual(!_gameMode.ManualOverride);
        RefreshGameModeItem();
        Notify(_gameMode.Active
            ? "Игровой режим включён: драйвер не используется, температуры CPU будут N/A"
            : "Игровой режим выключен: полный набор датчиков вернулся");
    }

    /// Событие приходит из потока сборщика — всплывашку рисуем на UI-потоке.
    private void OnAlert(Models.AlertEvent ev)
    {
        if (!ev.Notify || ev.State == "repeat") return;
        try
        {
            if (_sync.IsHandleCreated) _sync.BeginInvoke(new Action(() => Notify(ev.Text)));
        }
        catch (Exception ex)
        {
            AppLog.Debug($"alert balloon skipped: {ex.Message}");
        }
    }

    private void Notify(string text)
    {
        try
        {
            _icon.BalloonTipTitle = "System Monitor";
            _icon.BalloonTipText = text;
            _icon.ShowBalloonTip(4000);
        }
        catch { }
    }

    private void Exit()
    {
        _exiting = true;
        if (_options.OverlayBridge != null) _options.OverlayBridge.ConfigChanged -= OnOverlayConfigChanged;
        if (_alerts != null) _alerts.Raised -= OnAlert;
        _icon.Visible = false;
        _window?.CloseForReal();
        _overlay?.Close();
        _sync.Dispose();
        _exitApp();
        Application.Exit();
    }

    /// Иконка приложения из ресурсов exe; если её нет (dev-запуск через dotnet run) — рисуем.
    internal static Icon AppIcon()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exe))
            {
                var icon = Icon.ExtractAssociatedIcon(exe);
                if (icon != null) return icon;
            }
        }
        catch (Exception ex)
        {
            AppLog.Debug($"tray icon from exe unavailable: {ex.Message}");
        }
        return MakeIcon();
    }

    private static Icon MakeIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.FromArgb(11, 14, 20));
            using var pen = new Pen(Color.FromArgb(34, 211, 238), 3f);
            pen.StartCap = LineCap.Round;
            pen.EndCap = LineCap.Round;
            pen.LineJoin = LineJoin.Round;
            g.DrawLines(pen, new[]
            {
                new Point(4, 22), new Point(12, 12), new Point(18, 17), new Point(28, 6)
            });
        }
        return Icon.FromHandle(bmp.GetHicon());
    }
}
