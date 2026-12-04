namespace SystemMonitor.UI;

internal sealed record MonitorInfo(string Id, string Name, int Width, int Height, bool Primary);

internal static class OverlayMonitors
{
    internal static string MonitorName(string deviceName)
    {
        var start = deviceName.Length;
        while (start > 0 && deviceName[start - 1] is >= '0' and <= '9') start--;
        return start < deviceName.Length ? $"Монитор {deviceName[start..]}" : deviceName;
    }

    internal static bool IsValidSetting(string? setting, IReadOnlyList<MonitorInfo> monitors)
        => string.IsNullOrWhiteSpace(setting)
           || string.Equals(setting, "primary", StringComparison.OrdinalIgnoreCase)
           || monitors.Any(m => string.Equals(m.Id, setting, StringComparison.OrdinalIgnoreCase));

    internal static MonitorInfo? Resolve(string? setting, IReadOnlyList<MonitorInfo> monitors)
        => monitors.FirstOrDefault(m => string.Equals(m.Id, setting, StringComparison.OrdinalIgnoreCase))
           ?? monitors.FirstOrDefault(m => m.Primary) ?? monitors.FirstOrDefault();
}
