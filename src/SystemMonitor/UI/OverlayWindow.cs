using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Diagnostics;
using Microsoft.Web.WebView2.Core;
using SystemMonitor.Configuration;
using SystemMonitor.Services;

namespace SystemMonitor.UI;

/// <summary>
/// Оверлей поверх игры: второе окно с тем же дашбордом (в компактном режиме —
/// см. web/src, ?overlay=1), поверх экрана, с настоящей попиксельной прозрачностью.
///
/// WebView2 здесь — НЕ дочернее окно, а визуал DirectComposition. Дочерний HWND
/// отдаёт пиксели в перенаправляющую поверхность окна, и альфа по дороге теряется —
/// это доказано измерениями в tools/overlay-spike (полупрозрачная плитка поверх
/// подложки давала неверный цвет). Композиционный контроллер отдаёт содержимое
/// напрямую в дерево визуалов DWM, альфа настоящая по построению.
///
/// Схема: окно с WS_EX_NOREDIRECTIONBITMAP (нет перенаправляющей поверхности —
/// «пустое» окно полностью прозрачно) → IDCompositionDesktopDevice →
/// CreateTargetForHwnd → корневой визуал → CoreWebView2CompositionController.RootVisualTarget.
///
/// Кликопрохождение: одного WS_EX_TRANSPARENT мало — WindowFromPoint возвращал
/// сам оверлей вместо окна снизу. С WS_EX_LAYERED (LWA_ALPHA 255) вместе с
/// NOREDIRECTIONBITMAP рисование не портится, а хит-тест уже проваливается сквозь.
///
/// Hotkey (по умолчанию Shift+B, см. OverlayConfig) снимает/ставит WS_EX_TRANSPARENT —
/// это и есть переключение между «просто показывает» и «можно перетаскивать плитки».
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class OverlayWindow : Form
{
    private const int HotkeyId = 0xB007;

    private readonly string _url;
    private readonly Task _serverReady;
    private readonly AppConfig _config;
    private readonly GameModeService? _gameMode;
    private readonly OverlayBridge? _bridge;
    private (uint Mods, uint Vk)? _hotkey;
    private bool _hotkeyRegistered;
    private CoreWebView2CompositionController? _controller;
    private IntPtr _dcompDevice, _dcompTarget, _dcompVisual;
    private object? _visualRcw; // держим RCW живым — его владелец WebView2

    private bool _editMode;
    // 120 Hz is enough for precise editor movement. Raw mouse input can arrive
    // at 500–1000 Hz; forwarding every sample as a synchronous COM call into
    // WebView2 makes its message pump compete with a running game's input/render loop.
    private static readonly long MinMouseMoveTicks = Stopwatch.Frequency / 120;
    private long _lastMouseMoveTicks;

    public OverlayWindow(AppConfig config, string dashboardUrl, Task serverReady,
                          GameModeService? gameMode = null, OverlayBridge? bridge = null)
    {
        _url = dashboardUrl.Contains('?') ? $"{dashboardUrl}&overlay=1" : $"{dashboardUrl}?overlay=1";
        _serverReady = serverReady;
        _config = config;
        _gameMode = gameMode;
        _bridge = bridge;
        if (_gameMode != null) _gameMode.Changed += ApplyVisibility;
        if (_bridge != null) _bridge.ConfigChanged += ReapplyConfig;

        Text = "System Monitor Overlay";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        PlaceOnMonitor();
        ShowInTaskbar = false;
        TopMost = true;
        MinimizeBox = false;
        MaximizeBox = false;
        BackColor = Color.FromArgb(11, 14, 20); // не виден — при NOREDIRECTIONBITMAP рисует визуал, не форма
    }

    protected override bool ShowWithoutActivation => true;

    internal bool EditMode => _editMode;

    internal static IReadOnlyList<MonitorInfo> Current() => Screen.AllScreens.Select(s =>
        new MonitorInfo(s.DeviceName, OverlayMonitors.MonitorName(s.DeviceName),
            s.Bounds.Width, s.Bounds.Height, s.Primary)).ToArray();

    private void PlaceOnMonitor()
    {
        var screens = Screen.AllScreens;
        var monitor = OverlayMonitors.Resolve(_config.Overlay.Monitor, Current());
        var screen = screens.FirstOrDefault(s => string.Equals(s.DeviceName, monitor?.Id, StringComparison.OrdinalIgnoreCase));
        Bounds = screen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
        UpdateControllerBounds();
        if (IsHandleCreated) OverlayNative.MakeTopMost(Handle);
    }

    private void UpdateControllerBounds()
    {
        if (_controller == null || !IsHandleCreated) return;
        _controller.RasterizationScale = OverlayNative.GetDpiForWindow(Handle) / 96.0;
        _controller.Bounds = new Rectangle(Point.Empty, ClientSize);
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        UpdateControllerBounds();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!IsHandleCreated) return;
        if (!Visible && _editMode) SetEditMode(false);
        if (Visible) OverlayNative.MakeTopMost(Handle);
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= OverlayNative.WS_EX_NOACTIVATE | OverlayNative.WS_EX_TOOLWINDOW
                        | OverlayNative.WS_EX_TOPMOST | OverlayNative.WS_EX_NOREDIRECTIONBITMAP
                        | OverlayNative.WS_EX_LAYERED;
            if (!_editMode) cp.ExStyle |= OverlayNative.WS_EX_TRANSPARENT;
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        OverlayNative.SetLayeredWindowAttributes(Handle, 0, 255, OverlayNative.LWA_ALPHA);
        OverlayNative.MakeTopMost(Handle);
        ReapplyHotkey();
        // видимость — после Show(), которая как раз и создаёт handle: если это
        // делать прямо тут, Hide() дёргает состояние формы посреди её же Show()
        BeginInvoke(new Action(ApplyVisibility));
    }

    private void ReapplyHotkey()
    {
        if (_hotkeyRegistered) { OverlayNative.UnregisterHotKey(Handle, HotkeyId); _hotkeyRegistered = false; }
        _hotkey = OverlayNative.ParseHotkey(_config.Overlay.Hotkey);
        if (_hotkey is not { } hk)
        {
            _bridge?.SetHotkeyStatus(false);
            AppLog.Warn($"overlay: не разобран hotkey '{_config.Overlay.Hotkey}', переключение будет недоступно");
            return;
        }
        _hotkeyRegistered = OverlayNative.RegisterHotKey(Handle, HotkeyId, hk.Mods, hk.Vk);
        var error = _hotkeyRegistered ? 0 : Marshal.GetLastWin32Error();
        _bridge?.SetHotkeyStatus(_hotkeyRegistered, error);
        if (!_hotkeyRegistered)
            AppLog.Warn($"overlay: RegisterHotKey не удался (err={error}) — " +
                        "возможно, комбинация уже занята другим приложением");
        else
            AppLog.Info($"overlay: hotkey зарегистрирован");
    }

    /// <summary>
    /// Прячет/показывает окно по текущему DisplayMode («всегда» / «только в игре») — не создаёт и не закрывает
    /// его: в режиме «только в игре» WebView2 остаётся поднятым, чтобы игра не ждала повторной инициализации
    /// при каждом запуске. Режим "off" окно не прячет, а закрывает целиком (см. ReapplyConfig), а при старте
    /// в этом режиме окно вообще не создаётся (см. TrayApplicationContext).
    /// </summary>
    internal void ApplyVisibility()
    {
        // до создания handle InvokeRequired неоднозначен (может вернуть false и
        // выполниться прямо в вызывающем потоке — а его дёргает GameModeService
        // со своего фонового потока); OnHandleCreated сам вызовет это после себя
        if (!IsHandleCreated) return;
        if (InvokeRequired) { BeginInvoke(new Action(ApplyVisibility)); return; }
        if (IsDisposed) return;
        var shouldShow = OverlayDisplayMode.ShouldShow(_config.Overlay.DisplayMode, _gameMode?.DetectedGame != null);
        if (shouldShow)
        {
            if (!Visible) Show();
            OverlayNative.MakeTopMost(Handle);
        }
        else if (!shouldShow && Visible) Hide();
    }

    /// <summary>Дёргается из /api/overlay через OverlayBridge — новый hotkey и/или режим показа без перезапуска.</summary>
    private void ReapplyConfig()
        => ReapplyConfig(_bridge?.RequestedVersion ?? 0);

    private void ReapplyConfig(long version)
    {
        if (!IsHandleCreated) return;
        if (InvokeRequired) { BeginInvoke(new Action(() => ReapplyConfig(version))); return; }
        if (IsDisposed) return;
        // «Не показывать» — значит выключить совсем: закрываем окно, и вместе с ним WebView2 (его процессы), композицию и хоткей.
        // Раньше окно только пряталось, и всё это продолжало работать. При включении TrayApplicationContext создаст окно заново.
        if (OverlayDisplayMode.Normalize(_config.Overlay.DisplayMode) == OverlayDisplayMode.Off)
        {
            AppLog.Info("overlay: выключен, окно и WebView2 закрываются");
            Close();
            _bridge?.MarkApplied(version);
            return;
        }
        ReapplyHotkey();
        PlaceOnMonitor();
        ApplyVisibility();
        _bridge?.MarkApplied(version);
    }

    // WM_* мыши — свои константы, а не System.Windows.Forms.Message.Msg-хелперы:
    // тех для этих кодов нет, только сырые числа.
    private const int WM_MOUSEMOVE = 0x0200;
    private const int WM_LBUTTONDOWN = 0x0201;
    private const int WM_LBUTTONUP = 0x0202;
    private const int WM_RBUTTONDOWN = 0x0204;
    private const int WM_RBUTTONUP = 0x0205;
    private const int WM_MOUSEWHEEL = 0x020A;

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == OverlayNative.WM_HOTKEY && m.WParam.ToInt32() == HotkeyId)
        {
            ToggleEditMode();
            return;
        }
        if (WindowChrome.IsInputLanguageMessage(m.Msg))
        {
            // как в MainWindow: смену раскладки не отдаём WinForms, иначе в игре
            // Alt+Shift роняет приложение (CultureInfo(1049) в invariant-сборке)
            DefWndProc(ref m);
            return;
        }
        if (m.Msg == WM_LBUTTONDOWN)
            AppLog.Debug($"overlay: WM_LBUTTONDOWN дошёл до окна, editMode={_editMode}");
        // Композиционный WebView2 — не дочернее окно и не получает мышь сам по себе
        // (в отличие от обычного WebView2 с собственным HWND). Пока click-through снят
        // (режим редактирования), мышь достаётся НАШЕМУ окну — и без ручной пересылки
        // через SendMouseInput страница её вообще не увидит: ни клика, ни перетаскивания.
        if (_editMode && _controller != null)
        {
            if (m.Msg == WM_MOUSEMOVE && !ShouldForwardMouseMove()) return;
            if (TryForwardMouse(m.Msg, m.LParam, m.WParam)) return;
        }
        base.WndProc(ref m);
        // Перестановка после обработки WinForms, включая обновление DPI.
        if (m.Msg is 0x007E or 0x02E0 && IsHandleCreated && !IsDisposed)
            BeginInvoke(new Action(() => { if (!IsDisposed) PlaceOnMonitor(); }));
    }

    private bool ShouldForwardMouseMove()
    {
        var now = Stopwatch.GetTimestamp();
        if (now - _lastMouseMoveTicks < MinMouseMoveTicks) return false;
        _lastMouseMoveTicks = now;
        return true;
    }

    private bool TryForwardMouse(int msg, IntPtr lParam, IntPtr wParam)
    {
        CoreWebView2MouseEventKind kind;
        switch (msg)
        {
            case WM_MOUSEMOVE: kind = CoreWebView2MouseEventKind.Move; break;
            case WM_LBUTTONDOWN: kind = CoreWebView2MouseEventKind.LeftButtonDown; break;
            case WM_LBUTTONUP: kind = CoreWebView2MouseEventKind.LeftButtonUp; break;
            case WM_RBUTTONDOWN: kind = CoreWebView2MouseEventKind.RightButtonDown; break;
            case WM_RBUTTONUP: kind = CoreWebView2MouseEventKind.RightButtonUp; break;
            case WM_MOUSEWHEEL: kind = CoreWebView2MouseEventKind.Wheel; break;
            default: return false;
        }

        if (kind == CoreWebView2MouseEventKind.LeftButtonDown) OverlayNative.SetCapture(Handle);
        else if (kind == CoreWebView2MouseEventKind.LeftButtonUp) OverlayNative.ReleaseCapture();

        var lp = lParam.ToInt32();
        var x = unchecked((short)(lp & 0xFFFF));
        var y = unchecked((short)((lp >> 16) & 0xFFFF));
        var wp = wParam.ToInt32();

        var keys = CoreWebView2MouseEventVirtualKeys.None;
        if (kind == CoreWebView2MouseEventKind.Wheel)
        {
            // у WM_MOUSEWHEEL верхние 16 бит wParam — знаковая дельта прокрутки,
            // а координаты в lParam — экранные, не клиентские (отдельная система отсчёта у Win32)
            var screen = PointToScreen(new Point(0, 0));
            var sx = unchecked((short)(lp & 0xFFFF)) - screen.X;
            var sy = unchecked((short)((lp >> 16) & 0xFFFF)) - screen.Y;
            var delta = unchecked((short)((wp >> 16) & 0xFFFF));
            _controller!.SendMouseInput(kind, keys, unchecked((uint)delta), new Point(sx, sy));
            return true;
        }

        if ((wp & 0x0001) != 0) keys |= CoreWebView2MouseEventVirtualKeys.LeftButton;
        if ((wp & 0x0002) != 0) keys |= CoreWebView2MouseEventVirtualKeys.RightButton;
        if ((wp & 0x0004) != 0) keys |= CoreWebView2MouseEventVirtualKeys.Shift;
        if ((wp & 0x0008) != 0) keys |= CoreWebView2MouseEventVirtualKeys.Control;
        if ((wp & 0x0010) != 0) keys |= CoreWebView2MouseEventVirtualKeys.MiddleButton;

        try
        {
            _controller!.SendMouseInput(kind, keys, 0, new Point(x, y));
            if (kind is CoreWebView2MouseEventKind.LeftButtonDown or CoreWebView2MouseEventKind.LeftButtonUp)
                AppLog.Debug($"overlay: mouse {kind} at ({x},{y}) keys={keys}");
        }
        catch (Exception ex)
        {
            AppLog.Error($"overlay: SendMouseInput failed ({kind} at {x},{y})", ex);
        }
        return true;
    }

    internal void ToggleEditMode()
    {
        if (!Visible || !IsHandleCreated || IsDisposed) return;
        SetEditMode(!_editMode);
    }

    private void SetEditMode(bool enabled)
    {
        _editMode = enabled;
        if (!enabled) OverlayNative.ReleaseCapture();
        OverlayNative.SetClickThrough(Handle, !_editMode);
        OverlayNative.MakeTopMost(Handle);
        AppLog.Info($"overlay: режим редактирования {(_editMode ? "включён" : "выключен")}");
        // страница сама не знает о click-through — сообщаем ей, иначе не отличить
        // «заблокировано» от «можно редактировать» на глаз
        try { _controller?.CoreWebView2?.PostWebMessageAsString(_editMode ? "edit-on" : "edit-off"); }
        catch (Exception ex) { AppLog.Debug($"overlay: postWebMessage failed: {ex.Message}"); }
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        _ = InitAsync();
    }

    private async Task InitAsync()
    {
        try
        {
            await _serverReady; // бэкенд ещё не слушает порт в момент создания окна

            if (IsDisposed) return;
            var dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SystemMonitor", "WebView2-overlay");
            var oldDir = Path.Combine(Path.GetTempPath(), "sm-overlay-wv2");
            if (!Directory.Exists(dataDir) && Directory.Exists(oldDir))
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(dataDir)!);
                    Directory.Move(oldDir, dataDir);
                }
                catch (Exception ex) { AppLog.Debug($"overlay: перенос профиля WebView2: {ex.Message}"); }
            }
            Directory.CreateDirectory(dataDir);
            var env = await CoreWebView2Environment.CreateAsync(null, dataDir);

            _controller = await env.CreateCoreWebView2CompositionControllerAsync(Handle);

            var iid = DComp.IID_IDCompositionDesktopDevice;
            var hr = DComp.DCompositionCreateDevice2(IntPtr.Zero, ref iid, out _dcompDevice);
            if (hr != 0) { AppLog.Error($"overlay: DCompositionCreateDevice2 hr=0x{hr:X8}"); return; }

            hr = DComp.CreateTargetForHwnd(_dcompDevice, Handle, true, out _dcompTarget);
            if (hr != 0) { AppLog.Error($"overlay: CreateTargetForHwnd hr=0x{hr:X8}"); return; }

            hr = DComp.CreateVisual(_dcompDevice, out _dcompVisual);
            if (hr != 0) { AppLog.Error($"overlay: CreateVisual hr=0x{hr:X8}"); return; }

            hr = DComp.SetRoot(_dcompTarget, _dcompVisual);
            if (hr != 0) { AppLog.Error($"overlay: SetRoot hr=0x{hr:X8}"); return; }

            _visualRcw = Marshal.GetObjectForIUnknown(_dcompVisual);
            _controller.RootVisualTarget = _visualRcw;
            DComp.Commit(_dcompDevice);

            _controller.BoundsMode = CoreWebView2BoundsMode.UseRawPixels;
            _controller.RasterizationScale = OverlayNative.GetDpiForWindow(Handle) / 96.0;
            _controller.Bounds = new Rectangle(0, 0, ClientSize.Width, ClientSize.Height);
            _controller.DefaultBackgroundColor = Color.Transparent;
            _controller.IsVisible = true;

            var core = _controller.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            // страница монтируется уже после навигации — шлём состояние ещё раз,
            // чтобы не поймать момент, когда обработчик на JS-стороне не успел подписаться
            core.NavigationCompleted += (_, _) =>
            {
                try { core.PostWebMessageAsString(_editMode ? "edit-on" : "edit-off"); }
                catch (Exception ex) { AppLog.Debug($"overlay: initial postWebMessage failed: {ex.Message}"); }
            };
            core.Navigate(_url);
            AppLog.Info($"overlay: WebView2 (composition) поднят, {_url}");
        }
        catch (Exception ex)
        {
            AppLog.Error("overlay: инициализация WebView2 не удалась", ex);
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        if (_gameMode != null) _gameMode.Changed -= ApplyVisibility;
        if (_bridge != null) _bridge.ConfigChanged -= ReapplyConfig;
        if (_hotkeyRegistered) OverlayNative.UnregisterHotKey(Handle, HotkeyId);
        _bridge?.SetHotkeyStatus(null);
        try
        {
            if (_controller != null) { _controller.RootVisualTarget = null; _controller.Close(); }
        }
        catch (Exception ex) { AppLog.Debug($"overlay: close controller: {ex.Message}"); }
        _visualRcw = null;
        DComp.Release(ref _dcompVisual);
        DComp.Release(ref _dcompTarget);
        DComp.Release(ref _dcompDevice);
        base.OnFormClosed(e);
    }
}
