using System.Text.Json;

namespace SystemMonitor.Hardware.Native.Tuning;

public static class TuningJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
        WriteIndented = false
    };
}

public sealed record TuningRange(int Min, int Max);
public sealed record FanPoint(int Temperature, int Percent);
public sealed record FanState(int Index, int Percent, string Mode);
public sealed record ClockOffsetState(uint Pstate, int Value, int Min, int Max);
public sealed record TuningSettings
{
    public int? PowerWatts { get; init; }
    public int? CoreOffsetMhz { get; init; }
    public int? MemoryOffsetMhz { get; init; }
    public string FanMode { get; init; } = "auto";
    public int FanPercent { get; init; } = 60;
    public List<FanPoint> FanCurve { get; init; } = [new(40, 40), new(60, 60), new(75, 85)];
    public int TemperatureLimit { get; init; } = 79;
    public List<VfEdit>? VfCurve { get; init; }
}

public sealed record TuningDevice
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public double? Temperature { get; init; }
    public double? Power { get; init; }
    public int? Load { get; init; }
    public int? CoreClockMhz { get; init; }
    public int? MemoryClockMhz { get; init; }
    public TuningRange? PowerRange { get; init; }
    public TuningRange? CoreRange { get; init; }
    public TuningRange? MemoryRange { get; init; }
    public TuningRange? FanRange { get; init; }
    public List<FanState> Fans { get; init; } = [];
    public List<ClockOffsetState> CoreStates { get; init; } = [];
    public List<ClockOffsetState> MemoryStates { get; init; } = [];
    public VfCurve? VfCurve { get; init; }
    public string? VfUnavailable { get; init; }
    public uint? PciBus { get; init; }
    // Persisted only in the recovery journal; stripped from API views by the controller.
    public byte[]? VfTable { get; init; }
    public TuningSettings Current { get; init; } = new();
}

public sealed record TuningProfile(string Id, string GpuId, string Name, TuningSettings Settings);
public sealed record TuningCommand
{
    public string Operation { get; init; } = "state";
    public string GpuId { get; init; } = "";
    public string Name { get; init; } = "";
    public string ProfileId { get; init; } = "";
    public string TrialId { get; init; } = "";
    public bool Autostart { get; init; }
    public TuningSettings? Settings { get; init; }
}

public sealed record TuningView
{
    public bool Ok { get; init; } = true;
    public string? Error { get; init; }
    public string Message { get; init; } = "";
    public string? Conflict { get; init; }
    public bool Elevated { get; init; }
    public List<TuningDevice> Devices { get; init; } = [];
    public List<TuningProfile> Profiles { get; init; } = [];
    public string? TrialId { get; init; }
    public string? TrialGpuId { get; init; }
    public DateTimeOffset? TrialExpires { get; init; }
    public Dictionary<string, TuningSettings> Active { get; init; } = [];
    public Dictionary<string, string> Autostart { get; init; } = [];
    public List<string> Events { get; init; } = [];
    public List<string> Recovery { get; init; } = [];
}

public interface IGpuTuningBackend : IDisposable
{
    IReadOnlyList<TuningDevice> Read();
    void Apply(string gpuId, TuningSettings settings);
    void Restore(string gpuId, TuningDevice before);
    string? Conflict { get; }
    bool Elevated { get; }
}
