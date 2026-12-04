namespace SystemMonitor;

/// <summary>Где на Linux лежат настройки и журнал: каталоги XDG в профиле пользователя, а не рядом с исполняемым файлом (он в /opt и только для чтения).</summary>
public sealed record LinuxPaths(string Config, string LogDir)
{
    public static LinuxPaths Resolve(string? configOverride = null)
    {
        var configHome = Env("XDG_CONFIG_HOME") ?? Path.Combine(Home(), ".config");
        var stateHome = Env("XDG_STATE_HOME") ?? Path.Combine(Home(), ".local", "state");
        var config = configOverride ?? Path.Combine(configHome, "systemmonitor", "config.json");
        var logs = Path.Combine(stateHome, "systemmonitor", "logs");
        return new LinuxPaths(config, logs);
    }

    internal static string Home()
    {
        var home = Environment.GetEnvironmentVariable("HOME");
        if (!string.IsNullOrWhiteSpace(home)) return home;
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return string.IsNullOrWhiteSpace(profile) ? Path.GetTempPath() : profile;
    }

    /// Каталог из переменной XDG: по спецификации годится только абсолютный путь.
    private static string? Env(string name)
    {
        var v = Environment.GetEnvironmentVariable(name);
        return !string.IsNullOrWhiteSpace(v) && Path.IsPathRooted(v) ? v : null;
    }
}
