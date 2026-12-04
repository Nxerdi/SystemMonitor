namespace SystemMonitor.Hardware.Native.Pawn.Amd;

public sealed record AmdGpuCard(int Index, string Name, int Bus, int Device, int Family,
    int OverdriveVersion, bool OverdriveSupported);

public enum AmdGpuReading
{
    MemoryTotalBytes, MemoryUsedMegabytes, FullscreenFps,
    Od5TemperatureMilliC, Od5FanRpm, Od5FanPercent,
    Od5CoreClock10KHz, Od5MemoryClock10KHz, Od5CoreMillivolts, Od5CoreLoad,
    Od6Power256Watts, OdnTemperature, PmLog
}

public interface IAmdGpuApi : IDisposable
{
    bool TryOpen();
    IReadOnlyList<AmdGpuCard> Cards();
    void BeginUpdate(AmdGpuCard card);
    double? Read(AmdGpuCard card, AmdGpuReading reading, int index = 0);
}
