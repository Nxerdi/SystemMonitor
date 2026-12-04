namespace SystemMonitor.Configuration;

public sealed class AppConfig
{
    public ServerConfig Server { get; set; } = new();
    public CollectorConfig Collector { get; set; } = new();
    public ThresholdsConfig Thresholds { get; set; } = new();
    public HistoryConfig History { get; set; } = new();
    public DashboardConfig Dashboard { get; set; } = new();
    public AlertsConfig Alerts { get; set; } = new();
    public GameModeConfig GameMode { get; set; } = new();
    public WindowConfig Window { get; set; } = new();
    public OverlayConfig Overlay { get; set; } = new();
    public List<RemoteConfig> Remotes { get; set; } = new();
    /// Именованные раскладки панели (пресеты): список плиток, который интерфейс умеет применить или открыть отдельной вкладкой.
    public List<DashboardPreset> Presets { get; set; } = new();
    public bool Debug { get; set; }
    public bool RequireElevation { get; set; } = true;
}

public sealed class ServerConfig
{
    public string Host { get; set; } = "127.0.0.1";
    public int Port { get; set; } = 8080;
    public bool OpenBrowser { get; set; } = true;
}

public sealed class CollectorConfig
{
    /// auto | composite | pawn | native | embedded | wmi | mock
    public string Source { get; set; } = "auto";
    public int RefreshIntervalMs { get; set; } = 1000;
    /// Идентификаторы модулей источника pawn, которые не нужно поднимать (например "gpu-nvidia").
    public List<string> DisabledModules { get; set; } = new();
}

public sealed class DashboardPreset
{
    public string Name { get; set; } = "";
    /// Unix-время (секунды) последнего сохранения.
    public long SavedAt { get; set; }
    /// Плитки как их хранит интерфейс: [{id, type, x, y, w, h, tab?}]. Структуру проверяет PresetStore, смысл — интерфейс.
    public System.Text.Json.Nodes.JsonArray Widgets { get; set; } = new();
}

public sealed class RemoteConfig
{
    /// stable tab id ("remote-N"); assigned on first load if absent
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Url { get; set; } = "";
    /// sm — SM-server (протокол SM v1, токен по желанию — только если включён на сервере); lhm — сторонний LibreHardwareMonitor Web Server.
    public string Kind { get; set; } = RemoteKinds.Lhm;
    /// Токен доступа к SM-server (пусто — сервер ключ не требует). Хранится в config.json открытым текстом (файл в профиле пользователя); наружу API его не отдаёт.
    public string Token { get; set; } = "";
}

public static class RemoteKinds
{
    public const string Sm = "sm";
    public const string Lhm = "lhm";

    /// <summary>Неизвестное или пустое значение считается старым форматом (lhm): так читаются конфиги прошлых версий.</summary>
    public static string Normalize(string? kind) =>
        string.Equals(kind?.Trim(), Sm, StringComparison.OrdinalIgnoreCase) ? Sm : Lhm;
}

public sealed class ThresholdsConfig
{
    public RangeConfig Temperature { get; set; } = new(60, 80);
    public RangeConfig Load { get; set; } = new(70, 90);
    public double FanStalledRpm { get; set; } = 200;
}

public sealed class RangeConfig
{
    public RangeConfig() { }
    public RangeConfig(double warning, double critical) { Warning = warning; Critical = critical; }
    public double Warning { get; set; }
    public double Critical { get; set; }
}

public sealed class HistoryConfig
{
    public int DurationMinutes { get; set; } = 60;
    public int MaxPointsPerMetric { get; set; } = 7200;
}

public sealed class DashboardConfig
{
    public string Title { get; set; } = "SYSTEM MONITOR";
    public int DefaultWindowMinutes { get; set; } = 15;
    /// Порядок вкладок компьютеров: manual (перетаскиванием), name, status (онлайн первыми), address. Локальная вкладка всегда первая.
    public string TabSort { get; set; } = TabSortModes.Manual;
}

public static class TabSortModes
{
    public const string Manual = "manual";
    public static readonly string[] All = [Manual, "name", "status", "address"];

    /// Неизвестное значение (опечатка в config.json) — ручной порядок, а не ошибка.
    public static string Normalize(string? mode) =>
        All.FirstOrDefault(m => string.Equals(m, mode?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? Manual;
}

