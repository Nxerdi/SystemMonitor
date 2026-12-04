using System.Runtime.Versioning;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using SystemMonitor.Configuration;
using SystemMonitor.Services;

namespace SystemMonitor.UI;

/// <summary>
/// Окно приложения: Chromium (WebView2) во весь клиентский прямоугольник.
/// Тот же приём, что у Discord — веб-интерфейс в нативной оболочке, без вкладок,
/// без адресной строки и без чужих кук. Крестик прячет окно в трей.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class MainWindow : Form
{
    private readonly AppConfig _config;
    private readonly string _url;
    private readonly Action _saveConfig;
    private readonly WebView2 _web = new() { Dock = DockStyle.Fill };
    private readonly Task _serverReady;

    private bool _ready;
    private bool _initStarted;
    private bool _exiting;

    /// Показывать ли подсказку «свернулось в трей» — только при первом закрытии.
    public Action<string>? Balloon { get; set; }
    private bool _trayHintShown;

    public MainWindow(AppConfig config, string url, Task serverReady, Action saveConfig, Icon? icon)
    {
        _config = config;
        _url = url;
        _saveConfig = saveConfig;
        _serverReady = serverReady;

        Text = string.IsNullOrWhiteSpace(config.Dashboard.Title) ? "System Monitor" : config.Dashboard.Title;
        if (icon != null) Icon = icon;
        StartPosition = FormStartPosition.Manual;
        MinimumSize = new Size(880, 560);
        BackColor = Color.FromArgb(11, 14, 20);   // цвет фона дашборда: без белой вспышки при старте
        // системного заголовка нет — свою полосу с кнопками рисует сам дашборд
        FormBorderStyle = FormBorderStyle.None;
        ApplyGeometry();
        UpdateResizeMargin();
        KeyPreview = true;

        Controls.Add(_web);
        _web.DefaultBackgroundColor = BackColor;
    }

    /// <summary>
    /// Рамки нет, но окно должно уметь меняться в размерах и разворачиваться:
    /// без этих стилей не работают Win+стрелки, Aero Snap и системная анимация.
    /// </summary>
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.Style |= WindowChrome.WS_THICKFRAME | WindowChrome.WS_MAXIMIZEBOX | WindowChrome.WS_MINIMIZEBOX;
            return cp;
        }
    }

    /// <summary>
    /// Полоска вокруг WebView2, за которую можно тянуть край окна. WebView2 —
    /// отдельное дочернее окно и все клики забирает себе, поэтому «рамку» ему
    /// оставляют отступом формы. У развёрнутого окна тянуть нечего.
    /// </summary>
    private void UpdateResizeMargin()
    {
        var b = WindowState == FormWindowState.Maximized ? 0 : WindowChrome.ResizeBorder;
        Padding = new Padding(b);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        WindowChrome.UseDarkFrame(Handle);   // тень и линия по краю — тёмные, не системные светлые
    }

    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case WindowChrome.WM_NCHITTEST when WindowState != FormWindowState.Maximized:
            {
                base.WndProc(ref m);
                // край окна перебиваем только там, где система решила «клиентская часть»
                if ((int)m.Result == WindowChrome.HTCLIENT)
                {
                    var p = new Point((short)(long)m.LParam, (short)((long)m.LParam >> 16));
                    m.Result = WindowChrome.HitTest(Bounds, p);
                }
                return;
            }
            case WindowChrome.WM_GETMINMAXINFO:
                WindowChrome.LimitMaximizedToWorkArea(m.LParam, Screen.FromControl(this));
                return;
            case var msg when WindowChrome.IsInputLanguageMessage(msg):
                // смену раскладки обрабатывает система, а не WinForms: его событие
                // просит культуру по LCID, которой нет в invariant-сборке (см. WindowChrome)
                DefWndProc(ref m);
                return;
            case var msg when WindowChrome.ClaimsWholeWindow(msg, m.WParam):
                // клиентская область — весь прямоугольник окна: системную рамку
                // (её верхнюю полосу Windows красит цветом заголовка) забираем себе
                m.Result = IntPtr.Zero;
                return;
        }
        base.WndProc(ref m);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        UpdateResizeMargin();
        PostWindowState();
    }

    /// <summary>
    /// WebView2 создаётся строго на UI-потоке (STA), иначе COM отвечает
    /// RPC_E_CHANGED_MODE. OnLoad — первое место, где это гарантировано:
    /// в конструкторе дескриптора ещё нет, и Invoke уехал бы в пул.
    /// </summary>
    protected override async void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        if (_initStarted) return;
        _initStarted = true;
        try
        {
            // сервер поднимается параллельно — навигация только когда он ответил
            await _serverReady;
            await InitAsync();
        }
        catch (Exception ex)
        {
            AppLog.Error("app window init failed", ex);
        }
    }

    private async Task InitAsync()
    {
        try
        {
            // профиль рядом с остальными данными пользователя, а не в папке установки
            var dataDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SystemMonitor", "WebView2");
            Directory.CreateDirectory(dataDir);

            var env = await CoreWebView2Environment.CreateAsync(null, dataDir);
            await _web.EnsureCoreWebView2Async(env);

            var core = _web.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = true;
            core.Settings.AreDevToolsEnabled = true;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsSwipeNavigationEnabled = false;
            core.Settings.IsPasswordAutosaveEnabled = false;
            core.Settings.IsGeneralAutofillEnabled = false;
            // внешние ссылки (если появятся) открываем в системном браузере, а не внутри окна
            core.NewWindowRequested += (_, e) =>
            {
                e.Handled = true;
                BrowserLauncher.Open(e.Uri);
            };
            // заголовок окна нарисован в дашборде — оттуда приходят команды кнопок
            core.WebMessageReceived += OnWebMessage;

            _web.ZoomFactor = Math.Clamp(_config.Window.Zoom, 0.5, 3.0);
            _ready = true;
            core.Navigate(_url);
            AppLog.Info($"app window ready (WebView2 {CoreWebView2Environment.GetAvailableBrowserVersionString()})");
        }
        catch (Exception ex)
        {
            AppLog.Error("WebView2 unavailable, falling back to browser", ex);
            SafeInvoke(() =>
            {
                Hide();
                Balloon?.Invoke("Не удалось открыть окно приложения — дашборд открыт в браузере");
                BrowserLauncher.Open(_url);
            });
        }
    }

    /// <summary>
    /// Команды от своей титульной полосы. Формат нарочно простейший — строка:
    /// разбирать JSON ради четырёх кнопок незачем.
    /// </summary>
    private void OnWebMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        string message;
        try { message = e.TryGetWebMessageAsString() ?? ""; }
        catch { return; }   // страница прислала не строку — не наше сообщение

        switch (message)
        {
            case "window:drag":
                // отдаём перетаскивание системе: заодно получаем Aero Snap
                WindowChrome.BeginDrag(Handle);
                break;
            case "window:minimize":
                WindowState = FormWindowState.Minimized;
                break;
            case "window:maximize":
                WindowState = WindowState == FormWindowState.Maximized
                    ? FormWindowState.Normal
                    : FormWindowState.Maximized;
                break;
            case "window:close":
                Close();    // прячется в трей, см. OnFormClosing
                break;
            case "window:state":
                PostWindowState();
                break;
        }
    }

    /// Сообщает странице, развёрнуто ли окно — чтобы она рисовала верную иконку кнопки.
    private void PostWindowState()
    {
        if (!_ready) return;
        try
        {
            _web.CoreWebView2.PostWebMessageAsString(
                WindowState == FormWindowState.Maximized ? "window:maximized:1" : "window:maximized:0");
        }
        catch (Exception ex)
        {
            AppLog.Debug($"cannot post window state: {ex.Message}");
        }
    }

    /// <summary>Перезагрузка интерфейса; hard=true — минуя кэш (после обновления версии).</summary>
    public void ReloadUi(bool hard = false)
    {
        if (!_ready) return;
        try
        {
            if (hard) _web.CoreWebView2.ExecuteScriptAsync("location.reload(true)");
            else _web.CoreWebView2.Reload();
        }
        catch (Exception ex)
        {
            AppLog.Debug($"reload failed: {ex.Message}");
        }
    }

    public void ShowWindow()
    {
        SafeInvoke(() =>
        {
            Show();
            if (WindowState == FormWindowState.Minimized)
                WindowState = _config.Window.Maximized ? FormWindowState.Maximized : FormWindowState.Normal;
            Activate();
            BringToFront();
        });
    }

    /// <summary>Закрыть по-настоящему (выход из программы), а не спрятать.</summary>
    public void CloseForReal()
    {
        _exiting = true;
        SafeInvoke(Close);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // сохраняем геометрию до скрытия: у скрытой формы Bounds уже не те
        CaptureGeometry();
        _saveConfig();

        if (!_exiting && _config.Window.CloseToTray && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            if (!_trayHintShown)
            {
                _trayHintShown = true;
                Balloon?.Invoke("Программа продолжает работать в трее. Выход — через меню значка.");
            }
            return;
        }
        base.OnFormClosing(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        switch (e.KeyCode)
        {
            case Keys.F5:
                ReloadUi(e.Shift || e.Control);
                e.Handled = true;
                break;
            case Keys.R when e.Control:
                ReloadUi(e.Shift);
                e.Handled = true;
                break;
            case Keys.F12:
                if (_ready) _web.CoreWebView2.OpenDevToolsWindow();
                e.Handled = true;
                break;
            case Keys.Oemplus or Keys.Add when e.Control:
                SetZoom(_web.ZoomFactor + 0.1);
                e.Handled = true;
                break;
            case Keys.OemMinus or Keys.Subtract when e.Control:
                SetZoom(_web.ZoomFactor - 0.1);
                e.Handled = true;
                break;
            case Keys.D0 or Keys.NumPad0 when e.Control:
                SetZoom(1.0);
                e.Handled = true;
                break;
            case Keys.Escape when WindowState == FormWindowState.Maximized:
                break;
        }
        base.OnKeyDown(e);
    }

    private void SetZoom(double value)
    {
        if (!_ready) return;
        var z = Math.Clamp(Math.Round(value, 2), 0.5, 3.0);
        _web.ZoomFactor = z;
        _config.Window.Zoom = z;
    }

    private void ApplyGeometry()
    {
        var w = _config.Window;
        var size = new Size(Math.Max(MinimumSize.Width, w.Width), Math.Max(MinimumSize.Height, w.Height));
        var bounds = w.X is { } x && w.Y is { } y
            ? new Rectangle(x, y, size.Width, size.Height)
            : CenteredOnPrimary(size);

        // окно могло остаться на отключённом мониторе — возвращаем на видимый экран
        if (!Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(bounds)))
            bounds = CenteredOnPrimary(size);

        Bounds = bounds;
        if (w.Maximized) WindowState = FormWindowState.Maximized;
    }

    private static Rectangle CenteredOnPrimary(Size size)
    {
        var area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
        return new Rectangle(
            area.X + Math.Max(0, (area.Width - size.Width) / 2),
            area.Y + Math.Max(0, (area.Height - size.Height) / 2),
            size.Width, size.Height);
    }

    private void CaptureGeometry()
    {
        try
        {
            var w = _config.Window;
            w.Maximized = WindowState == FormWindowState.Maximized;
            // у развёрнутого/свёрнутого окна нормальные размеры лежат в RestoreBounds
            var b = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            if (b.Width > 0 && b.Height > 0)
            {
                w.X = b.X;
                w.Y = b.Y;
                w.Width = b.Width;
                w.Height = b.Height;
            }
        }
        catch (Exception ex)
        {
            AppLog.Debug($"cannot capture window geometry: {ex.Message}");
        }
    }

    private void SafeInvoke(Action action)
    {
        try
        {
            if (IsDisposed) return;
            if (InvokeRequired) BeginInvoke(action);
            else action();
        }
        catch (ObjectDisposedException) { }
        catch (InvalidOperationException) { /* окно ещё без дескриптора */ }
    }
}
