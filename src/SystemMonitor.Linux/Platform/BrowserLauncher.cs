using System.Diagnostics;
using SystemMonitor.Services;

namespace SystemMonitor;

/// <summary>
/// «Окно» приложения на Linux — браузер. Если установлен Chromium-совместимый, открываем в режиме приложения
/// (отдельное окно без вкладок и адресной строки, как у Windows-версии), иначе — браузер по умолчанию через xdg-open.
/// </summary>
public static class BrowserLauncher
{
    private static readonly string[] ChromiumFamily =
    {
        "chromium", "chromium-browser", "google-chrome", "google-chrome-stable", "brave-browser", "microsoft-edge", "vivaldi", "opera",
    };

    public static void Open(string url, bool appWindow = true)
    {
        try
        {
            // SM_NO_BROWSER=1 (тесты, автоматизация) действует на все пути открытия браузера
            if (Environment.GetEnvironmentVariable("SM_NO_BROWSER") == "1") return;

            var psi = appWindow ? ChromiumAppStart(url) : null;
            psi ??= DefaultBrowserStart(url);
            if (psi == null)
            {
                AppLog.Warn($"no browser launcher found (xdg-open, chromium); open {url} manually");
                return;
            }
            Process.Start(psi)?.Dispose();
            AppLog.Info($"browser opened: {url} via {psi.FileName}");
        }
        catch (Exception ex)
        {
            AppLog.Warn($"cannot open browser: {ex.Message}");
        }
    }

    /// <summary>Есть ли куда выводить окно: без DISPLAY/WAYLAND_DISPLAY (SSH, служба) браузер не открываем.</summary>
    public static bool HasGraphicalSession() =>
        !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")) ||
        !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"));

    internal static ProcessStartInfo? ChromiumAppStart(string url)
    {
        var browser = FindInPath(ChromiumFamily);
        if (browser == null) return null;
        var psi = new ProcessStartInfo(browser) { UseShellExecute = false };
        psi.ArgumentList.Add($"--app={url}");
        psi.ArgumentList.Add("--class=SystemMonitor");
        // свой профиль: окно приложения не зависит от настроек и расширений основного браузера
        psi.ArgumentList.Add($"--user-data-dir={Path.Combine(LinuxPaths.Home(), ".local", "share", "systemmonitor", "browser")}");
        psi.ArgumentList.Add("--no-first-run");
        psi.ArgumentList.Add("--no-default-browser-check");
        return psi;
    }

    internal static ProcessStartInfo? DefaultBrowserStart(string url)
    {
        var opener = FindInPath(new[] { "xdg-open", "gio", "sensible-browser" });
        if (opener == null) return null;
        var psi = new ProcessStartInfo(opener) { UseShellExecute = false };
        if (Path.GetFileName(opener) == "gio") psi.ArgumentList.Add("open");
        psi.ArgumentList.Add(url);
        return psi;
    }

    internal static string? FindInPath(IEnumerable<string> names)
    {
        var dirs = (Environment.GetEnvironmentVariable("PATH") ?? "/usr/bin:/bin")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        foreach (var name in names)
            foreach (var dir in dirs)
            {
                var full = Path.Combine(dir, name);
                if (File.Exists(full)) return full;
            }
        return null;
    }
}
