using System.Diagnostics;
using System.Management;
using SystemMonitor.Services;

namespace SystemMonitor.Hardware.Native;

/// Sensor data straight from Windows / GPU driver - no third-party apps:
///   CPU load (ntdll NtQuerySystemInformation), frequencies (powrprof),
///   hybrid P/E map (GetLogicalProcessorInformationEx EfficiencyClass),
///   GPU load (PDH "GPU Engine" counters, same as Task Manager),
///   NVIDIA specifics via NVAPI (driver dll),
///   disk activity/rates (PDH PhysicalDisk), RAM (GlobalMemoryStatusEx).
public sealed class WindowsNativeSource : IHardwareSource
{
    private readonly PdhQuery? _gpuPdh;
    private readonly PdhQuery? _diskRead;
    private readonly PdhQuery? _diskWrite;
    private readonly PdhQuery? _diskActivity;
    private readonly PdhQuery? _cpuPerfPdh;
    private readonly NativeNetwork _network = new();
    private readonly object _gate = new();

    // WMI-запрос моделей дисков идёт в фоне: зависший winmgmt не должен замораживать поток сбора под _gate
    private readonly BackgroundCache<List<(int diskIndex, string model, ulong bytes)>> _diskModels;

    private List<(string desc, ulong bytes)> _vramTotals = new();
    private DateTime _vramAt = DateTime.MinValue;

    public string Kind => "native";
    public bool ElevatedRecommended => false;

    /// Last CPU sample for consumers that need the P/E core map.
    public NativeCpu.Sample? LastCpu { get; private set; }

    public WindowsNativeSource()
    {
        _gpuPdh = TryQuery(@"\GPU Engine(*engtype_3D)\Utilization Percentage");
        _diskRead = TryQuery(@"\PhysicalDisk(*)\Disk Read Bytes/sec");
        _diskWrite = TryQuery(@"\PhysicalDisk(*)\Disk Write Bytes/sec");
        _diskActivity = TryQuery(@"\PhysicalDisk(*)\% Disk Time");
        _cpuPerfPdh = TryQuery(@"\Processor Information(_Total)\% Processor Performance");
        _diskModels = new(new List<(int diskIndex, string model, ulong bytes)>(), LoadDiskModels,
            TimeSpan.FromSeconds(300), TimeSpan.FromSeconds(2));
    }

    private static PdhQuery? TryQuery(params string[] paths)
    {
        try { return new PdhQuery(paths); }
        catch (Exception ex) { AppLog.Debug($"pdh unavailable: {ex.Message}"); return null; }
    }

    public void Update()
    {
        lock (_gate)
        {
            _gpuPdh?.Collect();
            _diskRead?.Collect();
            _diskWrite?.Collect();
            _diskActivity?.Collect();
            _cpuPerfPdh?.Collect();
            RefreshVramTotals();
            _network.Update();
        }
    }

    /// VRAM capacity from the display class registry (exact bytes, no COM needed).
    private void RefreshVramTotals()
    {
        if ((DateTime.UtcNow - _vramAt).TotalSeconds < 300) return;
        _vramAt = DateTime.UtcNow;
        if (_vramTotals.Count > 0) return;
        try
        {
            var list = new List<(string, ulong)>();
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (key == null) return;
            foreach (var sub in key.GetSubKeyNames())
            {
                if (!char.IsDigit(sub[0])) continue;
                using var k = key.OpenSubKey(sub);
                if (k == null) continue;
                var desc = k.GetValue("DriverDesc") as string ?? "";
                object raw = k.GetValue("HardwareInformation.qwMemorySize");
                ulong bytes = raw switch
                {
                    long l => (ulong)l,
                    int i => (ulong)(uint)i,
                    byte[] b when b.Length == 8 => BitConverter.ToUInt64(b, 0),
                    _ => 0
                };
                if (bytes > 0) list.Add((desc, bytes));
            }
            _vramTotals = list;
        }
        catch { }
    }

    private double? VramTotalFor(string gpuName)
    {
        if (_vramTotals.Count == 0 || string.IsNullOrEmpty(gpuName)) return null;
        var tokens = gpuName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        foreach (var (desc, bytes) in _vramTotals)
        {
            int hits = tokens.Count(t => t.Length > 2 && desc.Contains(t, StringComparison.OrdinalIgnoreCase));
            if (hits >= 2) return Math.Round(bytes / 1073741824.0, 1);
        }
        return null;
    }

