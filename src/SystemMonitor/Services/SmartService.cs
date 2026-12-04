using System.Collections.Concurrent;
using SystemMonitor.Hardware.Smart;
using SystemMonitor.Models;
using SystemMonitor.Monitoring;

namespace SystemMonitor.Services;

/// <summary>
/// SMART-детали дисков. Локально (с правами администратора) — полная таблица
/// ATA-атрибутов из root\WMI (MSStorageDriver_FailurePredict*). Там, где ATA-атрибутов
/// нет (NVMe, отсутствие прав, удалённые вкладки) — деградация до набора сенсоров,
/// которые уже пришли от LHM. Опрос WMI медленный, поэтому результат кэшируется.
/// </summary>
public sealed class SmartService
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(60);

    private readonly TabRegistry _tabs;
    private readonly RuntimeInfo _runtime;
    private readonly WindowsAtaReader _ata = new();
    private readonly ConcurrentDictionary<string, (DateTime At, SmartReport Report)> _cache = new();

    public SmartService(TabRegistry tabs, RuntimeInfo runtime)
    {
        _tabs = tabs;
        _runtime = runtime;
    }

    /// <summary>Индекс физического диска из id вкладочного диска ("-native-pd-1" → 1).</summary>
    internal static int? DriveIndexOf(string diskId) => StorageIds.DriveIndexOf(diskId);

    /// <summary>null — такого диска на вкладке нет.</summary>
    public SmartReport? Get(string tabId, string diskId, bool refresh = false)
    {
        var tab = _tabs.Resolve(tabId);
        if (tab == null) return null;

        var key = $"{tab.Id}|{diskId}";
        if (!refresh && _cache.TryGetValue(key, out var hit) && DateTime.UtcNow - hit.At < CacheTtl)
            return hit.Report;

        var disk = tab.Bus.Latest.Storage.FirstOrDefault(d => d.Id == diskId);
        if (disk == null) return null;

        var report = Build(tab, disk);
        _cache[key] = (DateTime.UtcNow, report);
        return report;
    }

    private SmartReport Build(TabContext tab, StorageSnapshot disk)
    {
        var report = new SmartReport
        {
            DiskId = disk.Id,
            Model = disk.Model,
            Media = disk.Media,
            Temperature = disk.Temperature,
            HealthPct = disk.HealthPct,
            DriveIndex = DriveIndexOf(disk.Id),
            CollectedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            Sensors = SensorsOf(tab, disk.Id)
        };

        if (tab.Kind == "remote")
        {
            report.Source = report.Sensors.Count > 0 ? "sensors" : "none";
            report.Note = "Удалённая вкладка: LHM Web Server отдаёт только сенсоры. " +
                          "Полная таблица SMART-атрибутов доступна только на локальной машине.";
            ApplySensorFallback(report);
            return report;
        }

        if (OperatingSystem.IsWindows() && report.DriveIndex is int idx)
        {
            var ata = _ata.TryGetAta(idx);
            if (ata != null && ata.Attributes.Count > 0)
            {
                report.Source = "wmi-ata";
                report.FullSmartAvailable = true;
                report.Attributes = ata.Attributes;
                report.PredictFailure = ata.PredictFailure;
                report.Serial = ata.Serial;
                report.Temperature ??= AtaSmart.TemperatureOf(ata.Attributes);
                report.PowerOnHours = AtaSmart.PowerOnHoursOf(ata.Attributes);
                report.HealthPct ??= AtaSmart.HealthOf(ata.Attributes);
                return report;
            }
        }

        report.Source = report.Sensors.Count > 0 ? "sensors" : "none";
        report.Note = !_runtime.Elevated
            ? "Полная таблица SMART требует запуска от имени администратора."
            : disk.Media == "NVMe" || disk.Model.Contains("NVMe", StringComparison.OrdinalIgnoreCase)
                ? "Для NVMe Windows не отдаёт ATA-атрибуты через WMI — показаны сенсоры накопителя."
                : "ATA SMART-атрибуты для этого накопителя недоступны — показаны сенсоры.";
        ApplySensorFallback(report);
        return report;
    }

    private static void ApplySensorFallback(SmartReport report)
    {
        report.Temperature ??= report.Sensors
            .FirstOrDefault(s => s.Type == "Temperature")?.Value;
        report.PowerOnHours ??= report.Sensors
            .FirstOrDefault(s => s.Name.Contains("Power On Hours", StringComparison.OrdinalIgnoreCase))?.Value;
        report.HealthPct ??= report.Sensors
            .FirstOrDefault(s => s.Name.Contains("Life", StringComparison.OrdinalIgnoreCase) ||
                                 s.Name.Contains("Health", StringComparison.OrdinalIgnoreCase))?.Value;
    }

    private List<SmartSensorValue> SensorsOf(TabContext tab, string diskId)
    {
        var list = new List<SmartSensorValue>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in tab.Bus.Flat)
        {
            if (s.Root.Type != "storage") continue;
            if (HistoryStore.StorageKeySuffix(s.Root.Identifier) != diskId) continue;
            if (!seen.Add(s.Sensor.Identifier)) continue;
            list.Add(new SmartSensorValue
            {
                Name = s.Name,
                Type = s.Type,
                Value = s.Value,
                Unit = UnitOf(s)
            });
        }
        return list;
    }

    /// LHM отдаёт счётчики накопителя типом Factor (Power On Hours/Count) — «%» там не к месту.
    internal static string UnitOf(FlatSensor s)
    {
        if (s.Type != "Factor") return Units.ForSensorType(s.Type);
        return s.Name.Contains("Hours", StringComparison.OrdinalIgnoreCase) ? "ч" : "";
    }

    internal static string? MatchInstance(IEnumerable<string> instances, string pnpId) =>
        WindowsAtaReader.MatchInstance(instances, pnpId);
}
