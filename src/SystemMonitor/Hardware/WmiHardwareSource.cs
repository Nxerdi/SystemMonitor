using System.Management;
using SystemMonitor.Services;

namespace SystemMonitor.Hardware;

/// Reads sensors exposed by a separately running LibreHardwareMonitor GUI
/// through its WMI provider (namespace root\LibreHardwareMonitor).
/// Useful when this app cannot run elevated but LHM does.
public sealed class WmiHardwareSource : IHardwareSource
{
    private const string Namespace = @"root\LibreHardwareMonitor";
    private readonly object _gate = new();
    private List<HardwareDto> _tree = new();
    private DateTime _structureAt = DateTime.MinValue;

    public string Kind => "wmi";
    public bool ElevatedRecommended => false;

    public static bool IsAvailable()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(new SelectQuery("SELECT * FROM Sensor"));
            searcher.Scope = new ManagementScope(Namespace);
            foreach (var o in searcher.Get())
            {
                return true;
            }
            return false;
        }
        catch
        {
            return false;
        }
    }

    public void Update()
    {
        lock (_gate)
        {
            try
            {
                var structureStale = (DateTime.UtcNow - _structureAt).TotalSeconds > 30;
                var hw = QueryHardware();
                if (structureStale || hw.Count != CountHardware(_tree))
                {
                    _tree = BuildTree(hw, QuerySensors());
                    _structureAt = DateTime.UtcNow;
                }
                else
                {
                    ApplyValues(_tree, QuerySensors());
                }
            }
            catch (Exception ex)
            {
                AppLog.Error("WMI query failed", ex);
            }
        }
    }

    private static int CountHardware(List<HardwareDto> tree)
    {
        var n = 0;
        foreach (var h in tree) n += 1 + CountHardware(h.SubHardware);
        return n;
    }

    private static List<(string Id, string Parent, string Name, string Type)> QueryHardware()
    {
        var rows = new List<(string, string, string, string)>();
        using var searcher = new ManagementObjectSearcher(new SelectQuery("SELECT Identifier, Parent, Name, HardwareType FROM Hardware"));
        searcher.Scope = new ManagementScope(Namespace);
        foreach (ManagementBaseObject o in searcher.Get())
        {
            rows.Add((Str(o, "Identifier"), Str(o, "Parent"), Str(o, "Name"), LibreHardwareSource.MapType(Str(o, "HardwareType"))));
        }
        return rows;
    }

    private static Dictionary<string, (string Name, string Type, double? Value)> QuerySensors()
    {
        var dict = new Dictionary<string, (string, string, double?)>();
        using var searcher = new ManagementObjectSearcher(new SelectQuery("SELECT * FROM Sensor"));
        searcher.Scope = new ManagementScope(Namespace);
        foreach (ManagementBaseObject o in searcher.Get())
        {
            var id = Str(o, "Identifier");
            if (id.Length == 0) continue;
            var raw = o.Properties["Value"]?.Value?.ToString();
            double? val = null;
            if (!string.IsNullOrWhiteSpace(raw) && double.TryParse(raw, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d))
                val = d;
            dict[id] = (Str(o, "Name"), Str(o, "SensorType"), val);
        }
        return dict;
    }

    private static string Str(ManagementBaseObject o, string prop)
    {
        try { return o.Properties[prop]?.Value?.ToString() ?? ""; } catch { return ""; }
    }

    private static List<HardwareDto> BuildTree(
        List<(string Id, string Parent, string Name, string Type)> hwRows,
        Dictionary<string, (string Name, string Type, double? Value)> sensors)
    {
        var byId = new Dictionary<string, HardwareDto>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in hwRows)
        {
            byId[r.Id] = new HardwareDto { Identifier = r.Id, Parent = r.Parent, Name = r.Name, Type = r.Type };
        }

        var roots = new List<HardwareDto>();
        foreach (var r in hwRows)
        {
            var dto = byId[r.Id];
            if (!string.IsNullOrEmpty(r.Parent) && byId.TryGetValue(r.Parent, out var parent))
                parent.SubHardware.Add(dto);
            else
                roots.Add(dto);
        }

        foreach (var (id, s) in sensors)
        {
            var idx = id.LastIndexOf('/');
            var parentId = idx > 0 ? id.Substring(0, idx) : "";
            if (byId.TryGetValue(parentId, out var owner))
                owner.Sensors.Add(new SensorDto { Identifier = id, Parent = parentId, Name = s.Name, Type = s.Type, Value = s.Value });
            else
                AppLog.Debug($"wmi sensor without parent hardware: {id}");
        }

        return roots;
    }

    private static void ApplyValues(List<HardwareDto> tree, Dictionary<string, (string Name, string Type, double? Value)> sensors)
    {
        foreach (var dto in EnumerateAll(tree))
        {
            foreach (var s in dto.Sensors)
            {
                if (sensors.TryGetValue(s.Identifier, out var fresh))
                    s.Value = fresh.Value;
            }
        }
    }

    private static IEnumerable<HardwareDto> EnumerateAll(IEnumerable<HardwareDto> list)
    {
        foreach (var h in list)
        {
            yield return h;
            foreach (var sub in EnumerateAll(h.SubHardware)) yield return sub;
        }
    }

    public IReadOnlyList<HardwareDto> EnumerateTree() { lock (_gate) return _tree; }

    public void Dispose() { }
}

