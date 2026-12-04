using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace SystemMonitor.Hardware.Linux;

public interface INvml : IDisposable
{
    bool Available { get; }
    int Count();
    string Name(int index);
    double? Temperature(int index);
    (double? Core, double? Memory) Utilization(int index);
    double? Clock(int index, int domain);
    double? PowerWatts(int index);
    (ulong Used, ulong Total)? Memory(int index);
    double? Fan(int index);
}

public sealed class NvmlGpuProvider : ILinuxGpuProvider, IDisposable
{
    private readonly INvml _nvml;
    public NvmlGpuProvider(INvml? nvml = null) => _nvml = nvml ?? new NativeNvml();
    public string Id => "gpu-nvidia";
    public IReadOnlyList<HardwareDto> Read(DateTimeOffset now)
    {
        if (!_nvml.Available) return [];
        var result = new List<HardwareDto>();
        for (int i = 0; i < _nvml.Count(); i++)
        {
            var h = LinuxDto.Node($"/gpu-nvidia/{i}", _nvml.Name(i), "gpu-nvidia");
            LinuxDto.Add(h, "Temperature", 0, "GPU Core", _nvml.Temperature(i));
            var usage = _nvml.Utilization(i);
            LinuxDto.Add(h, "Load", 0, "GPU Core", usage.Core);
            LinuxDto.Add(h, "Load", 1, "GPU Memory Controller", usage.Memory);
            LinuxDto.Add(h, "Clock", 0, "GPU Core", _nvml.Clock(i, 0));
            LinuxDto.Add(h, "Clock", 4, "GPU Memory", _nvml.Clock(i, 2));
            LinuxDto.Add(h, "Power", 0, "GPU Package", _nvml.PowerWatts(i));
            LinuxDto.Add(h, "Control", 0, "GPU Fan", _nvml.Fan(i));
            var mem = _nvml.Memory(i);
            if (mem is { Total: > 0 } m)
            {
                LinuxDto.Add(h, "SmallData", 1, "GPU Memory Used", m.Used / 1048576.0);
                LinuxDto.Add(h, "SmallData", 2, "GPU Memory Total", m.Total / 1048576.0);
                LinuxDto.Add(h, "Load", 6, "GPU Memory", m.Used * 100.0 / m.Total);
            }
            if (h.Sensors.Count > 0) result.Add(h);
        }
        return result;
    }
    public void Dispose() => _nvml.Dispose();
}

