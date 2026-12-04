using System.Management;
using System.Runtime.Versioning;
using SystemMonitor.Services;

namespace SystemMonitor.Hardware.Native;

/// <summary>
/// Тип носителя без привязки к конкретным моделям: MSFT_PhysicalDisk
/// (root\Microsoft\Windows\Storage) отдаёт MediaType/BusType/SpindleSpeed для
/// любого диска и читается без прав администратора. DeviceId = номер PhysicalDriveN.
/// Если класс недоступен (не Windows, урезанная система) — вызывающий код
/// откатывается к эвристикам по идентификатору и имени.
/// </summary>
[SupportedOSPlatform("windows")]
public static class StorageMedia
{
    // WMI может зависнуть, а For зовёт поток сбора под замком: сканируем в фоне, раз в минуту
    private static readonly BackgroundCache<Dictionary<int, string>> Cache =
        new(new Dictionary<int, string>(), Scan, TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(2));

    /// <summary>"HDD" | "SSD" | "NVMe" | "SCM" или null, если тип неизвестен.</summary>
    public static string? For(int driveIndex) =>
        Cache.Get().TryGetValue(driveIndex, out var m) ? m : null;

    private static Dictionary<int, string> Scan()
    {
        var map = new Dictionary<int, string>();
        using var searcher = new ManagementObjectSearcher(
            new SelectQuery("SELECT DeviceId, MediaType, BusType, SpindleSpeed FROM MSFT_PhysicalDisk"))
        {
            Scope = new ManagementScope(@"\\.\root\Microsoft\Windows\Storage")
        };
        foreach (var o in searcher.Get().Cast<ManagementBaseObject>())
        {
            using (o)
            {
                if (!int.TryParse(o["DeviceId"]?.ToString(), out var index)) continue;
                var media = Classify(
                    ToInt(o["MediaType"]),
                    ToInt(o["BusType"]),
                    ToLong(o["SpindleSpeed"]));
                if (media != null) map[index] = media;
            }
        }
        return map;
    }

    /// MediaType: 3=HDD, 4=SSD, 5=SCM; BusType 17=NVMe. SpindleSpeed 0 у твердотельных,
    /// 0xFFFFFFFF — «неизвестно».
    internal static string? Classify(int? mediaType, int? busType, long? spindleSpeed)
    {
        if (busType == 17) return "NVMe";
        switch (mediaType)
        {
            case 3: return "HDD";
            case 4: return "SSD";
            case 5: return "SCM";
        }
        if (spindleSpeed is > 0 and < 0xFFFFFFFF) return "HDD";
        if (spindleSpeed == 0) return "SSD";
        return null;
    }

    private static int? ToInt(object? v)
    {
        try { return v == null ? null : Convert.ToInt32(v); }
        catch { return null; }
    }

    private static long? ToLong(object? v)
    {
        try { return v == null ? null : Convert.ToInt64(v); }
        catch { return null; }
    }
}
