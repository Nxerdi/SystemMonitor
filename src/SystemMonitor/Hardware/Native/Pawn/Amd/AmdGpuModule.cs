// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
namespace SystemMonitor.Hardware.Native.Pawn.Amd;

public sealed class AmdGpuModule : IPawnSensorModule
{
    private readonly IAmdGpuApi _api;
    private IReadOnlyList<AmdGpuCard> _cards = [];
    private IReadOnlyList<HardwareDto> _snapshot = [];

    public AmdGpuModule() : this(new NativeAmdGpuApi()) { }
    public AmdGpuModule(IAmdGpuApi api) => _api = api;
    public string Id => "gpu-amd";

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
        catch { /* Отсутствующая DLL и несовместимый драйвер означают отсутствие модуля. */ }
        try { _api.Dispose(); } catch { }
        return false;
    }

    public void Update()
    {
        var nodes = new List<HardwareDto>();
        foreach (AmdGpuCard card in _cards)
        {
            try { _api.BeginUpdate(card); nodes.Add(Build(card)); }
            catch { /* Ошибка одной карты не скрывает остальные. */ }
        }
        _snapshot = nodes;
    }

    public IReadOnlyList<HardwareDto> Snapshot() => _snapshot;
    public void Dispose() => _api.Dispose();

    private HardwareDto Build(AmdGpuCard card)
    {
        string id = $"/gpu-amd/{card.Index}";
        var node = new HardwareDto { Identifier = id, Type = "gpu-amd", Name = card.Name.Trim() };
        double? Read(AmdGpuReading reading, int index = 0)
        {
            try { return _api.Read(card, reading, index); }
            catch { return null; }
        }
        void Add(string type, int index, string name, double? value)
        {
            if (value is null || !double.IsFinite(value.Value)) return;
            node.Sensors.Add(new SensorDto { Identifier = $"{id}/{type.ToLowerInvariant()}/{index}",
                Parent = id, Type = type, Name = name, Value = value });
        }
        double? Pm(int sensor) => Read(AmdGpuReading.PmLog, sensor);
        double? Odn(int sensor, bool milli = false)
        {
            double? raw = Read(AmdGpuReading.OdnTemperature, sensor);
            double scale = milli ? 0.001 : 1;
            return raw is >= -256 and <= 256 && !milli ? raw :
                milli && raw is >= -256000 and <= 256000 ? raw * scale : null;
        }
        double? Positive(double? value) => value is > 0 ? value : null;
        bool legacy = card.OverdriveSupported;
        bool log = card.OverdriveVersion >= 8 || !legacy;

        double? coreTemp = legacy ? Read(AmdGpuReading.Od5TemperatureMilliC) / 1000 : null;
        if (legacy && card.OverdriveVersion >= 7) coreTemp = Odn(1, true) ?? coreTemp;
        if (log) coreTemp = Pm(8) ?? Pm(28) ?? coreTemp;
        Add("Temperature", 0, "GPU Core", coreTemp);
        if (log) Add("Temperature", 1, "GPU Memory", Pm(9));
        else if (legacy && card.OverdriveVersion >= 7) Add("Temperature", 1, "GPU Memory", Odn(2));
        Add("Temperature", 2, "GPU VR VDDC", log ? Pm(10) : legacy && card.OverdriveVersion >= 7 ? Odn(3) : null);
        Add("Temperature", 3, "GPU VR MVDD", log ? Pm(11) : legacy && card.OverdriveVersion >= 7 ? Odn(4) : null);
        if (log) Add("Temperature", 4, "GPU VR SoC", Pm(29));
        Add("Temperature", 5, "GPU Liquid", log ? Pm(12) : legacy && card.OverdriveVersion >= 7 ? Odn(5) : null);
        Add("Temperature", 6, "GPU PLX", log ? Pm(13) : legacy && card.OverdriveVersion >= 7 ? Odn(6) : null);
        Add("Temperature", 7, "GPU Hot Spot", log ? Pm(27) : legacy && card.OverdriveVersion >= 7 ? Odn(7) : null);

        Add("Clock", 0, "GPU Core", log ? Pm(1) ?? Positive(Read(AmdGpuReading.Od5CoreClock10KHz)) / 100 :
            legacy ? Positive(Read(AmdGpuReading.Od5CoreClock10KHz)) / 100 : null);
        if (log) Add("Clock", 1, "GPU SoC", Pm(3));
        Add("Clock", 2, "GPU Memory", log ? Pm(2) ?? Positive(Read(AmdGpuReading.Od5MemoryClock10KHz)) / 100 :
            legacy ? Positive(Read(AmdGpuReading.Od5MemoryClock10KHz)) / 100 : null);
        Add("Fan", 0, "GPU Fan", log ? Pm(14) ?? (legacy ? Read(AmdGpuReading.Od5FanRpm) : null) :
            legacy ? Read(AmdGpuReading.Od5FanRpm) : null);
        Add("Control", 0, "GPU Fan", log ? Pm(15) ?? (legacy ? Read(AmdGpuReading.Od5FanPercent) : null) :
            legacy ? Read(AmdGpuReading.Od5FanPercent) : null);

        Add("Voltage", 0, "GPU Core", log ? Pm(21) / 1000 ?? Positive(Read(AmdGpuReading.Od5CoreMillivolts)) / 1000 :
            legacy ? Positive(Read(AmdGpuReading.Od5CoreMillivolts)) / 1000 : null);
        if (log)
        {
            Add("Voltage", 1, "GPU Memory", Pm(22) / 1000);
            Add("Voltage", 2, "GPU SoC", Pm(16) / 1000);
        }
        Add("Load", 0, "GPU Core", log ? Pm(19) ?? (legacy ? Math.Min(Read(AmdGpuReading.Od5CoreLoad) ?? double.NaN, 100) : null) :
            legacy ? Math.Min(Read(AmdGpuReading.Od5CoreLoad) ?? double.NaN, 100) : null);
        if (log) Add("Load", 1, "GPU Memory", Pm(20));

        double? odCorePower = legacy && card.OverdriveVersion >= 6 ? Power(3) : null;
        double? odSocPower = legacy && card.OverdriveVersion >= 6 ? Power(2) : null;
        Add("Power", 0, "GPU Core", log ? Pm(30) ?? odCorePower : odCorePower);
        if (legacy && card.OverdriveVersion >= 6) Add("Power", 1, "GPU PPT", Power(1));
        Add("Power", 2, "GPU SoC", log ? Pm(17) ?? odSocPower : odSocPower);
        double? package = legacy && card.OverdriveVersion >= 6 ? Power(0) : null;
        if (log) package = card.Family >= 145 ? Pm(73) ?? package : Pm(23) ?? Pm(73) ?? package;
        Add("Power", 3, "GPU Package", package);

        Add("Factor", 0, "Fullscreen FPS", Read(AmdGpuReading.FullscreenFps));
        double? total = Read(AmdGpuReading.MemoryTotalBytes);
        double? used = Read(AmdGpuReading.MemoryUsedMegabytes);
        if (used is >= 0) Add("SmallData", 0, "GPU Memory Used", used);
        if (total is > 0)
        {
            if (used is >= 0 && used * 1_048_576 <= total)
                Add("SmallData", 1, "GPU Memory Free", total / 1_048_576 - used);
            Add("SmallData", 2, "GPU Memory Total", total / 1_048_576);
        }
        return node;

        double? Power(int kind)
        {
            double? raw = Read(AmdGpuReading.Od6Power256Watts, kind);
            return raw is null ? null : (int)raw.Value >> 8;
        }
    }
}
