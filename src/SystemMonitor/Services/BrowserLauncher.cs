using System.Diagnostics;
using SystemMonitor.Services;

namespace SystemMonitor;

public static class BrowserLauncher
{
    public static void Open(string url)
    {
        try
        {
            if (!OperatingSystem.IsWindows()) return;
            // SM_NO_BROWSER=1 (тесты, автоматизация) действует на ВСЕ пути открытия браузера, в том числе запасной путь окна
            if (Environment.GetEnvironmentVariable("SM_NO_BROWSER") == "1") return;
            // ShellExecute из admin-процесса: file:, ms-msdt: и локальные пути запускать нельзя — только веб-ссылки
            if (!IsAllowedUrl(url))
            {
                AppLog.Warn($"browser open rejected (only http/https links): {url}");
                return;
            }
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            AppLog.Info($"browser opened: {url}");
        }
        catch (Exception ex)
        {
            AppLog.Warn($"cannot open browser: {ex.Message}");
        }
    }

    /// Разрешены только абсолютные http/https-ссылки с хостом.
    internal static bool IsAllowedUrl(string? url)
    {
        try
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
            if (!uri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase) &&
                !uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase))
                return false;
            return !string.IsNullOrEmpty(uri.Host);
        }
        catch
        {
            return false;
        }
    }
}
