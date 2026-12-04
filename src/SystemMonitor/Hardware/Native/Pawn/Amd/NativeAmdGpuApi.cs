// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace SystemMonitor.Hardware.Native.Pawn.Amd;

/// <summary>ADL2 из системного драйвера AMD. Экспортов записи и PawnIO здесь нет.</summary>
public sealed class NativeAmdGpuApi : IAmdGpuApi
{
    private const int MaxSensors = 256;
    private const int PathLength = 256;
    private const int AmdVendor = 0x1002;
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr Alloc(int bytes);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Create(Alloc alloc, int connected, ref IntPtr context);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Destroy(IntPtr context);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Count(IntPtr context, ref int count);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int AdapterInfoGet(IntPtr context, IntPtr info, int bytes);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int GcnInfoGet(IntPtr context, int index, ref GcnInfo info);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Caps(IntPtr context, int index, ref int supported, ref int enabled, ref int version);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Od5Params(IntPtr context, int index, out OdParameters value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Od6Caps(IntPtr context, int index, ref Od6Capabilities value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int ActivityGet(IntPtr context, int index, ref PmActivity value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int TemperatureGet(IntPtr context, int index, int channel, ref Temperature value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int FanGet(IntPtr context, int index, int channel, ref FanSpeed value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int OdnTemperatureGet(IntPtr context, int index, int kind, ref int value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int PowerGet(IntPtr context, int index, int kind, ref int value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int MemoryGet(IntPtr context, int index, out MemoryInfo value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int VramGet(IntPtr context, int index, out int value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int FrameCaps(IntPtr context, int index, ref int supported);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int FrameStartStop(IntPtr context, int index, int display);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int FrameGet(IntPtr context, int index, int display, ref float fps);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int PmSupportGet(IntPtr context, int index, ref PmSupport value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int PmDeviceCreate(IntPtr context, int index, ref uint device);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int PmDeviceDestroy(IntPtr context, uint device);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int PmStart(IntPtr context, int index, ref PmStartInput input, ref PmStartOutput output, uint device);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int PmStop(IntPtr context, int index, uint device);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int PmQuery(IntPtr context, int index, ref PmOutput value);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    private struct AdapterInfo
    {
        public int Size, Index;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = PathLength)] public string Udid;
        public int Bus, Device, Function, Vendor;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = PathLength)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = PathLength)] public string DisplayName;
        public int Present, Exist;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = PathLength)] public string DriverPath;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = PathLength)] public string DriverPathExt;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = PathLength)] public string Pnp;
        public int OsDisplayIndex;
    }
    [StructLayout(LayoutKind.Sequential)] private struct GcnInfo { public int Cu, Tex, Rop, Family, Revision; }
    [StructLayout(LayoutKind.Sequential)] private struct Range { public int Min, Max, Step; }
    [StructLayout(LayoutKind.Sequential)] private struct OdParameters
    {
        public int Size, Levels, ActivitySupported, DiscreteLevels, Reserved;
        public Range Engine, Memory, Vddc;
    }
    [StructLayout(LayoutKind.Sequential)] private struct Od6Capabilities
    {
        public int Capabilities, States, Levels;
        public Range Engine, Memory;
        public int ExtValue, ExtMask;
    }
    [StructLayout(LayoutKind.Sequential)] private struct PmActivity
    {
        public int Size, EngineClock, MemoryClock, Vddc, Load, PerformanceLevel,
            BusSpeed, BusLanes, MaximumBusLanes, Reserved;
    }
    [StructLayout(LayoutKind.Sequential)] private struct Temperature { public int Size, Value; }
    [StructLayout(LayoutKind.Sequential)] private struct FanSpeed { public int Size, Kind, Value, Flags; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)] private struct MemoryInfo
    {
        public long Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = PathLength)] public string Type;
        public long Bandwidth, Hyper, Invisible, Visible, Vendor, BandwidthX2, BitRateX2;
    }
    [StructLayout(LayoutKind.Sequential)] private struct PmSupport
    {
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = MaxSensors)] public ushort[] Sensors;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)] public int[] Reserved;
    }
    [StructLayout(LayoutKind.Sequential)] private struct PmStartInput
    {
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = MaxSensors)] public ushort[] Sensors;
        public uint SampleRate;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 15)] public int[] Reserved;
    }
    [StructLayout(LayoutKind.Explicit)] private struct PmStartOutput { [FieldOffset(0)] public IntPtr Address; }
    [StructLayout(LayoutKind.Sequential)] private struct PmSensor { public int Supported, Value; }
    [StructLayout(LayoutKind.Sequential)] private struct PmOutput
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = MaxSensors)] public PmSensor[] Sensors;
    }
    private sealed class CardState
    {
        public uint Device;
        public IntPtr PmAddress;
        public HashSet<int> Supported = [];
        public bool PmStarted, FramesStarted;
        public Dictionary<int, double> PmValues = [];
        public Dictionary<int, double> Od8Values = [];
        public PmActivity? Activity;
    }

    private IntPtr _library, _context;
    private readonly Alloc _allocator = Marshal.AllocHGlobal;
    private readonly Dictionary<(string, Type), Delegate?> _exports = [];
    private readonly Dictionary<int, CardState> _states = [];
    private IReadOnlyList<AmdGpuCard> _cards = [];

    private T? Export<T>(string name) where T : Delegate
    {
        if (_library == IntPtr.Zero) return null;
        if (_exports.TryGetValue((name, typeof(T)), out Delegate? cached)) return (T?)cached;
        T? value = NativeLibrary.TryGetExport(_library, name, out IntPtr pointer)
            ? Marshal.GetDelegateForFunctionPointer<T>(pointer) : null;
        _exports[(name, typeof(T))] = value;
        return value;
    }

    public bool TryOpen()
    {
        Dispose();
        if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess) return false;
        try
        {
            // Явный System32 исключает подмену DLL из рабочего каталога.
            string path = Path.Combine(Environment.SystemDirectory, "atiadlxx.dll");
            if (!NativeLibrary.TryLoad(path, out _library)) return false;
            var create = Export<Create>("ADL2_Main_Control_Create");
            var countGet = Export<Count>("ADL2_Adapter_NumberOfAdapters_Get");
            var infoGet = Export<AdapterInfoGet>("ADL2_Adapter_AdapterInfo_Get");
            if (create is null || countGet is null || infoGet is null || create(_allocator, 1, ref _context) != 0)
            { Dispose(); return false; }
            int count = 0;
            if (countGet(_context, ref count) != 0 || count is < 1 or > 40) { Dispose(); return false; }
            int size = Marshal.SizeOf<AdapterInfo>();
            IntPtr buffer = Marshal.AllocHGlobal(count * size);
            try
            {
                if (infoGet(_context, buffer, count * size) != 0) { Dispose(); return false; }
                var candidates = new List<(AmdGpuCard Card, int Sensors)>();
                for (int i = 0; i < count; i++)
                {
                    AdapterInfo info = Marshal.PtrToStructure<AdapterInfo>(buffer + i * size);
                    // В Windows поле Vendor иногда ошибочно; LHM восстанавливает его из UDID.
                    Match match = Regex.Match(info.Udid ?? "", "PCI_VEN_([A-Fa-f0-9]{1,4})&", RegexOptions.IgnoreCase);
                    int vendor = match.Success ? Convert.ToInt32(match.Groups[1].Value, 16) : info.Vendor;
                    if (vendor != AmdVendor || string.IsNullOrWhiteSpace(info.Udid)) continue;
                    int family = 0;
                    var gcn = new GcnInfo();
                    if (Export<GcnInfoGet>("ADL2_GcnAsicInfo_Get")?.Invoke(_context, info.Index, ref gcn) == 0)
                        family = gcn.Family;
                    int supported = 0, enabled = 0, version = 0;
                    bool od = Export<Caps>("ADL2_Overdrive_Caps")?.Invoke(_context, info.Index,
                        ref supported, ref enabled, ref version) == 0 && supported == 1;
                    if (version == 0)
                    {
                        var od6 = new Od6Capabilities();
                        if (Export<Od6Caps>("ADL2_Overdrive6_Capabilities_Get")?.Invoke(_context, info.Index, ref od6) == 0 && od6.Capabilities > 0)
                        { od = true; version = 6; }
                        else if (Export<Od5Params>("ADL2_Overdrive5_ODParameters_Get") is { } parameters &&
                            parameters(_context, info.Index, out OdParameters od5) == 0 && od5.ActivitySupported > 0)
                        { od = true; version = 5; }
                        else version = -1;
                    }
                    var card = new AmdGpuCard(info.Index, info.Name ?? "AMD Radeon", info.Bus, info.Device, family, version, od);
                    int sensors = SetupState(card);
                    candidates.Add((card, sensors));
                }
                // LHM предпочитает адаптер с PMLog, затем большее число доступных датчиков.
                _cards = candidates.GroupBy(x => (x.Card.Bus, x.Card.Device))
                    .Select(g => g.OrderByDescending(x => x.Sensors > 0).ThenByDescending(x => x.Sensors).First().Card)
                    .OrderBy(x => x.Index).ToArray();
            }
            finally { Marshal.FreeHGlobal(buffer); }
            if (_cards.Count > 0) return true;
        }
        catch { /* Неподдерживаемый ABI или драйвер не должен ломать источник. */ }
        Dispose();
        return false;
    }

    private int SetupState(AmdGpuCard card)
    {
        var state = new CardState();
        _states[card.Index] = state;
        int supported = 0;
        if (Export<FrameCaps>("ADL2_Adapter_FrameMetrics_Caps")?.Invoke(_context, card.Index, ref supported) == 0 &&
            supported == 1 && Export<FrameStartStop>("ADL2_Adapter_FrameMetrics_Start")?.Invoke(_context, card.Index, 0) == 0)
            state.FramesStarted = true;
        if (card.Family >= 141 && Export<PmDeviceCreate>("ADL2_Device_PMLog_Device_Create") is { } create &&
            Export<PmSupportGet>("ADL2_Adapter_PMLog_Support_Get") is { } support &&
            Export<PmStart>("ADL2_Adapter_PMLog_Start") is { } start &&
            create(_context, card.Index, ref state.Device) == 0)
        {
            var info = new PmSupport { Sensors = new ushort[MaxSensors], Reserved = new int[16] };
            if (support(_context, card.Index, ref info) == 0)
            {
                var input = new PmStartInput { Sensors = new ushort[MaxSensors], Reserved = new int[15], SampleRate = 1000 };
                for (int i = 0; i < MaxSensors - 1 && info.Sensors[i] != 0; i++)
                {
                    input.Sensors[i] = info.Sensors[i];
                    state.Supported.Add(info.Sensors[i]);
                }
                if (state.Supported.Count > 0)
                {
                    var output = new PmStartOutput();
                    if (start(_context, card.Index, ref input, ref output, state.Device) == 0 && output.Address != IntPtr.Zero)
                    { state.PmStarted = true; state.PmAddress = output.Address; }
                }
            }
        }
        return state.PmStarted ? state.Supported.Count : 0;
    }

    public IReadOnlyList<AmdGpuCard> Cards() => _cards;

    public void BeginUpdate(AmdGpuCard card)
    {
        if (!_states.TryGetValue(card.Index, out CardState? state)) return;
        state.Activity = null;
        state.PmValues.Clear();
        state.Od8Values.Clear();
        if (Export<ActivityGet>("ADL2_Overdrive5_CurrentActivity_Get") is { } activity)
        {
            var value = new PmActivity();
            if (activity(_context, card.Index, ref value) == 0) state.Activity = value;
        }
        if (card.OverdriveVersion < 8 && card.OverdriveSupported) return;
        if (state.PmStarted && state.PmAddress != IntPtr.Zero)
        {
            IntPtr p = state.PmAddress;
            uint rate = (uint)Marshal.ReadInt32(p, 4);
            long updated = Marshal.ReadInt64(p, 8);
            long now = DateTime.Now.ToFileTime();
            if (updated != 0 && rate <= 86_400_000 && Math.Abs((double)(updated - now)) <= TimeSpan.FromHours(48).Ticks)
            {
                // ADLPMLogData: заголовок 16 байт, затем 256 пар uint (id, value).
                for (int i = 0; i < MaxSensors; i++)
                {
                    uint id = (uint)Marshal.ReadInt32(p, 16 + i * 8);
                    if (id == 0) break;
                    uint value = (uint)Marshal.ReadInt32(p, 20 + i * 8);
                    if (state.Supported.Contains((int)id)) state.PmValues[(int)id] = value;
                }
            }
        }
        var output = new PmOutput { Sensors = new PmSensor[MaxSensors] };
        if (Export<PmQuery>("ADL2_New_QueryPMLogData_Get")?.Invoke(_context, card.Index, ref output) == 0)
        {
            for (int i = 1; i < MaxSensors; i++)
                if (output.Sensors[i].Supported != 0) state.Od8Values[i] = output.Sensors[i].Value;
        }
    }

    public double? Read(AmdGpuCard card, AmdGpuReading reading, int index = 0)
    {
        if (!_states.TryGetValue(card.Index, out CardState? state)) return null;
        try
        {
            if (reading == AmdGpuReading.PmLog)
                return state.PmValues.TryGetValue(index, out double pm) ? pm :
                    state.Od8Values.TryGetValue(index, out double od8) ? od8 : null;
            if (reading == AmdGpuReading.MemoryTotalBytes && Export<MemoryGet>("ADL2_Adapter_MemoryInfoX4_Get") is { } memory &&
                memory(_context, card.Index, out MemoryInfo info) == 0) return info.Size;
            if (reading == AmdGpuReading.MemoryUsedMegabytes && Export<VramGet>("ADL2_Adapter_DedicatedVRAMUsage_Get") is { } vram &&
                vram(_context, card.Index, out int used) == 0) return used;
            if (reading == AmdGpuReading.FullscreenFps && state.FramesStarted)
            {
                float fps = -1;
                Export<FrameGet>("ADL2_Adapter_FrameMetrics_Get")?.Invoke(_context, card.Index, 0, ref fps);
                return fps;
            }
            if (reading == AmdGpuReading.Od5CoreClock10KHz) return state.Activity?.EngineClock;
            if (reading == AmdGpuReading.Od5MemoryClock10KHz) return state.Activity?.MemoryClock;
            if (reading == AmdGpuReading.Od5CoreMillivolts) return state.Activity?.Vddc;
            if (reading == AmdGpuReading.Od5CoreLoad) return state.Activity?.Load;
            if (reading == AmdGpuReading.Od5TemperatureMilliC && Export<TemperatureGet>("ADL2_Overdrive5_Temperature_Get") is { } temp)
            {
                var value = new Temperature();
                return temp(_context, card.Index, 0, ref value) == 0 ? value.Value : null;
            }
            if (reading is AmdGpuReading.Od5FanRpm or AmdGpuReading.Od5FanPercent &&
                Export<FanGet>("ADL2_Overdrive5_FanSpeed_Get") is { } fan)
            {
                var value = new FanSpeed { Kind = reading == AmdGpuReading.Od5FanRpm ? 2 : 1 };
                return fan(_context, card.Index, 0, ref value) == 0 ? value.Value : null;
            }
            if (reading == AmdGpuReading.Od6Power256Watts && Export<PowerGet>("ADL2_Overdrive6_CurrentPower_Get") is { } power)
            {
                int value = 0;
                return power(_context, card.Index, index, ref value) == 0 ? value : null;
            }
            if (reading == AmdGpuReading.OdnTemperature && Export<OdnTemperatureGet>("ADL2_OverdriveN_Temperature_Get") is { } odn)
            {
                int value = 0;
                return odn(_context, card.Index, index, ref value) == 0 ? value : null;
            }
        }
        catch { /* Отдельный экспорт может отсутствовать в старом драйвере. */ }
        return null;
    }

    public void Dispose()
    {
        foreach (var (index, state) in _states)
        {
            if (_context == IntPtr.Zero) break;
            try { if (state.FramesStarted) Export<FrameStartStop>("ADL2_Adapter_FrameMetrics_Stop")?.Invoke(_context, index, 0); } catch { }
            try { if (state.PmStarted) Export<PmStop>("ADL2_Adapter_PMLog_Stop")?.Invoke(_context, index, state.Device); } catch { }
            try { if (state.Device != 0) Export<PmDeviceDestroy>("ADL2_Device_PMLog_Device_Destroy")?.Invoke(_context, state.Device); } catch { }
        }
        _states.Clear();
        if (_context != IntPtr.Zero) { try { Export<Destroy>("ADL2_Main_Control_Destroy")?.Invoke(_context); } catch { } }
        _context = IntPtr.Zero;
        if (_library != IntPtr.Zero) NativeLibrary.Free(_library);
        _library = IntPtr.Zero;
        _exports.Clear();
        _cards = [];
    }
}
