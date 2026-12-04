namespace SystemMonitor.Configuration;

/// <summary>
/// Оверлей поверх игры: второе прозрачное окно с тем же дашбордом (компактная
/// раскладка). Hotkey переключает click-through/редактирование, формат — через
/// "+": "Shift+B", "Ctrl+Alt+O" и т.п. Модификаторы: Shift, Ctrl/Control, Alt, Win.
/// </summary>
public sealed class OverlayConfig
{
    /// <summary>См. <see cref="OverlayDisplayMode"/>.</summary>
    public string DisplayMode { get; set; } = OverlayDisplayMode.Always;
    public string Hotkey { get; set; } = "Shift+B";
    public string Monitor { get; set; } = "primary";
}

/// <summary>
/// Когда показывать оверлей. "off" не создаёт нативное окно вовсе (WebView2
/// не поднимается — экономит память, если оверлей вообще не нужен); "always"
/// и "game-only" держат окно созданным всё время и только переключают его
/// видимость — так hotkey и hover-состояние не приходится поднимать заново
/// при каждом запуске игры.
/// </summary>
public static class OverlayDisplayMode
{
    public const string Always = "always";
    public const string GameOnly = "game-only";
    public const string Off = "off";

    public static bool ShouldShow(string? mode, bool gameDetected) => Normalize(mode) switch
    {
        Off => false,
        GameOnly => gameDetected,
        _ => true
    };

    public static string Normalize(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        GameOnly => GameOnly,
        Off => Off,
        _ => Always
    };
}