    private static List<(int diskIndex, string model, ulong bytes)> LoadDiskModels()
    {
        var list = new List<(int diskIndex, string model, ulong bytes)>();
        using var searcher = new ManagementObjectSearcher("SELECT Index, Model, Size FROM Win32_DiskDrive");
        foreach (ManagementBaseObject o in searcher.Get())
        {
            int idx = int.TryParse(o["Index"]?.ToString(), out var i) ? i : -1;
            string model = o["Model"]?.ToString() ?? "";
            ulong size = ulong.TryParse(o["Size"]?.ToString(), out var s) ? s : 0;
            if (idx >= 0) list.Add((idx, model, size));
        }
        return list;
    }

    public IReadOnlyList<HardwareDto> EnumerateTree()
    {
        lock (_gate)
        {
            var tree = new List<HardwareDto>();
            AddCpu(tree);
            AddGpu(tree);
            AddMemory(tree);
            AddStorage(tree);
            tree.AddRange(_network.Tree());
            return tree;
        }
    }

    private void AddCpu(List<HardwareDto> tree)
    {
        var sample = NativeCpu.Collect();
        LastCpu = sample;
        var id = "/native/cpu/0";
        var hw = new HardwareDto { Identifier = id, Name = NativeCpuName(), Type = "cpu" };
        int i = 0;

        if (sample.CoreLoad.Length > 0)
        {
            var eff = sample.EfficiencyClass;
            int p = 0, e = 0, g = 0;
            for (int c = 0; c < sample.CoreLoad.Length; c++)
            {
                string name; string kind;
                if (eff != null && c < eff.Length && eff[c] > 0) { p++; name = $"P-Core #{p}"; kind = "P"; }
                else if (eff != null && c < eff.Length && eff[c] == 0 && eff.Distinct().Count() > 1) { e++; name = $"E-Core #{e}"; kind = "E"; }
                else { g++; name = $"Core #{c + 1}"; kind = "G"; }
                hw.Sensors.Add(new SensorDto { Identifier = $"{id}/load/{i++}", Parent = id, Name = name, Type = "Load", Value = Math.Round(sample.CoreLoad[c], 1) });
                _ = kind;
            }
            hw.Sensors.Add(new SensorDto { Identifier = $"{id}/load/t", Parent = id, Name = "CPU Total", Type = "Load", Value = sample.TotalLoad });
        }

        for (int c = 0; c < sample.CurrentMhz.Length && c < 64; c++)
        {
            if (sample.CurrentMhz[c] <= 0) continue;
            hw.Sensors.Add(new SensorDto { Identifier = $"{id}/clock/{c}", Parent = id, Name = $"Core #{c + 1}", Type = "Clock", Value = sample.CurrentMhz[c] });
        }

        if (_cpuPerfPdh != null && sample.BaseMhz.Length > 0 && sample.BaseMhz[0] > 0)
        {
            var perf = _cpuPerfPdh.ReadFormatted(0);
            if (perf.Count > 0)
            {
                var effClock = perf[0].Double * sample.BaseMhz[0] / 100.0;
                if (effClock > 100)
                    hw.Sensors.Add(new SensorDto { Identifier = $"{id}/clock/eff", Parent = id, Name = "Core Effective", Type = "Clock", Value = Math.Round(effClock, 0) });
            }
        }

        tree.Add(hw);
    }