// Делегаты NVML загружаются вручную: отсутствие драйвера является штатным случаем.
internal sealed class NativeNvml : INvml
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Init();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int CountFn(out uint count);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int HandleFn(uint index, out nint handle);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int NameFn(nint handle, byte[] name, uint length);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int UintFn(nint handle, out uint value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int DomainFn(nint handle, uint domain, out uint value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int TempFn(nint handle, uint sensor, out uint value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int UtilFn(nint handle, out UtilizationInfo value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int MemoryFn(nint handle, out MemoryInfo value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Shutdown();
    [StructLayout(LayoutKind.Sequential)] private struct UtilizationInfo { public uint Gpu, Memory; }
    [StructLayout(LayoutKind.Sequential)] private struct MemoryInfo { public ulong Total, Free, Used; }
    private readonly nint _library;
    private readonly List<nint> _handles = [];
    private readonly NameFn? _name;
    private readonly TempFn? _temp;
    private readonly UtilFn? _util;
    private readonly DomainFn? _clock;
    private readonly UintFn? _power;
    private readonly MemoryFn? _memory;
    private readonly UintFn? _fan;
    private readonly Shutdown? _shutdown;
    public bool Available { get; }

    public NativeNvml()
    {
        if (!OperatingSystem.IsLinux() || !NativeLibrary.TryLoad("libnvidia-ml.so.1", out _library)) return;
        try
        {
            T Get<T>(string name) where T : Delegate => Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(_library, name));
            if (Get<Init>("nvmlInit_v2")() != 0) return;
            _shutdown = Get<Shutdown>("nvmlShutdown");
            var count = Get<CountFn>("nvmlDeviceGetCount_v2");
            var handle = Get<HandleFn>("nvmlDeviceGetHandleByIndex_v2");
            if (count(out var n) != 0) return;
            for (uint i = 0; i < n; i++) if (handle(i, out var h) == 0) _handles.Add(h);
            _name = Get<NameFn>("nvmlDeviceGetName");
            _temp = Get<TempFn>("nvmlDeviceGetTemperature");
            _util = Get<UtilFn>("nvmlDeviceGetUtilizationRates");
            _clock = Get<DomainFn>("nvmlDeviceGetClockInfo");
            _power = Get<UintFn>("nvmlDeviceGetPowerUsage");
            _memory = Get<MemoryFn>("nvmlDeviceGetMemoryInfo");
            _fan = Get<UintFn>("nvmlDeviceGetFanSpeed");
            Available = true;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { }
    }
    public int Count() => _handles.Count;
    public string Name(int i) { var b = new byte[96]; return _name!(_handles[i], b, (uint)b.Length) == 0 ? System.Text.Encoding.UTF8.GetString(b).TrimEnd('\0') : $"NVIDIA GPU {i}"; }
    public double? Temperature(int i) => _temp!(_handles[i], 0, out var v) == 0 ? v : null;
    public (double? Core, double? Memory) Utilization(int i) => _util!(_handles[i], out var v) == 0 ? (v.Gpu, v.Memory) : (null, null);
    public double? Clock(int i, int domain) => _clock!(_handles[i], (uint)domain, out var v) == 0 ? v : null;
    public double? PowerWatts(int i) => _power!(_handles[i], out var v) == 0 ? v / 1000.0 : null;
    public (ulong Used, ulong Total)? Memory(int i) => _memory!(_handles[i], out var v) == 0 ? (v.Used, v.Total) : null;
    public double? Fan(int i) => _fan!(_handles[i], out var v) == 0 ? v : null;
    public void Dispose() { _shutdown?.Invoke(); if (_library != 0) NativeLibrary.Free(_library); }
}

public sealed class AmdgpuSysfsProvider(string sysroot = "/") : ILinuxGpuProvider
{
    private readonly LinuxFs _fs = new(sysroot);
    public string Id => "gpu-amd";
    public IReadOnlyList<HardwareDto> Read(DateTimeOffset now)
    {
        var result = new List<HardwareDto>();
        foreach (var card in _fs.Entries("/sys/class/drm").Where(x => Regex.IsMatch(x, @"^card\d+$")))
        {
            var path = $"/sys/class/drm/{card}/device";
            if (_fs.Read(path + "/vendor") != "0x1002") continue;
            var hw = LinuxDto.Node($"/gpu-amd/{result.Count}", _fs.Read(path + "/product_name") ?? LinuxDto.PciName("AMD Radeon Graphics", _fs.Read(path + "/device")), "gpu-amd");
            LinuxDto.Add(hw, "Load", 0, "GPU Core", _fs.Number(path + "/gpu_busy_percent"));
            // загрузка контроллера памяти — не то же самое, что занятость видеопамяти ("GPU Memory" ниже), поэтому имя другое
            LinuxDto.Add(hw, "Load", 1, "GPU Memory Controller", _fs.Number(path + "/mem_busy_percent"));
            var used = _fs.Number(path + "/mem_info_vram_used"); var total = _fs.Number(path + "/mem_info_vram_total");
            LinuxDto.Add(hw, "SmallData", 0, "GPU Memory Used", used / 1048576);
            LinuxDto.Add(hw, "SmallData", 2, "GPU Memory Total", total / 1048576);
            if (used.HasValue && total > 0) LinuxDto.Add(hw, "Load", 2, "GPU Memory", used / total * 100);
            LinuxDto.Add(hw, "Clock", 0, "GPU Core", _fs.Number(path + "/freq1_input") / 1_000_000 ?? Dpm(path + "/pp_dpm_sclk"));
            LinuxDto.Add(hw, "Clock", 2, "GPU Memory", _fs.Number(path + "/freq2_input") / 1_000_000 ?? Dpm(path + "/pp_dpm_mclk"));
            foreach (var hwmon in _fs.Entries(path + "/hwmon"))
            {
                var hp = path + "/hwmon/" + hwmon;
                LinuxDto.Add(hw, "Temperature", 0, "GPU Core", _fs.Number(hp + "/temp1_input") / 1000);
                LinuxDto.Add(hw, "Temperature", 7, "GPU Hot Spot", _fs.Number(hp + "/temp2_input") / 1000);
                LinuxDto.Add(hw, "Temperature", 1, "GPU Memory", _fs.Number(hp + "/temp3_input") / 1000);
                LinuxDto.Add(hw, "Power", 3, "GPU Package", (_fs.Number(hp + "/power1_average") ?? _fs.Number(hp + "/power1_input")) / 1_000_000);
                LinuxDto.Add(hw, "Fan", 0, "GPU Fan", _fs.Number(hp + "/fan1_input"));
                break;
            }
            if (hw.Sensors.Count > 0) result.Add(hw);
        }
        return result;
    }
    private double? Dpm(string path)
    {
        foreach (var line in (_fs.Read(path) ?? "").Split('\n'))
        {
            if (!line.Contains('*')) continue;
            var m = Regex.Match(line, @"(\d+(?:\.\d+)?)\s*MHz");
            if (m.Success && double.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var n)) return n;
        }
        return null;
    }
}

public sealed class IntelGpuSysfsProvider(string sysroot = "/") : ILinuxGpuProvider
{
    private readonly LinuxFs _fs = new(sysroot);
    private readonly Dictionary<string, (double Energy, DateTimeOffset At)> _prev = new();
    public string Id => "gpu-intel";
    public IReadOnlyList<HardwareDto> Read(DateTimeOffset now)
    {
        var result = new List<HardwareDto>();
        foreach (var card in _fs.Entries("/sys/class/drm").Where(x => Regex.IsMatch(x, @"^card\d+$")))
        {
            var path = $"/sys/class/drm/{card}/device";
            if (_fs.Read(path + "/vendor") != "0x8086") continue;
            var hw = LinuxDto.Node($"/gpu-intel/{result.Count}", LinuxDto.PciName("Intel Graphics", _fs.Read(path + "/device")), "gpu-intel");
            LinuxDto.Add(hw, "Clock", 0, "GPU Core", _fs.Number(path + "/gt_cur_freq_mhz") ?? _fs.Number(path + "/gt/gt0/rps_cur_freq_mhz"));
            foreach (var hwmon in _fs.Entries(path + "/hwmon"))
            {
                var hp = path + "/hwmon/" + hwmon;
                LinuxDto.Add(hw, "Power", 0, "GPU Package", (_fs.Number(hp + "/power1_average") ?? _fs.Number(hp + "/power1_input")) / 1_000_000);
                var energy = _fs.Number(hp + "/energy1_input");
                if (energy.HasValue)
                {
                    if (_prev.TryGetValue(hp, out var prev) && now > prev.At && energy >= prev.Energy && !hw.Sensors.Any(s => s.Type == "Power"))
                        LinuxDto.Add(hw, "Power", 0, "GPU Package", (energy.Value - prev.Energy) / 1_000_000 / (now - prev.At).TotalSeconds);
                    _prev[hp] = (energy.Value, now);
                }
                break;
            }
            if (hw.Sensors.Count > 0) result.Add(hw);
        }
        return result;
    }
}
