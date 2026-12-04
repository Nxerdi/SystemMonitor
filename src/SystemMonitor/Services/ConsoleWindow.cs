using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace SystemMonitor.Services;

/// <summary>
/// Окно консоли по требованию. Приложение собрано как WinExe, поэтому при старте
/// с треем консоли нет вообще — не мелькает чёрный прямоугольник. Консоль
/// создаётся только когда её попросили из трея; при запуске из терминала
/// (--no-tray) подцепляемся к консоли родителя, чтобы вывод не пропадал.
/// </summary>
[SupportedOSPlatform("windows")]
public static class ConsoleWindow
{
    [DllImport("kernel32.dll")]
    private static extern IntPtr GetConsoleWindow();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AllocConsole();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AttachConsole(uint processId);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetSystemMenu(IntPtr hWnd, bool revert);

    [DllImport("user32.dll")]
    private static extern bool DeleteMenu(IntPtr hMenu, uint position, uint flags);

    private const uint AttachParentProcess = 0xFFFFFFFF;
    private const int SW_HIDE = 0;
    private const int SW_SHOW = 5;
    private const uint SC_CLOSE = 0xF060;
    private const uint MF_BYCOMMAND = 0x0;

    private static readonly object Gate = new();

    public static bool Exists => GetConsoleWindow() != IntPtr.Zero;

    /// Видима ли консоль сейчас (её отсутствие тоже «не видима»).
    public static bool Visible { get; private set; }

    /// <summary>
    /// Консоль для запуска из терминала: подцепляемся к родительской.
    /// Если вывод уже перенаправлен (пайп, файл, CI) — не трогаем ничего:
    /// своя консоль там означала бы лишнее окно на экране и потерянный редирект.
    /// </summary>
    public static void AttachToTerminal()
    {
        lock (Gate)
        {
            if (Exists) { Visible = true; return; }
            if (Console.IsOutputRedirected) return;
            if (!AttachConsole(AttachParentProcess) && !AllocConsole()) return;
            Rebind();
            Visible = true;
        }
    }

    /// <summary>Показывает консоль, создавая её при первом обращении.</summary>
    public static bool Show()
    {
        lock (Gate)
        {
            if (!Exists)
            {
                if (!AllocConsole()) return false;
                Rebind();
                DisableCloseButton();
                Console.WriteLine("SystemMonitor — окно журнала. Закрывается через меню трея.");
            }
            var hwnd = GetConsoleWindow();
            if (hwnd == IntPtr.Zero) return false;
            _ = ShowWindow(hwnd, SW_SHOW);
            _ = SetForegroundWindow(hwnd);
            Visible = true;
            return true;
        }
    }

    public static void Hide()
    {
        lock (Gate)
        {
            var hwnd = GetConsoleWindow();
            if (hwnd != IntPtr.Zero) _ = ShowWindow(hwnd, SW_HIDE);
            Visible = false;
        }
    }

    /// <returns>true — консоль теперь видна.</returns>
    public static bool Toggle() => Visible ? Hide2() : Show();

    private static bool Hide2()
    {
        Hide();
        return false;
    }

    /// После Alloc/Attach старые дескрипторы недействительны — переоткрываем потоки.
    private static void Rebind()
    {
        try
        {
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });
            Console.SetError(new StreamWriter(Console.OpenStandardError()) { AutoFlush = true });
            Console.OutputEncoding = Encoding.UTF8;
        }
        catch (Exception ex)
        {
            AppLog.Debug($"console rebind failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Крестик консоли убивает процесс целиком — для приложения, живущего в трее,
    /// это ловушка: журнал закрыли, мониторинг молча умер. Оставляем только трей.
    /// </summary>
    private static void DisableCloseButton()
    {
        try
        {
            var hwnd = GetConsoleWindow();
            if (hwnd == IntPtr.Zero) return;
            var menu = GetSystemMenu(hwnd, false);
            if (menu != IntPtr.Zero) _ = DeleteMenu(menu, SC_CLOSE, MF_BYCOMMAND);
        }
        catch (Exception ex)
        {
            AppLog.Debug($"cannot disable console close button: {ex.Message}");
        }
    }
}
