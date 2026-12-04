using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace SystemMonitor.UI;

/// <summary>
/// Win32 для оверлейного окна. Ничего не требует прав администратора.
/// Перенесено из tools/overlay-spike/Native.cs после живой проверки прозрачности
/// и кликопрохождения (см. ENGINEERING-NOTES.md, раздел «Оверлей»).
/// </summary>
[SupportedOSPlatform("windows")]
internal static class OverlayNative
{
    internal const int WS_EX_LAYERED = 0x00080000;
    internal const int WS_EX_TRANSPARENT = 0x00000020;
    internal const int WS_EX_NOACTIVATE = 0x08000000;
    internal const int WS_EX_TOOLWINDOW = 0x00000080;
    internal const int WS_EX_TOPMOST = 0x00000008;
    internal const int WS_EX_NOREDIRECTIONBITMAP = 0x00200000;

    internal const int GWL_EXSTYLE = -20;
    internal const int LWA_ALPHA = 0x00000002;

    internal static readonly IntPtr HWND_TOPMOST = new(-1);
    internal const uint SWP_NOSIZE = 0x0001;
    internal const uint SWP_NOMOVE = 0x0002;
    internal const uint SWP_NOZORDER = 0x0004;
    internal const uint SWP_NOACTIVATE = 0x0010;
    internal const uint SWP_FRAMECHANGED = 0x0020;

    internal const uint MOD_ALT = 0x0001;
    internal const uint MOD_CONTROL = 0x0002;
    internal const uint MOD_SHIFT = 0x0004;
    internal const uint MOD_WIN = 0x0008;
    /// Без него удержание клавиши сыплет WM_HOTKEY с частотой автоповтора.
    internal const uint MOD_NOREPEAT = 0x4000;
    internal const int WM_HOTKEY = 0x0312;

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool SetLayeredWindowAttributes(IntPtr hWnd, uint crKey, byte bAlpha, int dwFlags);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll")]
    internal static extern uint GetDpiForWindow(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern IntPtr SetCapture(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool ReleaseCapture();

    /// <summary>
    /// Переключение «клики проходят насквозь» без пересоздания окна: WS_EX_TRANSPARENT
    /// проверяется системой на каждом hit-test, достаточно снять/поставить бит.
    /// SWP_FRAMECHANGED просит пересчитать неклиентскую область.
    /// </summary>
    internal static void SetClickThrough(IntPtr hWnd, bool on)
    {
        var ex = GetWindowLong(hWnd, GWL_EXSTYLE);
        var next = on ? ex | WS_EX_TRANSPARENT : ex & ~WS_EX_TRANSPARENT;
        if (next == ex) return;
        SetWindowLong(hWnd, GWL_EXSTYLE, next);
        SetWindowPos(hWnd, IntPtr.Zero, 0, 0, 0, 0,
            SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
    }

    /// <summary>Поднять поверх всех, не забирая фокус.</summary>
    internal static void MakeTopMost(IntPtr hWnd)
        => SetWindowPos(hWnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);

    /// <summary>"Shift+B" -> (MOD_SHIFT, 'B'). null при непонятной строке.</summary>
    internal static (uint Mods, uint Vk)? ParseHotkey(string? spec)
    {
        if (string.IsNullOrWhiteSpace(spec)) return null;
        var parts = spec.Split('+', StringSplitOptions.TrimEntries);
        if (parts.Any(string.IsNullOrEmpty)) return null;

        uint mods = 0;
        var keyPart = parts[^1];
        foreach (var p in parts[..^1])
        {
            var modifier = p.ToLowerInvariant() switch
            {
                "shift" => MOD_SHIFT,
                "ctrl" or "control" => MOD_CONTROL,
                "alt" => MOD_ALT,
                "win" => MOD_WIN,
                _ => 0u
            };
            if (modifier == 0) return null;
            mods |= modifier;
        }
        var key = keyPart.ToUpperInvariant();
        uint vk;
        var functionKey = key.Length is 2 or 3 && key[0] == 'F'
            && int.TryParse(key.AsSpan(1), out var number) && number is >= 1 and <= 24
            && key == $"F{number}";
        if (functionKey) vk = 0x70u + uint.Parse(key.AsSpan(1)) - 1;
        else if (key.Length == 1 && (key[0] is >= 'A' and <= 'Z' or >= '0' and <= '9')) vk = key[0];
        else vk = key switch
        {
            "INSERT" => 0x2D, "DELETE" => 0x2E, "HOME" => 0x24, "END" => 0x23,
            "PAGEUP" => 0x21, "PAGEDOWN" => 0x22, _ => 0
        };
        if (vk == 0 || (mods == 0 && !functionKey)) return null;
        return (mods | MOD_NOREPEAT, vk);
    }
}

/// <summary>
/// Минимальный интероп DirectComposition: устройство, цель для HWND и визуал —
/// больше ничего не нужно, WebView2 в композиционном режиме сам подвешивает своё
/// дерево визуалов под наш визуал. Методы — по индексам vtable (calli): у
/// IDCompositionDevice2 21 метод, описывать все ради четырёх вызовов незачем.
/// Перенесено из tools/overlay-spike/DComp.cs.
/// </summary>
[SupportedOSPlatform("windows")]
internal static unsafe class DComp
{
    [DllImport("dcomp.dll")]
    internal static extern int DCompositionCreateDevice2(IntPtr renderingDevice, ref Guid iid, out IntPtr device);

    internal static Guid IID_IDCompositionDesktopDevice = new("5f4633fe-1e08-4cb8-8c75-ce24333f5602");

    private const int SlotCommit = 3;
    private const int SlotCreateVisual = 6;
    private const int SlotCreateTargetForHwnd = 24;
    private const int SlotSetRoot = 3;

    private static void* Slot(IntPtr obj, int index) => (*(void***)obj)[index];

    internal static int Commit(IntPtr device)
        => ((delegate* unmanaged[Stdcall]<IntPtr, int>)Slot(device, SlotCommit))(device);

    internal static int CreateVisual(IntPtr device, out IntPtr visual)
    {
        IntPtr v;
        var hr = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)Slot(device, SlotCreateVisual))(device, &v);
        visual = hr == 0 ? v : IntPtr.Zero;
        return hr;
    }

    internal static int CreateTargetForHwnd(IntPtr device, IntPtr hwnd, bool topmost, out IntPtr target)
    {
        IntPtr t;
        var hr = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int, IntPtr*, int>)
            Slot(device, SlotCreateTargetForHwnd))(device, hwnd, topmost ? 1 : 0, &t);
        target = hr == 0 ? t : IntPtr.Zero;
        return hr;
    }

    internal static int SetRoot(IntPtr target, IntPtr visual)
        => ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)Slot(target, SlotSetRoot))(target, visual);

    internal static void Release(ref IntPtr p)
    {
        if (p == IntPtr.Zero) return;
        Marshal.Release(p);
        p = IntPtr.Zero;
    }
}
