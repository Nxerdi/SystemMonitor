namespace SystemMonitor.Configuration;

/// <summary>Правила тревог. Хранятся в config.json, редактируются из дашборда.</summary>
public sealed class AlertsConfig
{
    /// Главный выключатель: false — правила не проверяются вовсе.
    public bool Enabled { get; set; } = true;
    /// Общий mute звука (правила продолжают работать, всплывашки и журнал остаются).
    public bool Sound { get; set; } = true;
    public List<AlertRule> Rules { get; set; } = new();

    /// Правила «из коробки» — их видно сразу после первого запуска.
    public static List<AlertRule> Defaults() => new()
    {
        new AlertRule
        {
            Id = "cpu-overheat",
            Name = "Перегрев CPU",
            Metric = "cpu.temperature",
            Condition = AlertCondition.Above,
            Threshold = 90
        }
    };
}

public static class AlertCondition
{
    public const string Above = "above";
    public const string Below = "below";

    public static string Normalize(string? value) =>
        string.Equals(value, Below, StringComparison.OrdinalIgnoreCase) ? Below : Above;
}

public sealed class AlertRule
{
    /// Стабильный id правила; назначается при создании, в URL не экранируется.
    public string Id { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public string Name { get; set; } = "";
    /// Вкладка: "local", id удалённой машины или "*" — любая.
    public string Tab { get; set; } = "local";
    /// Ключ метрики, см. MetricKeys (cpu.temperature, gpu0.hotspot, storage.&lt;id&gt;.temperature…).
    public string Metric { get; set; } = "cpu.temperature";
    /// "above" | "below"
    public string Condition { get; set; } = AlertCondition.Above;
    public double Threshold { get; set; }
    /// Сколько секунд подряд условие должно держаться — защита от одиночного выброса.
    public int ForSeconds { get; set; } = 5;
    /// Гистерезис: тревога снимается, только когда значение ушло за порог на эту величину.
    public double Hysteresis { get; set; } = 3;
    public bool Sound { get; set; } = true;
    /// Путь к .wav; пусто — встроенный сигнал.
    public string SoundFile { get; set; } = "";
    /// Всплывающее уведомление в трее.
    public bool Notify { get; set; } = true;
    /// Повтор сигнала, пока тревога активна, сек; 0 — сработать один раз.
    public int RepeatSeconds { get; set; } = 60;
}
