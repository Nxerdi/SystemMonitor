namespace SystemMonitor.Models;

/// <summary>Одно событие тревоги: взвелась, повторилась или снялась.</summary>
public sealed class AlertEvent
{
    public long Id { get; set; }
    public string RuleId { get; set; } = "";
    public string Name { get; set; } = "";
    public string Tab { get; set; } = "";
    public string TabName { get; set; } = "";
    public string Metric { get; set; } = "";
    public string MetricLabel { get; set; } = "";
    public string Unit { get; set; } = "";
    /// "above" | "below"
    public string Condition { get; set; } = "";
    public double Threshold { get; set; }
    public double? Value { get; set; }
    /// "fired" | "repeat" | "cleared"
    public string State { get; set; } = "";
    public long Timestamp { get; set; }
    /// Показывать всплывашку в трее (копия флага правила).
    public bool Notify { get; set; }
    /// Готовая строка для всплывашки в трее и журнала.
    public string Text { get; set; } = "";
}
