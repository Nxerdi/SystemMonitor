// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
namespace SystemMonitor.Hardware.Native.Pawn.Nvidia;

public sealed class NvidiaModule : IPawnSensorModule
{
    private readonly INvidiaApi _api;
    private IReadOnlyList<NvidiaCard> _cards = [];
    private IReadOnlyList<HardwareDto> _snapshot = [];

    public NvidiaModule() : this(new NativeNvidiaApi()) { }
    public NvidiaModule(INvidiaApi api) => _api = api;
    public string Id => "gpu-nvidia";

    public bool TryOpen()
    {
        _cards = [];
        _snapshot = [];
        try
        {
            if (_api.TryOpen())
            {
                _cards = _api.Cards();
                if (_cards.Count > 0) return true;
            }
        }
        catch { /* Не оставляем открытые библиотеки после сбоя перечисления. */ }
        try { _api.Dispose(); } catch { }
        return false;
    }

    public void Update()
    {
        var nodes = new List<HardwareDto>();
        foreach (var card in _cards)
        {
            try { nodes.Add(Build(card)); }
            catch { /* Сбой одной карты не скрывает остальные. */ }
        }
        _snapshot = nodes;
    }

    public IReadOnlyList<HardwareDto> Snapshot() => _snapshot;
    public void Dispose() => _api.Dispose();

    private HardwareDto Build(NvidiaCard card)
    {
        string id = $"/gpu-nvidia/{card.Index}";
        string name = card.Name.Trim();
        if (!name.StartsWith("NVIDIA", StringComparison.OrdinalIgnoreCase)) name = "NVIDIA " + name;
        var node = new HardwareDto { Identifier = id, Name = name, Type = "gpu-nvidia" };

        double? Read(NvidiaReading reading, int index = 0)
        {
            try { return _api.Read(card, reading, index); }
            catch { return null; }
        }
        void Add(string type, int index, string sensorName, double? value)
        {
            if (value is null || !double.IsFinite(value.Value)) return;
            node.Sensors.Add(new SensorDto { Identifier = $"{id}/{type.ToLowerInvariant()}/{index}", Parent = id,
                Type = type, Name = sensorName, Value = value });
        }

        Add("Temperature", 0, "GPU Core", Read(NvidiaReading.CoreTemperature));
        Add("Temperature", 2, "GPU Hot Spot", Read(NvidiaReading.HotSpotTemperature));
        Add("Clock", 0, "GPU Core", Read(NvidiaReading.CoreClockKHz) / 1000);
        Add("Clock", 4, "GPU Memory", Read(NvidiaReading.MemoryClockKHz) / 1000);
        for (int fan = 1; fan <= 2; fan++)
        {
            Add("Fan", fan, $"GPU Fan {fan}", Read(NvidiaReading.FanRpm, fan));
            Add("Control", fan, $"GPU Fan {fan}", Read(NvidiaReading.FanPercent, fan));
        }
        Add("Load", 0, "GPU Core", Read(NvidiaReading.CoreLoad));
        Add("Load", 1, "GPU Memory Controller", Read(NvidiaReading.MemoryControllerLoad));
        Add("Load", 2, "GPU Video Engine", Read(NvidiaReading.VideoLoad));
        Add("Load", 3, "GPU Bus", Read(NvidiaReading.BusLoad));
        Add("Load", 4, "GPU Power", Read(NvidiaReading.GpuPowerPercentMilli) / 1000);
        Add("Load", 5, "GPU Board Power", Read(NvidiaReading.BoardPowerPercentMilli) / 1000);
        Add("Voltage", 0, "GPU Core Voltage", Read(NvidiaReading.CoreMicrovolts) / 1_000_000);

        double? total = Read(NvidiaReading.MemoryTotalBytes);
        double? free = Read(NvidiaReading.MemoryFreeBytes);
        if (total is > 0 && free is >= 0 && free <= total)
        {
            // В дампе LHM SmallData — МиБ, несмотря на байты в NVAPI MemoryInfoEx.
            Add("SmallData", 0, "GPU Memory Free", free / 1_048_576);
            Add("SmallData", 1, "GPU Memory Used", (total - free) / 1_048_576);
            Add("SmallData", 2, "GPU Memory Total", total / 1_048_576);
            // В эталоне /load/3 занят также GPU Bus; отдельный ID не должен дублироваться.
            Add("Load", 6, "GPU Memory", (total - free) / total * 100);
        }
        Add("Power", 0, "GPU Package", Read(NvidiaReading.PackageMilliwatts) / 1000);
        Add("Throughput", 0, "GPU PCIe Rx", Read(NvidiaReading.PcieRxKBytes) * 1024);
        Add("Throughput", 1, "GPU PCIe Tx", Read(NvidiaReading.PcieTxKBytes) * 1024);
        return node;
    }
}
