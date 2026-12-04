using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;

namespace SystemMonitor.Hardware.Native.Tuning;

// Native signatures follow NVIDIA's public NVML API. No driver writes or private NVAPI calls.
public sealed class NvmlTuningBackend : IGpuTuningBackend
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Init();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Count(out uint count);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Handle(uint index, out IntPtr handle);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Text(IntPtr gpu, StringBuilder text, uint size);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int UInt(IntPtr gpu, out uint value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Int(IntPtr gpu, out int value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Range(IntPtr gpu, out uint min, out uint max);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int IntRange(IntPtr gpu, out int min, out int max);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Indexed(IntPtr gpu, uint index, out uint value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int SetUInt(IntPtr gpu, uint value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int SetInt(IntPtr gpu, int value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int SetFan(IntPtr gpu, uint fan, uint speed);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Buffer(IntPtr gpu, [Out] byte[] data);
    [StructLayout(LayoutKind.Sequential)] private struct ClockOffset
    {
        public uint Version, Type, Pstate;
        public int Value, Min, Max;
    }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int OffsetInfo(IntPtr gpu, ref ClockOffset info);
    private IntPtr _library;
    private bool _started;
    private readonly Dictionary<string, IntPtr> _handles = [];
    private readonly Dictionary<(string, Type), Delegate?> _functions = [];
    private readonly NvidiaVfCurve _vf = new();

    public string? Conflict
    {
        get
        {
            var processes = Process.GetProcessesByName("MSIAfterburner");
            try { return processes.Length > 0 ? "Запущен MSI Afterburner. Закройте его перед применением настроек GPU." : null; }
            finally { foreach (var process in processes) process.Dispose(); }
        }
    }
    public bool Elevated => OperatingSystem.IsWindows() &&
        new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

    private T? Fn<T>(string name) where T : Delegate
    {
        if (_library == IntPtr.Zero) return null;
        if (_functions.TryGetValue((name, typeof(T)), out var cached)) return (T?)cached;
        var fn = NativeLibrary.TryGetExport(_library, name, out var ptr) ? Marshal.GetDelegateForFunctionPointer<T>(ptr) : null;
        _functions[(name, typeof(T))] = fn;
        return fn;
    }
    private bool Open()
    {
        if (_started) return true;
        if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess) return false;
        string[] paths = [Path.Combine(Environment.SystemDirectory, "nvml.dll"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "NVIDIA Corporation", "NVSMI", "nvml.dll")];
        foreach (var path in paths)
        {
            if (!File.Exists(path) || !NativeLibrary.TryLoad(path, out _library)) continue;
            var init = Fn<Init>("nvmlInit_v2");
            if (init is not null && init() == 0) return _started = true;
            NativeLibrary.Free(_library); _library = IntPtr.Zero; _functions.Clear();
        }
        return false;
    }
    private uint? Get(IntPtr h, string name)
    {
        var fn = Fn<UInt>(name);
        return fn is not null && fn(h, out uint v) == 0 ? v : null;
    }
    private uint? Get(IntPtr h, string name, uint index)
    {
        var fn = Fn<Indexed>(name);
        return fn is not null && fn(h, index, out uint v) == 0 ? v : null;
    }
    private int? Offset(IntPtr h, string name)
    {
        var fn = Fn<Int>(name);
        return fn is not null && fn(h, out int v) == 0 ? v : null;
    }
    private TuningRange? Limits(IntPtr h, string name, int scale = 1)
    {
        var fn = Fn<Range>(name);
        return fn is not null && fn(h, out uint min, out uint max) == 0 ? new((int)min / scale, (int)max / scale) : null;
    }
    private TuningRange? OffsetLimits(IntPtr h, string name, string setter)
    {
        var fn = Fn<IntRange>(name);
        return Fn<SetInt>(setter) is not null && fn is not null && fn(h, out int min, out int max) == 0 ? new(min, max) : null;
    }
    private List<ClockOffsetState> ClockOffsets(IntPtr h, uint type)
    {
        var fn = Fn<OffsetInfo>("nvmlDeviceGetClockOffsets");
        if (fn is null || Fn<OffsetInfo>("nvmlDeviceSetClockOffsets") is null) return [];
        var states = new List<ClockOffsetState>();
        foreach (uint pstate in new uint[] { 0, 2 })
        {
            var info = new ClockOffset { Version = 24u | (1u << 24), Type = type, Pstate = pstate };
            if (fn(h, ref info) == 0) states.Add(new(pstate, info.Value, info.Min, info.Max));
        }
        return states;
    }
    private static TuningRange StateLimits(List<ClockOffsetState> states) => new(states.Max(s => s.Min), states.Min(s => s.Max));
    private void SetOffset(IntPtr h, uint type, int value, List<ClockOffsetState> states)
    {
        if (states.Count == 0)
        {
            Check(Fn<SetInt>(type == 0 ? "nvmlDeviceSetGpcClkVfOffset" : "nvmlDeviceSetMemClkVfOffset")!(h, value), "Смещение частоты");
            return;
        }
        foreach (var state in states)
        {
            var info = new ClockOffset { Version = 24u | (1u << 24), Type = type, Pstate = state.Pstate, Value = value };
            Check(Fn<OffsetInfo>("nvmlDeviceSetClockOffsets")!(h, ref info), $"Смещение {(type == 0 ? "ядра" : "памяти")} P{state.Pstate}");
        }
    }
    public IReadOnlyList<TuningDevice> Read()
    {
        if (!Open()) return [];
        var count = Fn<Count>("nvmlDeviceGetCount_v2");
        var handle = Fn<Handle>("nvmlDeviceGetHandleByIndex_v2");
        if (count is null || handle is null || count(out uint n) != 0) throw new InvalidOperationException("Не удалось перечислить NVIDIA GPU.");
        var devices = new List<TuningDevice>();
        for (uint i = 0; i < Math.Min(n, 64); i++)
        {
            if (handle(i, out var h) != 0) continue;
            string ReadText(string name)
            {
                var fn = Fn<Text>(name); var text = new StringBuilder(128);
                return fn is not null && fn(h, text, 128) == 0 ? text.ToString() : "";
            }
            var uuid = ReadText("nvmlDeviceGetUUID");
            if (!uuid.StartsWith("GPU-", StringComparison.Ordinal)) continue;
            _handles[uuid] = h;
            var fans = new List<FanState>();
            uint fanCount = Get(h, "nvmlDeviceGetNumFans") ?? 0;
            for (uint f = 0; f < Math.Min(fanCount, 32); f++)
            {
                var policy = Get(h, "nvmlDeviceGetFanControlPolicy_v2", f);
                var target = Get(h, "nvmlDeviceGetTargetFanSpeed", f);
                // Without knowing the prior policy/target an exact rollback is impossible.
                if (policy is null || target is null) { fans.Clear(); break; }
                fans.Add(new((int)f, (int)target.Value, policy == 0 ? "auto" : "manual"));
            }
            var power = Get(h, "nvmlDeviceGetPowerManagementLimit");
            var pci = new byte[64]; var getPci = Fn<Buffer>("nvmlDeviceGetPciInfo_v2");
            uint? bus = getPci is not null && getPci(h, pci) == 0 && BitConverter.ToUInt32(pci, 16) == 0 ? BitConverter.ToUInt32(pci, 20) : null;
            var vf = _vf.TryRead(bus);
            var core = Offset(h, "nvmlDeviceGetGpcClkVfOffset");
            var mem = Offset(h, "nvmlDeviceGetMemClkVfOffset");
            var coreStates = ClockOffsets(h, 0); var memoryStates = ClockOffsets(h, 2);
            if (coreStates.Count > 0) core = coreStates[0].Value;
            if (memoryStates.Count > 0) mem = memoryStates[0].Value;
            var loadFn = Fn<Buffer>("nvmlDeviceGetUtilizationRates"); var loads = new byte[8];
            int? load = loadFn is not null && loadFn(h, loads) == 0 ? BitConverter.ToInt32(loads) : null;
            var fanRange = fans.Count > 0 && Fn<SetFan>("nvmlDeviceSetFanSpeed_v2") is not null && Fn<SetUInt>("nvmlDeviceSetDefaultFanSpeed_v2") is not null
                ? Limits(h, "nvmlDeviceGetMinMaxFanSpeed") : null;
            // Avoid exposing fan stop in the first mining release.
            if (fanRange is not null) fanRange = new(Math.Max(30, fanRange.Min), Math.Min(100, fanRange.Max));
            devices.Add(new TuningDevice
            {
                Id = uuid, Name = ReadText("nvmlDeviceGetName"), Temperature = Get(h, "nvmlDeviceGetTemperature", 0),
                Power = Get(h, "nvmlDeviceGetPowerUsage") / 1000d, Load = load,
                CoreClockMhz = (int?)Get(h, "nvmlDeviceGetClockInfo", 0), MemoryClockMhz = (int?)Get(h, "nvmlDeviceGetClockInfo", 2),
                PowerRange = power is not null && Fn<SetUInt>("nvmlDeviceSetPowerManagementLimit") is not null ? Limits(h, "nvmlDeviceGetPowerManagementLimitConstraints", 1000) : null,
                CoreRange = coreStates.Count > 0 ? StateLimits(coreStates) : core is not null ? OffsetLimits(h, "nvmlDeviceGetGpcClkMinMaxVfOffset", "nvmlDeviceSetGpcClkVfOffset") : null,
                MemoryRange = memoryStates.Count > 0 ? StateLimits(memoryStates) : mem is not null ? OffsetLimits(h, "nvmlDeviceGetMemClkMinMaxVfOffset", "nvmlDeviceSetMemClkVfOffset") : null,
                FanRange = fanRange, Fans = fans, CoreStates = coreStates, MemoryStates = memoryStates,
                VfCurve = vf?.Curve, VfTable = vf?.Table, PciBus = bus, VfUnavailable = vf is null ? _vf.Unavailable : null,
                Current = new TuningSettings { PowerWatts = power is null ? null : (int)power / 1000,
                    CoreOffsetMhz = core, MemoryOffsetMhz = mem,
                    FanMode = fans.Count > 0 && fans.All(f => f.Mode == "auto") ? "auto" : fans.Count > 0 ? "manual" : "unavailable",
                    FanPercent = fans.FirstOrDefault()?.Percent ?? 60 }
            });
        }
        return devices;
    }
    private static void Check(int result, string operation)
    {
        if (result != 0) throw new InvalidOperationException($"{operation}: NVML {result} ({(result == 3 ? "нужны права администратора" : result == 4 ? "драйвер не поддерживает операцию" : "ошибка драйвера")}).");
    }
    private void Set(string name, IntPtr h, uint value) => Check((Fn<SetUInt>(name) ?? throw new InvalidOperationException($"{name} недоступна"))(h, value), name);
    public void Apply(string gpuId, TuningSettings settings)
    {
        if (!_handles.TryGetValue(gpuId, out var h)) throw new InvalidOperationException("Карта отключена или UUID изменился.");
        var device = Read().Single(d => d.Id == gpuId);
        if (settings.PowerWatts is { } power && power != device.Current.PowerWatts) Set("nvmlDeviceSetPowerManagementLimit", h, checked((uint)power * 1000));
        if (settings.CoreOffsetMhz is { } core && (core != device.Current.CoreOffsetMhz || device.CoreStates.Any(s => s.Value != core))) SetOffset(h, 0, core, device.CoreStates);
        if (settings.MemoryOffsetMhz is { } mem && (mem != device.Current.MemoryOffsetMhz || device.MemoryStates.Any(s => s.Value != mem))) SetOffset(h, 2, mem, device.MemoryStates);
        if (settings.VfCurve is not null) _vf.Apply(device.PciBus ?? throw new InvalidOperationException("Нет PCI bus для V/F."), settings.VfCurve);
        foreach (var fan in device.FanRange is null ? new List<FanState>() : device.Fans)
        {
            if (settings.FanMode == "auto") Set("nvmlDeviceSetDefaultFanSpeed_v2", h, (uint)fan.Index);
            else if (settings.FanMode is "manual" or "curve" && (fan.Mode != "manual" || fan.Percent != settings.FanPercent)) Check(Fn<SetFan>("nvmlDeviceSetFanSpeed_v2")!(h, (uint)fan.Index, (uint)settings.FanPercent), "Вентилятор");
        }
        var actual = Read().Single(d => d.Id == gpuId);
        if ((settings.PowerWatts is { } p && actual.Current.PowerWatts != p) ||
            (settings.CoreOffsetMhz is { } c && actual.Current.CoreOffsetMhz != c) ||
            (settings.MemoryOffsetMhz is { } m && actual.Current.MemoryOffsetMhz != m) ||
            (settings.CoreOffsetMhz is { } co && actual.CoreStates.Any(s => s.Value != co)) ||
            (settings.MemoryOffsetMhz is { } mo && actual.MemoryStates.Any(s => s.Value != mo)) ||
            (settings.FanMode is "manual" or "curve" && actual.Fans.Any(f => f.Mode != "manual" || f.Percent != settings.FanPercent)) ||
            (settings.FanMode == "auto" && actual.Fans.Any(f => f.Mode != "auto")))
            throw new InvalidOperationException("Драйвер не подтвердил запрошенные значения. Выполняется откат.");
    }
    public void Restore(string gpuId, TuningDevice before)
    {
        // Best effort for every field: one failed restore must not skip the remaining fields/fans.
        var errors = new List<string>();
        void Try(Action action) { try { action(); } catch (Exception ex) { errors.Add(ex.Message); } }
        var h = _handles[gpuId];
        if (before.Current.PowerWatts is { } p && before.PowerRange is not null) Try(() => Set("nvmlDeviceSetPowerManagementLimit", h, (uint)p * 1000));
        if (before.CoreStates.Count > 0) foreach (var state in before.CoreStates) Try(() => SetOffset(h, 0, state.Value, [state]));
        else if (before.Current.CoreOffsetMhz is { } c && before.CoreRange is not null) Try(() => SetOffset(h, 0, c, []));
        if (before.MemoryStates.Count > 0) foreach (var state in before.MemoryStates) Try(() => SetOffset(h, 2, state.Value, [state]));
        else if (before.Current.MemoryOffsetMhz is { } m && before.MemoryRange is not null) Try(() => SetOffset(h, 2, m, []));
        if (before.VfCurve is not null && before.VfTable is not null && before.PciBus is { } bus) Try(() => _vf.Restore(bus, before.VfCurve, before.VfTable));
        if (before.FanRange is not null) foreach (var fan in before.Fans) Try(() =>
        {
            if (fan.Mode == "auto") Set("nvmlDeviceSetDefaultFanSpeed_v2", h, (uint)fan.Index);
            else Check(Fn<SetFan>("nvmlDeviceSetFanSpeed_v2")!(h, (uint)fan.Index, (uint)fan.Percent), "Возврат вентилятора");
        });
        if (errors.Count > 0) throw new InvalidOperationException(string.Join("; ", errors));
        var actual = Read().Single(d => d.Id == gpuId);
        if ((before.PowerRange is not null && actual.Current.PowerWatts != before.Current.PowerWatts) ||
            (before.CoreRange is not null && actual.Current.CoreOffsetMhz != before.Current.CoreOffsetMhz) ||
            (before.MemoryRange is not null && actual.Current.MemoryOffsetMhz != before.Current.MemoryOffsetMhz) ||
            before.CoreStates.Any(s => !actual.CoreStates.Any(a => a.Pstate == s.Pstate && a.Value == s.Value)) ||
            before.MemoryStates.Any(s => !actual.MemoryStates.Any(a => a.Pstate == s.Pstate && a.Value == s.Value)) ||
            (before.FanRange is not null && (actual.Fans.Count != before.Fans.Count || before.Fans.Any(f => !actual.Fans.Any(a => a.Index == f.Index && a.Mode == f.Mode && (f.Mode == "auto" || a.Percent == f.Percent))))))
            throw new InvalidOperationException("Не удалось подтвердить восстановление всех параметров.");
    }
    public void Dispose()
    {
        if (_started) Fn<Init>("nvmlShutdown")?.Invoke();
        _started = false;
        if (_library != IntPtr.Zero) NativeLibrary.Free(_library);
        _library = IntPtr.Zero; _functions.Clear(); _handles.Clear();
        _vf.Dispose();
    }
}
