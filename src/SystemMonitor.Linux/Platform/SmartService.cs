using SystemMonitor.Hardware;
using SystemMonitor.Hardware.Linux;
using SystemMonitor.Models;
using SystemMonitor.Monitoring;

namespace SystemMonitor.Services;

/// <summary>
/// SMART-детали диска для вкладки «Накопители». На Linux — через smartctl (пакет smartmontools): лениво, с кэшем 60 с,
/// потому что опрос диска медленный (а у спящих HDD ещё и будит их). Удалённых машин это не касается: у них диск чужой.
/// </summary>
public sealed class SmartService
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(60);

    private readonly TabRegistry _tabs;
    private readonly SourceResolverHolder _holder;
    private readonly SmartctlProvider _provider;
    private readonly object _gate = new();
    private readonly Dictionary<string, (DateTime At, SmartReport Report)> _cache = new();

    public SmartService(TabRegistry tabs, SourceResolverHolder holder, RuntimeInfo runtime)
        : this(tabs, holder, new SmartctlProvider()) { }

    internal SmartService(TabRegistry tabs, SourceResolverHolder holder, SmartctlProvider provider)
    {
        _tabs = tabs;
        _holder = holder;
        _provider = provider;
    }

    public SmartReport? Get(string tabId, string diskId, bool refresh = false)
    {
        var tab = _tabs.Resolve(string.IsNullOrEmpty(tabId) ? TabRegistry.LocalTabId : tabId);
        var disk = tab?.Bus.Latest.Storage.FirstOrDefault(s => string.Equals(s.Id, diskId, StringComparison.OrdinalIgnoreCase));
        if (tab == null || disk == null) return null;

        var key = $"{tab.Id}/{disk.Id}";
        lock (_gate)
        {
            if (!refresh && _cache.TryGetValue(key, out var hit) && DateTime.UtcNow - hit.At < CacheTtl)
                return hit.Report;
        }

        var report = Build(tab, disk);
        lock (_gate) _cache[key] = (DateTime.UtcNow, report);
        return report;
    }

    private SmartReport Build(TabContext tab, StorageSnapshot disk)
    {
        SmartReport report;
        var device = tab.Id == TabRegistry.LocalTabId ? BlockDeviceOf(disk.Id) : null;
        if (device == null)
        {
            report = new SmartReport
            {
                Source = "none",
                Note = tab.Id == TabRegistry.LocalTabId
                    ? "не удалось определить устройство диска"
                    : "SMART-данные удалённой машины недоступны: показаны только температура и состояние из датчиков",
                CollectedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
            };
        }
        else
        {
            report = _provider.Read(device);
        }

        // то, что известно из датчиков, дополняет отчёт, если smartctl молчит
        report.DiskId = disk.Id;
        if (string.IsNullOrEmpty(report.Model)) report.Model = disk.Model;
        if (string.IsNullOrEmpty(report.Media)) report.Media = disk.Media;
        report.Temperature ??= disk.Temperature;
        report.HealthPct ??= disk.HealthPct;
        return report;
    }

    /// <summary>Имя блочного устройства («sda») по идентификатору диска из снимка — узел дерева источника хранит его в Meta.</summary>
    private string? BlockDeviceOf(string diskId)
    {
        var tree = _holder.LocalSource?.EnumerateTree();
        if (tree == null) return null;
        foreach (var hw in tree)
        {
            if (hw.Type != "storage" || hw.Meta == null) continue;
            if (!string.Equals(HistoryStore.StorageKeySuffix(hw.Identifier), diskId, StringComparison.OrdinalIgnoreCase)) continue;
            return hw.Meta.GetValueOrDefault(LinuxHardwareSource.MetaBlockDevice);
        }
        return null;
    }
}
