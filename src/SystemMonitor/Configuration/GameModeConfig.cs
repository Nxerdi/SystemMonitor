namespace SystemMonitor.Configuration;

/// <summary>
/// Игровой режим. Игры с анти-читом (Dota 2/VAC, EAC, BattlEye) не любят соседей,
/// которые держат кольцевой драйвер для чтения MSR — а именно так LibreHardwareMonitor
/// добывает температуры и мощности CPU. На время игры источник с драйвером
/// выгружается: остаётся нативный слой (загрузка CPU/GPU, частоты, RAM, диски, сеть),
/// он работает через обычные Win32/PDH/NVAPI и драйвера не требует.
/// </summary>
public sealed class GameModeConfig
{
    /// Следить за списком процессов и включать режим автоматически.
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Что делать, пока игра запущена:
    /// "driver" — выгрузить источник с драйвером (по умолчанию),
    /// "pause"  — вообще остановить сбор данных,
    /// "off"    — ничего не делать.
    /// </summary>
    public string Action { get; set; } = GameModeAction.Driver;

    /// Имена процессов без «.exe», регистр не важен.
    public List<string> Processes { get; set; } = new()
    {
        "dota2",
        "cs2",
        "csgo",
        "valorant",
        "valorant-win64-shipping",
        "r5apex",
        "fortniteclient-win64-shipping",
        "rainbowsix",
        "escapefromtarkov",
        "league of legends"
    };

    /// Как часто проверять список процессов, секунд.
    public int PollSeconds { get; set; } = 3;
}

public static class GameModeAction
{
    public const string Driver = "driver";
    public const string Pause = "pause";
    public const string Off = "off";

    public static string Normalize(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        Pause => Pause,
        Off => Off,
        _ => Driver
    };
}
