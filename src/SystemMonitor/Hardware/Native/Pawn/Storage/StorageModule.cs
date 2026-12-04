namespace SystemMonitor.Hardware.Native.Pawn.Storage;

public sealed class StorageModule : IPawnSensorModule
{
    private sealed class Disk(StorageDeviceInfo info, HardwareDto snapshot)
    {
        public StorageDeviceInfo Info = info;
        public HardwareDto Snapshot = snapshot;
        public DateTime NextRead = DateTime.UtcNow + (info.Nvme ? TimeSpan.FromSeconds(10) : TimeSpan.FromSeconds(60));
    }

    private readonly IStorageIo _io;
    private readonly object _gate = new();
    private readonly List<Disk> _disks = [];
    private Task? _refresh;
    private bool _disposed;

    public StorageModule() : this(new WindowsStorageIo()) { }
    public StorageModule(IStorageIo io) => _io = io;
    public string Id => "storage";

    public bool TryOpen()
    {
        lock (_gate) _disks.Clear();
        try
        {
            foreach (var info in _io.Discover())
            {
                try
                {
                    HardwareDto? node = Read(info);
                    if (node != null) lock (_gate) _disks.Add(new Disk(info, node));
                }
                catch { /* Неподдерживаемые USB-мосты и RAID не мешают остальным дискам. */ }
            }
        }
        catch { /* Сохраняем уже прочитанные диски. */ }
        lock (_gate) return _disks.Count > 0;
    }

    public void Update()
    {
        lock (_gate)
        {
            if (_disposed || _refresh is { IsCompleted: false }) return;
            var due = _disks.Where(d => DateTime.UtcNow >= d.NextRead).ToArray();
            if (due.Length == 0) return;
            foreach (var disk in due)
            {
                // ATA SMART может разбудить HDD; проверка питания в I/O и пауза 60 с снижают нагрузку.
                disk.NextRead = DateTime.UtcNow + (disk.Info.Nvme ? TimeSpan.FromSeconds(10) : TimeSpan.FromSeconds(60));
            }
            _refresh = Task.Run(() =>
            {
                foreach (var disk in due)
                {
                    try
                    {
                        var node = Read(disk.Info);
                        if (node != null) lock (_gate) { if (!_disposed) disk.Snapshot = node; }
                    }
                    catch { /* Оставляем последнее достоверное значение. */ }
                }
            });
        }
    }

    public IReadOnlyList<HardwareDto> Snapshot()
    {
        lock (_gate) return _disks.Select(d => d.Snapshot).ToArray();
    }

    private HardwareDto? Read(StorageDeviceInfo info)
    {
        byte[]? smart = info.Nvme ? _io.ReadNvmeLog(info.Number) : _io.ReadAtaSmart(info.Number, false);
        if (smart is null) return null;
        byte[]? identify = info.Nvme ? _io.ReadNvmeIdentify(info.Number) : null;
        if (info.Nvme && identify is { Length: >= 64 })
        {
            string model = System.Text.Encoding.ASCII.GetString(identify, 24, 40).Trim('\0', ' ');
            if (model.Length > 0) info = info with { Model = model };
        }
        byte[]? thresholds = info.Nvme ? null : _io.ReadAtaSmart(info.Number, true);
        return StorageDecoder.Decode(info, smart, identify, thresholds, _io.ReadSpace(info.Number, info.CapacityBytes));
    }

    public void Dispose()
    {
        lock (_gate) { _disposed = true; _disks.Clear(); }
    }
}
