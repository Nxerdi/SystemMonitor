namespace SystemMonitor.Hardware.Native.Pawn.IntelGpu;

public sealed record IntelGpuCard(int Index, string Name, uint PciDeviceId, bool Integrated, string? D3dDeviceId = null);

public enum IntelGpuReading
{
    Timestamp, GpuEnergy, TotalEnergy, CoreTemperature, MemoryTemperature,
    CoreClock, MemoryClock, CoreVoltage, MemoryVoltage,
    GlobalActivity, RenderActivity, MediaActivity,
    MemoryReadBandwidth, MemoryWriteBandwidth, MemoryTotalBytes, MemoryUsedBytes,
    FanRpm
}

public enum IntelGpuUnit { Native, MegabytesPerSecond, GigabytesPerSecond }

public readonly record struct IntelGpuValue(double Value, IntelGpuUnit Unit = IntelGpuUnit.Native);

public interface IIntelGpuApi : IDisposable
{
    bool TryOpen();
    IReadOnlyList<IntelGpuCard> Cards();
    int FanCount(IntelGpuCard card);
    void BeginUpdate(IntelGpuCard card);
    IntelGpuValue? Read(IntelGpuCard card, IntelGpuReading reading, int index = 0);
}
