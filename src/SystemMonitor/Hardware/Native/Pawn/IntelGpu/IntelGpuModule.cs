// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
namespace SystemMonitor.Hardware.Native.Pawn.IntelGpu;

public sealed class IntelGpuModule : IPawnSensorModule
{
    private readonly IIntelGpuApi _api;
    private IReadOnlyList<IntelGpuCard> _cards = [];
    private IReadOnlyList<HardwareDto> _snapshot = [];
    private readonly Dictionary<(int, IntelGpuReading), double> _previous = [];
    private readonly Dictionary<int, double> _timestamps = [];

    public IntelGpuModule() : this(new NativeIntelGpuApi()) { }
    public IntelGpuModule(IIntelGpuApi api) => _api = api;
    public string Id => "gpu-intel";

    public bool TryOpen()
    {
        _cards = [];
        _snapshot = [];
        _previous.Clear();
        _timestamps.Clear();
        try
        {
            if (_api.TryOpen())
            {
                _cards = _api.Cards();
                if (_cards.Count > 0) return true;
            }
        }
        catch { /* Несовместимый драйвер не должен мешать остальным модулям. */ }
        try { _api.Dispose(); } catch { }
        return false;
    }

    public void Update()
    {
        var nodes = new List<HardwareDto>();
        foreach (var card in _cards)
        {
            try { _api.BeginUpdate(card); nodes.Add(Build(card)); }
            catch { /* Сбой одной карты не скрывает остальные. */ }
        }
        _snapshot = nodes;
    }

    public IReadOnlyList<HardwareDto> Snapshot() => _snapshot;
    public void Dispose() => _api.Dispose();

    private HardwareDto Build(IntelGpuCard card)
    {
        // LHM использует PCI device ID для Arc и D3D ID для встроенной графики.
        string component = card.Integrated ? card.D3dDeviceId ?? $"0x{card.PciDeviceId:X4}" : $"0x{card.PciDeviceId:X4}";
        string id = card.Integrated ? $"/gpu-intel-integrated/{Uri.EscapeDataString(component)}" :
            $"/gpu-intel/{Uri.EscapeDataString(component)}";
        var node = new HardwareDto { Identifier = id, Name = card.Name.Trim(), Type = "gpu-intel" };
        IntelGpuValue? Read(IntelGpuReading kind, int index = 0)
        {
            try { return _api.Read(card, kind, index); }
            catch { return null; }
        }
        double? Number(IntelGpuReading kind, int index = 0) => Read(kind, index)?.Value;
        void Add(string type, int index, string name, double? value)
        {
            if (value is not { } n || !double.IsFinite(n)) return;
            node.Sensors.Add(new SensorDto { Identifier = $"{id}/{type.ToLowerInvariant()}/{index}",
                Parent = id, Name = name, Type = type, Value = n });
        }

        if (card.Integrated)
        {
            Add("Temperature", 0, "GPU Core", Number(IntelGpuReading.CoreTemperature));
            Add("Clock", 0, "GPU Core", Number(IntelGpuReading.CoreClock));
            Add("Voltage", 0, "GPU Core", Number(IntelGpuReading.CoreVoltage));
            // У LHM GPU Power встроенной графики берётся из MSR, а не IGCL.
            return node;
        }

        double? timestamp = Number(IntelGpuReading.Timestamp);
        double? elapsed = timestamp is { } now && _timestamps.TryGetValue(card.Index, out double before)
            ? now - before : null;
        if (timestamp is { } t && double.IsFinite(t)) _timestamps[card.Index] = t;

        double? Delta(IntelGpuReading kind, bool percent)
        {
            double? current = Number(kind);
            var key = (card.Index, kind);
            double? previous = _previous.TryGetValue(key, out double p) ? p : null;
            if (current is { } c && double.IsFinite(c)) _previous[key] = c;
            else _previous.Remove(key);
            if (current is not { } value || previous is not { } old || elapsed is not > 0) return null;
            double diff = value - old;
            // LHM обнуляет мощность при сбросе счётчика; для загрузки датчик исчезает на тик.
            if (diff < 0) return percent ? null : 0;
            double result = diff / elapsed.Value * (percent ? 100 : 1);
            return percent ? Math.Clamp(result, 0, 100) : result;
        }

        Add("Power", 0, "GPU Package", Delta(IntelGpuReading.GpuEnergy, false));
        Add("Power", 1, "GPU Total", Delta(IntelGpuReading.TotalEnergy, false));
        Add("Temperature", 0, "GPU Core", Number(IntelGpuReading.CoreTemperature));
        Add("Temperature", 1, "GPU Memory", Number(IntelGpuReading.MemoryTemperature));
        Add("Clock", 0, "GPU Core", Number(IntelGpuReading.CoreClock));
        Add("Clock", 1, "GPU Memory", Number(IntelGpuReading.MemoryClock));
        Add("Voltage", 0, "GPU Core", Number(IntelGpuReading.CoreVoltage));
        Add("Voltage", 1, "GPU Memory", Number(IntelGpuReading.MemoryVoltage));
        Add("Load", 0, "GPU Core", Delta(IntelGpuReading.GlobalActivity, true));
        Add("Load", 1, "GPU Render/Compute", Delta(IntelGpuReading.RenderActivity, true));
        Add("Load", 2, "GPU Media", Delta(IntelGpuReading.MediaActivity, true));

        // LHM получает объём VRAM через D3D. IGCL memory modules дают тот же объём,
        // когда драйвер поддерживает ctlMemoryGetState.
        double? total = Number(IntelGpuReading.MemoryTotalBytes);
        double? used = Number(IntelGpuReading.MemoryUsedBytes);
        if (total is > 0 && used is >= 0 && used <= total)
        {
            Add("Data", 0, "GPU Memory Free", total - used);
            Add("Data", 1, "GPU Memory Used", used);
            Add("Data", 2, "GPU Memory Total", total);
            Add("Load", 3, "GPU Memory", used / total * 100);
        }
        double? Bandwidth(IntelGpuReading kind)
        {
            IntelGpuValue? reading = Read(kind);
            if (reading is not { Value: >= 0 } value) return null;
            return value.Unit switch
            {
                IntelGpuUnit.MegabytesPerSecond => value.Value * 1_048_576,
                IntelGpuUnit.GigabytesPerSecond => value.Value * 1_073_741_824,
                _ => value.Value
            };
        }
        Add("Throughput", 0, "GPU Memory Read", Bandwidth(IntelGpuReading.MemoryReadBandwidth));
        Add("Throughput", 1, "GPU Memory Write", Bandwidth(IntelGpuReading.MemoryWriteBandwidth));
        int fans = Math.Clamp(_api.FanCount(card), 0, 5);
        for (int i = 0; i < fans; i++)
            Add("Fan", i, fans == 1 ? "GPU Fan" : $"GPU Fan {i + 1}", Number(IntelGpuReading.FanRpm, i));
        return node;
    }
}
