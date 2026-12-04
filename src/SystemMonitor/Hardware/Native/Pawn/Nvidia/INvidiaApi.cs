namespace SystemMonitor.Hardware.Native.Pawn.Nvidia;

public sealed record NvidiaCard(int Index, string Name, uint? PciBus);

public enum NvidiaReading
{
    CoreTemperature, HotSpotTemperature, CoreClockKHz, MemoryClockKHz,
    FanRpm, FanPercent, CoreLoad, MemoryControllerLoad, VideoLoad, BusLoad,
    GpuPowerPercentMilli, BoardPowerPercentMilli, CoreMicrovolts,
    MemoryTotalBytes, MemoryFreeBytes, PackageMilliwatts, PcieRxKBytes,
    PcieTxKBytes
}

public interface INvidiaApi : IDisposable
{
    bool TryOpen();
    IReadOnlyList<NvidiaCard> Cards();
    double? Read(NvidiaCard card, NvidiaReading reading, int index = 0);
}
