namespace SystemMonitor.Models;

public sealed class SystemSnapshot
{
    public long Timestamp { get; set; }
    public string Source { get; set; } = "";
    public bool Elevated { get; set; }
    /// false — источник вкладки недоступен (remote не отвечает); данные ниже пустые
    public bool Online { get; set; } = true;
    public CpuSnapshot? Cpu { get; set; }
    public List<GpuSnapshot> Gpus { get; set; } = new();
    /// primary discrete GPU convenience mirror of Gpus[0]
    public GpuSnapshot? Gpu { get; set; }
    public MemorySnapshot? Memory { get; set; }
    public List<StorageSnapshot> Storage { get; set; } = new();
    public List<NetworkSnapshot> Network { get; set; } = new();
    public List<FanSnapshot> Fans { get; set; } = new();

    public static SystemSnapshot Empty(string source = "") => new()
    {
        Timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
        Source = source,
        Cpu = new CpuSnapshot(),
        Memory = new MemorySnapshot()
    };
}

public sealed class CpuSnapshot
{
    public string Name { get; set; } = "";
    public double? Load { get; set; }
    public double? Temperature { get; set; }
    public double? Power { get; set; }
    public double? Voltage { get; set; }
    public double? Clock { get; set; }
    public double? ClockMax { get; set; }
    public double? PCoreLoad { get; set; }
    public double? ECoreLoad { get; set; }
    public int? PCount { get; set; }
    public int? ECount { get; set; }
    public int Threads { get; set; }
    public List<PerCoreInfo> PerCore { get; set; } = new();
}

public sealed class PerCoreInfo
{
    public string Name { get; set; } = "";
    public string CoreType { get; set; } = "generic";
    public double? Load { get; set; }
    public double? Clock { get; set; }
}

public sealed class GpuSnapshot
{
    public int Index { get; set; }
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Vendor { get; set; } = "";
    public bool Discrete { get; set; }
    public double? Temperature { get; set; }
    public double? Hotspot { get; set; }
    public double? Load { get; set; }
    public double? CoreClock { get; set; }
    public double? MemoryClock { get; set; }
    public double? MemoryLoad { get; set; }
    public double? MemoryUsedGb { get; set; }
    public double? MemoryTotalGb { get; set; }
    public double? Power { get; set; }
    public double? FanRpm { get; set; }
}

public sealed class MemorySnapshot
{
    public double? Load { get; set; }
    public double? UsedGb { get; set; }
    public double? AvailableGb { get; set; }
    public double? TotalGb { get; set; }
}

public sealed class StorageSnapshot
{
    public string Id { get; set; } = "";
    public string Model { get; set; } = "";
    /// "SSD" | "NVMe" | "HDD" | ""
    public string Media { get; set; } = "";
    public double? Temperature { get; set; }
    public double? HealthPct { get; set; }
    public double? ActivityPct { get; set; }
    public double? ReadActivityPct { get; set; }
    public double? WriteActivityPct { get; set; }
    public double? ReadRateBytesSec { get; set; }
    public double? WriteRateBytesSec { get; set; }
}

public sealed class NetworkSnapshot
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// "Ethernet" | "Wi-Fi" | "WWAN" | ... — известен только там, где источник отдал Meta
    public string Kind { get; set; } = "";
    /// null — состояние линка неизвестно (например, у удалённой вкладки)
    public bool? Up { get; set; }
    public double? UploadBytesSec { get; set; }
    public double? DownloadBytesSec { get; set; }
    public double? UploadedGb { get; set; }
    public double? DownloadedGb { get; set; }
    public double? UtilizationPct { get; set; }
    /// скорость линка в битах в секунду
    public long? LinkSpeedBps { get; set; }
}

public sealed class FanSnapshot
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// owning hardware chain e.g. "Motherboard / Nuvoton"
    public string Context { get; set; } = "";
    public double? Rpm { get; set; }
}
