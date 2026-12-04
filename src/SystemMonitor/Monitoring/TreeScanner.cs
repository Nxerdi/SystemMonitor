using SystemMonitor.Hardware;

namespace SystemMonitor.Monitoring;

public sealed class FlatSensor
{
    public required HardwareDto Root { get; init; }
    public required HardwareDto Owner { get; init; }
    /// e.g. "ASUS Z790 / Nuvoton NCT6798"
    public required string ChainText { get; init; }
    public required SensorDto Sensor { get; init; }

    public string Name => Sensor.Name;
    public string Type => Sensor.Type;
    public double? Value => Sensor.Value;
}

public static class TreeScanner
{
    public static List<FlatSensor> Scan(IEnumerable<HardwareDto> tree)
    {
        var result = new List<FlatSensor>();
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var hw in tree)
            Walk(hw, hw, "", result, visited);
        return result;
    }

    private static void Walk(HardwareDto root, HardwareDto current, string chainPrefix, List<FlatSensor> acc, HashSet<string> visited)
    {
        if (!visited.Add(current.Identifier)) return;
        var chain = chainPrefix.Length == 0 ? current.Name : $"{chainPrefix} / {current.Name}";
        foreach (var s in current.Sensors)
            acc.Add(new FlatSensor { Root = root, Owner = current, ChainText = chain, Sensor = s });
        foreach (var sub in current.SubHardware)
            Walk(root, sub, chain, acc, visited);
        visited.Remove(current.Identifier);
    }

    /// Hierarchical debug view of the whole tree.
    public static object ToDebugTree(IEnumerable<HardwareDto> tree)
    {
        var arr = new List<object>();
        foreach (var hw in tree) arr.Add(Node(hw));
        return new { hardware = arr };
    }

    private static object Node(HardwareDto hw) => new
    {
        hardware = hw.Name,
        type = hw.Type,
        identifier = hw.Identifier,
        sensors = hw.Sensors.Select(s => new
        {
            name = s.Name,
            type = s.Type,
            value = s.Value,
            unit = Units.ForSensorType(s.Type),
            identifier = s.Identifier
        }).ToList(),
        subhardware = hw.SubHardware.Select(Node).ToList()
    };
}
