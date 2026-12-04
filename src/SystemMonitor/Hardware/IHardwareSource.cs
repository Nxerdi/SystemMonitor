namespace SystemMonitor.Hardware;

public sealed class SensorDto
{
    public string Identifier { get; init; } = "";
    public string Parent { get; set; } = "";
    public string Name { get; set; } = "";
    public string Type { get; set; } = "";
    public double? Value { get; set; }
}

public sealed class HardwareDto
{
    public string Identifier { get; init; } = "";
    public string Parent { get; set; } = "";
    public string Name { get; init; } = "";
    public string Type { get; init; } = "";
    public List<HardwareDto> SubHardware { get; init; } = new();
    public List<SensorDto> Sensors { get; init; } = new();
    /// Свойства узла, которые не выражаются сенсорами (тип и состояние сетевого
    /// интерфейса и т.п.). Источник вправе не заполнять — потребители читают через `?.`.
    public Dictionary<string, string>? Meta { get; set; }
}

public interface IHardwareSource : IDisposable
{
    /// embedded | wmi | mock
    string Kind { get; }
    bool ElevatedRecommended { get; }
    void Update();
    IReadOnlyList<HardwareDto> EnumerateTree();
}
