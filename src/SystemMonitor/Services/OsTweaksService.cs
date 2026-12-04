namespace SystemMonitor.Services;

/// <summary>
/// Кэширует OsTweaks.Query() — опрос трогает WMI и спавнит powershell.exe для
/// Memory Compression, дёргать его на каждый чих незачем: эти настройки меняются
/// вручную и редко.
/// </summary>
public sealed class OsTweaksService
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(30);
    private readonly object _gate = new();
    private OsTweaksStatus? _cached;
    private DateTime _cachedAt = DateTime.MinValue;

    public OsTweaksStatus Get(bool refresh = false)
    {
        lock (_gate)
        {
            if (!refresh && _cached != null && DateTime.UtcNow - _cachedAt < CacheTtl)
                return _cached;

            _cached = OperatingSystem.IsWindows() ? OsTweaks.Query() : OsTweaksStatus.Unsupported;
            _cachedAt = DateTime.UtcNow;
            return _cached;
        }
    }
}
