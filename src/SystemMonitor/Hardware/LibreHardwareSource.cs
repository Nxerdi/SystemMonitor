using SystemMonitor.Services;
using LhmComputer = LibreHardwareMonitor.Hardware.Computer;

namespace SystemMonitor.Hardware;

public sealed class LibreHardwareSource : IHardwareSource
{
    private sealed class UpdateVisitor : LibreHardwareMonitor.Hardware.IVisitor
    {
        public void VisitComputer(LibreHardwareMonitor.Hardware.IComputer computer) => computer.Traverse(this);
        public void VisitHardware(LibreHardwareMonitor.Hardware.IHardware hardware)
        {
            try { hardware.Update(); } catch (Exception ex) { AppLog.Debug($"update failed for '{hardware.Name}': {ex.Message}"); }
            hardware.Traverse(this);
        }
        public void VisitSensor(LibreHardwareMonitor.Hardware.ISensor sensor) { }
        public void VisitParameter(LibreHardwareMonitor.Hardware.IParameter parameter) { }
    }

    private static readonly UpdateVisitor Visitor = new();

    private readonly LhmComputer _computer = new()
    {
        IsCpuEnabled = true,
        IsGpuEnabled = true,
        IsMemoryEnabled = true,
        IsMotherboardEnabled = true,
        IsStorageEnabled = true,
        IsNetworkEnabled = false,
        IsControllerEnabled = true,
        IsPsuEnabled = true,
        IsBatteryEnabled = true
    };

    public string Kind => "embedded";
    public bool ElevatedRecommended => true;

    public void Open()
    {
        try
        {
            _computer.Open();
            AppLog.Info("LibreHardwareMonitor computer opened");
        }
        catch (Exception ex)
        {
            AppLog.Error("LHM Open failed", ex);
        }
    }

    public void Update()
    {
        try
        {
            _computer.Accept(Visitor);
        }
        catch (Exception ex)
        {
            AppLog.Error("LHM update failed", ex);
        }
    }

    public IReadOnlyList<HardwareDto> EnumerateTree()
    {
        var list = new List<HardwareDto>();
        foreach (var hw in _computer.Hardware)
        {
            var dto = Map(hw);
            if (dto != null) list.Add(dto);
        }
        return list;
    }

    private static HardwareDto? Map(LibreHardwareMonitor.Hardware.IHardware hw)
    {
        try
        {
            var dto = new HardwareDto
            {
                Identifier = hw.Identifier.ToString(),
                Name = hw.Name ?? "",
                Type = MapType(hw.HardwareType.ToString())
            };
            foreach (var s in hw.Sensors) dto.Sensors.Add(new SensorDto
            {
                Identifier = s.Identifier?.ToString() ?? "",
                Parent = dto.Identifier,
                Name = s.Name ?? "",
                Type = s.SensorType.ToString(),
                Value = s.Value.HasValue ? (double)s.Value.Value : null
            });
            foreach (var sub in hw.SubHardware)
            {
                var subDto = Map(sub);
                if (subDto == null) continue;
                subDto.Parent = dto.Identifier;
                dto.SubHardware.Add(subDto);
            }
            return dto;
        }
        catch (Exception ex)
        {
            AppLog.Error($"failed to map hardware '{hw.Name}'", ex);
            return null;
        }
    }

    /// <summary>
    /// HardwareType из LHM в наш тип. Видеокарты обрабатываются по префиксу, а не
    /// перечислением: в LHM 0.9.6 член enum называется GpuAmd (в 0.9.5 и в OHM был
    /// GpuAti), и жёсткий список молча ронял карту в "gpuamd" — без дефиса.
    /// SnapshotBuilder отбирает видеокарты по префиксу "gpu-", так что карта AMD
    /// не попадала в снапшот ВООБЩЕ: ни имени, ни температур, ни VRAM.
    /// </summary>
    internal static string MapType(string lhmType) => lhmType switch
    {
        "GpuAti" => "gpu-amd",
        "SuperIO" => "superio",
        _ when lhmType.Length > 3 && lhmType.StartsWith("Gpu", StringComparison.Ordinal) =>
            "gpu-" + lhmType[3..].ToLowerInvariant(),
        _ => lhmType.ToLowerInvariant()
    };

    public void Dispose() => _computer.Close();
}
