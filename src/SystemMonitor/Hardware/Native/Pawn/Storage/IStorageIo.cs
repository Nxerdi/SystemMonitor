namespace SystemMonitor.Hardware.Native.Pawn.Storage;

public sealed record StorageDeviceInfo(int Number, string Model, bool Nvme, ulong CapacityBytes);

public sealed record StorageSpace(ulong FreeBytes, ulong TotalBytes);

public interface IStorageIo
{
    IEnumerable<StorageDeviceInfo> Discover();
    byte[]? ReadNvmeLog(int number);
    byte[]? ReadNvmeIdentify(int number);
    byte[]? ReadAtaSmart(int number, bool thresholds);
    StorageSpace? ReadSpace(int number, ulong capacityBytes);
}
