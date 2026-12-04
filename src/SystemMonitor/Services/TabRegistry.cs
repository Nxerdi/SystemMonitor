using System.Collections.Concurrent;
using SystemMonitor.Configuration;
using SystemMonitor.Monitoring;

namespace SystemMonitor.Services;

public sealed class TabContext
{
    public required string Id { get; init; }
    public required string Name { get; set; }
    public required string Kind { get; init; }
    public string? Address { get; set; }
    public required SnapshotBus Bus { get; init; }
    public required HistoryStore History { get; init; }
}

public sealed class TabRegistry
{
    private readonly ConcurrentDictionary<string, TabContext> _tabs = new();
    private readonly AppConfig _config;
    private readonly object _orderGate = new();
    private List<string> _remoteOrder = new();

    public TabRegistry(AppConfig config) => _config = config;

    public const string LocalTabId = "local";

    /// Display order of remote tabs (local is always first).
    public void SetRemoteOrder(IReadOnlyList<string> ids)
    {
        lock (_orderGate) _remoteOrder = ids.ToList();
    }

    public TabContext GetOrCreateLocal()
    {
        return _tabs.GetOrAdd(LocalTabId, _ => new TabContext
        {
            Id = LocalTabId,
            Name = Environment.MachineName,
            Kind = "local",
            Bus = new SnapshotBus(),
            History = new HistoryStore(_config)
        });
    }

    public TabContext GetOrCreateRemote(string id, string name)
    {
        return _tabs.GetOrAdd(id, _ => new TabContext
        {
            Id = id,
            Name = string.IsNullOrWhiteSpace(name) ? id : name,
            Kind = "remote",
            Bus = new SnapshotBus(),
            History = new HistoryStore(_config)
        });
    }

    public bool TryGet(string id, out TabContext? tab) => _tabs.TryGetValue(id, out tab);
    public TabContext Infrastructure(string id, string name, string address)
    {
        var tab = _tabs.GetOrAdd(id, _ => new()
        {
            Id = id, Name = name, Kind = "infrastructure", Address = address, Bus = new SnapshotBus(), History = new HistoryStore(_config)
        });
        tab.Name = name;
        tab.Address = address;
        return tab;
    }

    public bool Remove(string id) => _tabs.TryRemove(id, out _);

    public TabContext? Resolve(string? tabId)
    {
        if (string.IsNullOrEmpty(tabId) || tabId == LocalTabId) return _tabs.TryGetValue(LocalTabId, out var l) ? l : GetOrCreateLocal();
        return _tabs.TryGetValue(tabId, out var t) ? t : null;
    }

    public IReadOnlyCollection<TabContext> All()
    {
        List<string> order;
        lock (_orderGate) order = _remoteOrder;
        return _tabs.Values
            .OrderBy(t => t.Id == LocalTabId ? 0 : 1)
            .ThenBy(t => { var i = order.IndexOf(t.Id); return i >= 0 ? i : short.MaxValue; })
            .ThenBy(t => t.Id, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
