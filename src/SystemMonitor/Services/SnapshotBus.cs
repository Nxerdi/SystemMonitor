using SystemMonitor.Hardware;
using SystemMonitor.Monitoring;
using SystemMonitor.Models;

namespace SystemMonitor.Services;

/// Holds latest snapshot + latest hardware tree for API/WS consumers.
public sealed class SnapshotBus
{
    private volatile SystemSnapshot _snapshot = SystemSnapshot.Empty();
    private volatile IReadOnlyList<HardwareDto> _tree = Array.Empty<HardwareDto>();
    private volatile IReadOnlyList<FlatSensor> _flat = Array.Empty<FlatSensor>();

    public event Action<SystemSnapshot>? OnSnapshot;

    public SystemSnapshot Latest => _snapshot;
    public IReadOnlyList<HardwareDto> Tree => _tree;
    public IReadOnlyList<FlatSensor> Flat => _flat;

    public void Publish(SystemSnapshot snapshot, IReadOnlyList<HardwareDto> tree, IReadOnlyList<FlatSensor> flat)
    {
        _snapshot = snapshot;
        _tree = tree;
        _flat = flat;
        try { OnSnapshot?.Invoke(snapshot); }
        catch (Exception ex) { AppLog.Error("OnSnapshot subscriber failed", ex); }
    }
}
