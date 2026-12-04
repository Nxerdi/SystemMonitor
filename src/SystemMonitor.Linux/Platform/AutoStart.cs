using System.Text;

namespace SystemMonitor.Services;

/// <summary>Способ, которым обеспечен автозапуск.</summary>
public enum AutoStartMode
{
    None,
    /// <summary>Файл ~/.config/autostart/systemmonitor.desktop (стандарт XDG: GNOME, KDE, XFCE, Cinnamon, MATE…).</summary>
    Desktop,
}

public sealed record AutoStartStatus(bool Enabled, AutoStartMode Mode, string? RegisteredPath, string ExePath, bool PathMatches);

/// <summary>
/// Автозапуск при входе в графическую сессию через XDG autostart. Приложение стартует в фоне без окна (--no-browser);
/// окно открывается ярлыком «System Monitor» в меню приложений. Все операции терпимы к ошибкам.
/// </summary>
public static class AutoStart
{
    public const string FileName = "systemmonitor.desktop";

    public static string ExePath => Environment.ProcessPath ?? "";

    internal static string AutostartDir(string? configHome = null)
    {
        var home = configHome ?? Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        if (string.IsNullOrWhiteSpace(home) || !Path.IsPathRooted(home)) home = Path.Combine(LinuxPaths.Home(), ".config");
        return Path.Combine(home, "autostart");
    }

    internal static string FilePath(string? configHome = null) => Path.Combine(AutostartDir(configHome), FileName);

    public static AutoStartStatus Query(string? configHome = null)
    {
        var exe = ExePath;
        var path = FilePath(configHome);
        if (!File.Exists(path)) return new AutoStartStatus(false, AutoStartMode.None, null, exe, true);
        var registered = ParseExec(File.ReadAllText(path));
        var matches = registered != null && string.Equals(registered, exe, StringComparison.Ordinal);
        return new AutoStartStatus(true, AutoStartMode.Desktop, registered, exe, matches);
    }

    public static (AutoStartStatus Status, string? Error) Enable(string? configHome = null, string? exePath = null)
    {
        var exe = exePath ?? ExePath;
        if (string.IsNullOrWhiteSpace(exe) || Path.GetFileNameWithoutExtension(exe) == "dotnet")
            return (Query(configHome), "не удалось определить путь к приложению (запуск через dotnet run?)");
        try
        {
            Directory.CreateDirectory(AutostartDir(configHome));
            File.WriteAllText(FilePath(configHome), BuildDesktopFile(exe), new UTF8Encoding(false));
            return (Query(configHome), null);
        }
        catch (Exception ex)
        {
            AppLog.Warn($"autostart enable failed: {ex.Message}");
            return (Query(configHome), ex.Message);
        }
    }

    public static AutoStartStatus Disable(string? configHome = null)
    {
        try { File.Delete(FilePath(configHome)); }
        catch (Exception ex) { AppLog.Warn($"autostart disable failed: {ex.Message}"); }
        return Query(configHome);
    }

    /// <summary>Приложение могли переставить в другой каталог: если автозапуск включён, но путь устарел — поправить.</summary>
    public static void RefreshPathIfNeeded()
    {
        var st = Query();
        if (st.Enabled && !st.PathMatches) Enable();
    }

    internal static string BuildDesktopFile(string exe) =>
        "[Desktop Entry]\n" +
        "Type=Application\n" +
        "Name=System Monitor\n" +
        "Comment=Мониторинг датчиков и нагрузки\n" +
        $"Exec={QuoteExec(exe)} --no-browser\n" +
        "Icon=systemmonitor\n" +
        "Terminal=false\n" +
        "NoDisplay=true\n" +
        "X-GNOME-Autostart-enabled=true\n";

    private const string ExecSpecials = " \t\n\"'\\><~|&;$*?#()`";

    /// <summary>Экранирование пути для поля Exec по спецификации Desktop Entry: кавычки обязательны, если есть пробелы или спецсимволы.</summary>
    internal static string QuoteExec(string path)
    {
        if (!path.Any(c => ExecSpecials.Contains(c))) return path;
        var sb = new StringBuilder("\"");
        foreach (var c in path)
        {
            if (c is '"' or '`' or '$' or '\\') sb.Append('\\');
            sb.Append(c);
        }
        return sb.Append('"').ToString();
    }

    internal static string? ParseExec(string desktopFile)
    {
        foreach (var raw in desktopFile.Split('\n'))
        {
            var line = raw.Trim();
            if (!line.StartsWith("Exec=", StringComparison.Ordinal)) continue;
            var cmd = line[5..].Trim();
            if (cmd.StartsWith('"'))
            {
                var sb = new StringBuilder();
                for (var i = 1; i < cmd.Length; i++)
                {
                    if (cmd[i] == '\\' && i + 1 < cmd.Length) { sb.Append(cmd[++i]); continue; }
                    if (cmd[i] == '"') break;
                    sb.Append(cmd[i]);
                }
                return sb.ToString();
            }
            var space = cmd.IndexOf(' ');
            return space < 0 ? cmd : cmd[..space];
        }
        return null;
    }
}