    private static string NativeCpuName()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            var n = key?.GetValue("ProcessorNameString") as string;
            return string.IsNullOrWhiteSpace(n) ? "CPU (native)" : n.Trim();
        }
        catch { return "CPU (native)"; }
    }

    private void AddGpu(List<HardwareDto> tree)
    {
        var gpuUtil = _gpuPdh?.ReadFormatted(0) ?? new List<PdhQuery.Value>();
        double total3d = gpuUtil.Sum(v => Math.Min(100, Math.Max(0, v.Double)));

        var nvGpus = NvApi.ReadGpus();
        int idx = 0;
        foreach (var g in nvGpus)
        {
            var id = $"/native/gpu/{idx}";
            var hw = new HardwareDto { Identifier = id, Name = string.IsNullOrEmpty(g.Name) ? "NVIDIA GPU (native)" : g.Name, Type = "gpu-nvidia" };
            int s = 0;
            if (idx == 0 && gpuUtil.Count > 0)
                hw.Sensors.Add(S($"{id}/load/{s++}", "GPU Core", "Load", Math.Min(100, total3d)));
            if (g.Temperature != null) hw.Sensors.Add(S($"{id}/temperature/{s++}", "GPU Core", "Temperature", g.Temperature));
            if (g.CoreClockMhz != null) hw.Sensors.Add(S($"{id}/clock/{s++}", "GPU Core", "Clock", g.CoreClockMhz));
            if (g.MemoryClockMhz != null) hw.Sensors.Add(S($"{id}/clock/{s++}", "GPU Memory", "Clock", g.MemoryClockMhz));
            if (g.MemoryUsedGb != null) hw.Sensors.Add(S($"{id}/smalldata/{s++}", "GPU Memory Used", "SmallData", g.MemoryUsedGb));
            var totalGb = VramTotalFor(g.Name);
            if (totalGb != null) hw.Sensors.Add(S($"{id}/smalldata/{s++}", "GPU Memory Total", "SmallData", totalGb));
            if (g.FanRpm != null) hw.Sensors.Add(S($"{id}/fan/{s++}", "Fan #1", "Fan", g.FanRpm));
            tree.Add(hw);
            idx++;
        }

        if (nvGpus.Count == 0 && gpuUtil.Count > 0)
        {
            var id = "/native/gpu/0";
            var hw = new HardwareDto { Identifier = id, Name = "GPU (engine counters)", Type = "gpu-generic" };
            hw.Sensors.Add(S($"{id}/load/0", "GPU Core", "Load", Math.Min(100, total3d)));
            tree.Add(hw);
        }
    }

    private static SensorDto S(string id, string name, string type, double? v) =>
        new() { Identifier = id, Parent = "", Name = name, Type = type, Value = v };

    private void AddMemory(List<HardwareDto> tree)
    {
        var native = NativeMemory.Read();
        if (native == null) return;
        var (load, totalB, availB) = native.Value;
        var id = "/native/memory/0";
        var hw = new HardwareDto { Identifier = id, Name = "Physical Memory (native)", Type = "memory" };
        double usedGb = Math.Round((totalB - availB) / 1073741824.0, 2);
        double availGb = Math.Round(availB / 1073741824.0, 2);
        hw.Sensors.Add(S($"{id}/load/0", "Memory", "Load", load));
        hw.Sensors.Add(S($"{id}/data/0", "Used", "Data", usedGb));
        hw.Sensors.Add(S($"{id}/data/1", "Available", "Data", availGb));
        tree.Add(hw);
    }

    private void AddStorage(List<HardwareDto> tree)
    {
        if (_diskRead == null || _diskWrite == null) return;
        var reads = _diskRead.Primed ? _diskRead.ReadFormatted(0) : new List<PdhQuery.Value>();
        var writes = _diskWrite.Primed ? _diskWrite.ReadFormatted(0) : new List<PdhQuery.Value>();
        var acts = _diskActivity != null && _diskActivity.Primed ? _diskActivity.ReadFormatted(0) : new List<PdhQuery.Value>();

        var instances = reads.Select(r => r.Instance)
            .Concat(writes.Select(w => w.Instance))
            .Where(n => !n.StartsWith("_Total", StringComparison.OrdinalIgnoreCase))
            .Distinct()
            .ToList();

        int idx = 0;
        foreach (var inst in instances)
        {
            var diskIdx = ParseDiskIndex(inst);
            var model = _diskModels.Get().FirstOrDefault(d => d.diskIndex == diskIdx);
            var id = $"/native/pd/{diskIdx}";
            var name = model.model is { Length: > 0 } m ? m : (inst.Contains(' ') ? inst.Split(' ', 2)[1] : inst);

            var hw = new HardwareDto { Identifier = id, Name = name, Type = "storage" };
            int s = 0;
            var r = reads.FirstOrDefault(x => x.Instance == inst);
            var w = writes.FirstOrDefault(x => x.Instance == inst);
            var a = acts.FirstOrDefault(x => x.Instance == inst);
            if (r != null) hw.Sensors.Add(S($"{id}/throughput/{s++}", "Read Rate", "Throughput", r.Double));
            if (w != null) hw.Sensors.Add(S($"{id}/throughput/{s++}", "Write Rate", "Throughput", w.Double));
            if (a != null) hw.Sensors.Add(S($"{id}/load/{s++}", "Disk Activity", "Load", Math.Min(100, Math.Max(0, a.Double))));
            if (model.bytes > 0)
                hw.Sensors.Add(S($"{id}/data/{s++}", "Capacity", "Data", Math.Round(model.bytes / 1073741824.0, 1)));
            if (hw.Sensors.Count > 0) tree.Add(hw);
            idx++;
        }
    }

    internal static int ParseDiskIndex(string pdhInstance)
    {
        var m = System.Text.RegularExpressions.Regex.Match(pdhInstance, @"^(\d+)");
        return m.Success && int.TryParse(m.Groups[1].Value, out var i) ? i : -1;
    }

    public void Dispose()
    {
        _gpuPdh?.Dispose();
        _diskRead?.Dispose();
        _diskWrite?.Dispose();
        _diskActivity?.Dispose();
        _cpuPerfPdh?.Dispose();
    }
}
