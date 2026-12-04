using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace SystemMonitor.UI;

/// <summary>
/// Оформление безрамочного окна. Убрав системный заголовок, мы теряем всё, что он
/// давал даром: перетаскивание, изменение размера за края, Aero Snap и разворот
/// двойным кликом. Здесь это возвращается вручную.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class WindowChrome
{
    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    internal const int WM_NCHITTEST = 0x0084;
    internal const int WM_NCCALCSIZE = 0x0083;
    internal const int WM_GETMINMAXINFO = 0x0024;
    internal const int WM_NCLBUTTONDOWN = 0x00A1;
    internal const int WM_INPUTLANGCHANGEREQUEST = 0x0050;
    internal const int WM_INPUTLANGCHANGE = 0x0051;

    // коды зон окна для ответа на WM_NCHITTEST
    internal const int HTCLIENT = 1;
    internal const int HTCAPTION = 2;
    internal const int HTLEFT = 10;
    internal const int HTRIGHT = 11;
    internal const int HTTOP = 12;
    internal const int HTTOPLEFT = 13;
    internal const int HTTOPRIGHT = 14;
    internal const int HTBOTTOM = 15;
    internal const int HTBOTTOMLEFT = 16;
    internal const int HTBOTTOMRIGHT = 17;

    // стили окна: рамку не рисуем, но способности «менять размер» и «разворачиваться»
    // окну нужны — без них не работают Win+стрелки, Aero Snap и системная анимация
    internal const int WS_THICKFRAME = 0x00040000;
    internal const int WS_MAXIMIZEBOX = 0x00010000;
    internal const int WS_MINIMIZEBOX = 0x00020000;

    /// Ширина чувствительной к перетаскиванию рамки, px.
    internal const int ResizeBorder = 6;

    /// <summary>
    /// Забирает ли окно системную рамку себе в ответ на это сообщение.
    /// WM_NCCALCSIZE с wParam=TRUE: если не звать DefWindowProc, а ответить нулём,
    /// в rgrc[0] остаётся прямоугольник окна — клиентской областью становится всё
    /// окно целиком. Иначе система отрезает под рамку по 7 px с каждой стороны
    /// и красит верхнюю полосу цветом заголовка: в тёмном интерфейсе это белая
    /// полоса над шапкой, а у развёрнутого окна — ещё и щели по остальным краям.
    /// При wParam=FALSE в lParam лежит простой RECT — этот случай отдаём системе.
    /// </summary>
    internal static bool ClaimsWholeWindow(int msg, IntPtr wParam)
        => msg == WM_NCCALCSIZE && wParam != IntPtr.Zero;

    /// <summary>
    /// Сообщение о смене раскладки клавиатуры, которое не отдаём WinForms.
    /// WinForms на смену раскладки строит InputLanguageChanged/ChangingEventArgs, а те просят CultureInfo по LCID раскладки.
    /// Пока приложение собиралось с `InvariantGlobalization`, это было CultureNotFoundException при обычном Alt+Shift; перехват
    /// здесь спасал не всегда — DefWindowProc пересылает сообщение дочернему окну WebView2, а оно обычный Control. С 2.4.0
    /// глобализация включена (см. csproj), и перехват остался как защита: само событие нам не нужно, сообщение уходит DefWindowProc.
    /// </summary>
    internal static bool IsInputLanguageMessage(int msg)
        => msg == WM_INPUTLANGCHANGE || msg == WM_INPUTLANGCHANGEREQUEST;

    /// <summary>
    /// Тёмное оформление рамки у DWM: тень и волосяная линия по краю окна
    /// перестают быть светлыми. Атрибут появился в Windows 10 20H1, на более
    /// старых системах вызов возвращает ошибку — она ни на что не влияет.
    /// </summary>
    internal static void UseDarkFrame(IntPtr handle)
    {
        var on = 1;
        _ = DwmSetWindowAttribute(handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref on, sizeof(int));
    }

    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    /// <summary>
    /// Какой зоне окна принадлежит точка. Вызывается из WndProc в ответ на
    /// WM_NCHITTEST: вернув код края, мы говорим Windows «здесь рамка» — и она
    /// сама делает курсор-стрелку и тянет окно.
    /// </summary>
    internal static int HitTest(Rectangle bounds, Point screenPoint, int border = ResizeBorder)
    {
        var left = screenPoint.X <= bounds.Left + border;
        var right = screenPoint.X >= bounds.Right - border;
        var top = screenPoint.Y <= bounds.Top + border;
        var bottom = screenPoint.Y >= bounds.Bottom - border;

        if (top && left) return HTTOPLEFT;
        if (top && right) return HTTOPRIGHT;
        if (bottom && left) return HTBOTTOMLEFT;
        if (bottom && right) return HTBOTTOMRIGHT;
        if (left) return HTLEFT;
        if (right) return HTRIGHT;
        if (top) return HTTOP;
        if (bottom) return HTBOTTOM;
        return HTCLIENT;
    }

    /// <summary>
    /// Отдаёт перетаскивание окна системе: дальше работают и обычное перемещение,
    /// и прилипание к краям экрана (Aero Snap), которое иначе пришлось бы писать самим.
    /// </summary>
    internal static void BeginDrag(IntPtr handle)
    {
        ReleaseCapture();
        SendMessage(handle, WM_NCLBUTTONDOWN, HTCAPTION, IntPtr.Zero);
    }

    /// <summary>
    /// Границы развёрнутого безрамочного окна. Без этого Windows разворачивает его
    /// на весь экран, накрывая панель задач.
    /// </summary>
    internal static void LimitMaximizedToWorkArea(IntPtr lParam, Screen screen)
    {
        var info = Marshal.PtrToStructure<MinMaxInfo>(lParam);
        var work = screen.WorkingArea;
        var full = screen.Bounds;

        info.MaxPosition = new POINT { X = work.Left - full.Left, Y = work.Top - full.Top };
        info.MaxSize = new POINT { X = work.Width, Y = work.Height };
        Marshal.StructureToPtr(info, lParam, false);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo
    {
        public POINT Reserved;
        public POINT MaxSize;
        public POINT MaxPosition;
        public POINT MinTrackSize;
        public POINT MaxTrackSize;
    }
}
