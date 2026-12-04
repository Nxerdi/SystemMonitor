// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
using System.Runtime.InteropServices;

namespace SystemMonitor.Hardware.Native.Pawn.IntelGpu;

/// <summary>Только чтение из Intel Graphics Control Library, без PawnIO.</summary>
public sealed class NativeIntelGpuApi : IIntelGpuApi
{
    private const string Dll = "ControlLib.dll";
    private const int MaxDevices = 64, MaxFans = 5, PsuCount = 5;
    private IntPtr _library, _apiHandle;
    private IReadOnlyList<IntelGpuCard> _cards = [];
    private readonly Dictionary<int, IntPtr> _handles = [];
    private readonly Dictionary<int, Telemetry> _telemetry = [];
    private readonly Dictionary<int, int> _fanCounts = [];
    private readonly Dictionary<int, double> _memoryClocks = [];
    private readonly Dictionary<int, (double Total, double Used)> _memory = [];

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int ctlInit(ref InitArgs args, out IntPtr handle);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int ctlClose(IntPtr handle);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int ctlEnumerateDevices(IntPtr api, ref uint count, [Out] IntPtr[]? handles);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int ctlGetDeviceProperties(IntPtr handle, ref DeviceProperties properties);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int ctlPowerTelemetryGet(IntPtr handle, ref Telemetry telemetry);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int ctlEnumFrequencyDomains(IntPtr handle, ref uint count, [Out] IntPtr[]? domains);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int ctlFrequencyGetProperties(IntPtr handle, ref FrequencyProperties properties);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int ctlFrequencyGetState(IntPtr handle, ref FrequencyState state);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int ctlEnumFans(IntPtr handle, ref uint count, [Out] IntPtr[]? fans);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int ctlFanGetState(IntPtr handle, int units, ref int speed);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int ctlEnumMemoryModules(IntPtr handle, ref uint count, [Out] IntPtr[]? modules);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int ctlMemoryGetProperties(IntPtr handle, ref MemoryProperties properties);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int ctlMemoryGetState(IntPtr handle, ref MemoryState state);

    [StructLayout(LayoutKind.Sequential)]
    private struct ApplicationId
    {
        public uint Data1;
        public ushort Data2, Data3;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)] public byte[] Data4;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct InitArgs
    {
        public uint Size;
        public byte Version;
        public uint AppVersion, Flags, SupportedVersion;
        public ApplicationId ApplicationUID;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct FirmwareVersion { public ulong Major, Minor, Build; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Bdf { public byte Bus, Device, Function; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    private struct DeviceProperties
    {
        public uint Size;
        public byte Version;
        public IntPtr DeviceId;
        public uint DeviceIdSize;
        public int DeviceType;
        public uint SupportedSubfunctions;
        public ulong DriverVersion;
        public FirmwareVersion Firmware;
        public uint VendorId, PciDeviceId, RevisionId, EusPerSubslice, SubslicesPerSlice, Slices;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 100)] public string Name;
        public uint GraphicsAdapterProperties, Frequency;
        public ushort SubsystemId, SubsystemVendorId;
        public Bdf AdapterBdf;
        public uint XeCores;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 112)] public byte[] Reserved;
    }
    [StructLayout(LayoutKind.Explicit)]
    private struct DataValue
    {
        [FieldOffset(0)] public sbyte I8;
        [FieldOffset(0)] public byte U8;
        [FieldOffset(0)] public short I16;
        [FieldOffset(0)] public ushort U16;
        [FieldOffset(0)] public int I32;
        [FieldOffset(0)] public uint U32;
        [FieldOffset(0)] public long I64;
        [FieldOffset(0)] public ulong U64;
        [FieldOffset(0)] public float Float;
        [FieldOffset(0)] public double Double;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Item
    {
        [MarshalAs(UnmanagedType.I1)] public bool Supported;
        public int Units, Type;
        public DataValue Value;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Psu
    {
        [MarshalAs(UnmanagedType.I1)] public bool Supported;
        public int Type;
        public Item Energy, Voltage;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Telemetry
    {
        public uint Size;
        public byte Version;
        public Item Timestamp, GpuEnergy, GpuVoltage, GpuClock, GpuTemperature,
            GlobalActivity, RenderActivity, MediaActivity;
        [MarshalAs(UnmanagedType.I1)] public bool GpuPowerLimited;
        [MarshalAs(UnmanagedType.I1)] public bool GpuTemperatureLimited;
        [MarshalAs(UnmanagedType.I1)] public bool GpuCurrentLimited;
        [MarshalAs(UnmanagedType.I1)] public bool GpuVoltageLimited;
        [MarshalAs(UnmanagedType.I1)] public bool GpuUtilizationLimited;
        public Item VramEnergy, VramVoltage, VramClock, VramEffectiveClock,
            VramReadCounter, VramWriteCounter, VramTemperature;
        [MarshalAs(UnmanagedType.I1)] public bool VramPowerLimited;
        [MarshalAs(UnmanagedType.I1)] public bool VramTemperatureLimited;
        [MarshalAs(UnmanagedType.I1)] public bool VramCurrentLimited;
        [MarshalAs(UnmanagedType.I1)] public bool VramVoltageLimited;
        [MarshalAs(UnmanagedType.I1)] public bool VramUtilizationLimited;
        public Item TotalEnergy;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = PsuCount)] public Psu[] Psu;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = MaxFans)] public Item[] FanSpeed;
        public Item GpuVrTemp, VramVrTemp, SaVrTemp, GpuEffectiveClock,
            GpuOverVoltagePercent, GpuPowerPercent, GpuTemperaturePercent,
            VramReadBandwidth, VramWriteBandwidth;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct FrequencyProperties
    {
        public uint Size;
        public byte Version;
        public int Type;
        [MarshalAs(UnmanagedType.I1)] public bool CanControl;
        public double Min, Max;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct FrequencyState
    {
        public uint Size;
        public byte Version;
        public double CurrentVoltage, Request, Tdp, Efficient, Actual;
        public uint ThrottleReasons;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryProperties
    {
        public uint Size;
        public byte Version;
        public int Type, Location;
        public ulong PhysicalSize;
        public int BusWidth, Channels;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryState
    {
        public uint Size;
        public byte Version;
        public ulong Free, Total;
    }

    public bool TryOpen()
    {
        Dispose();
        if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess) return false;
        try
        {
            string path = Path.Combine(Environment.SystemDirectory, Dll);
            if (!NativeLibrary.TryLoad(path, out _library) ||
                !NativeLibrary.TryGetExport(_library, "ctlInit", out _) ||
                !NativeLibrary.TryGetExport(_library, "ctlEnumerateDevices", out _))
            { Dispose(); return false; }
            var args = new InitArgs { Size = (uint)Marshal.SizeOf<InitArgs>(), Version = 0,
                AppVersion = (1u << 16) | 1, Flags = 1,
                ApplicationUID = new ApplicationId { Data4 = new byte[8] } };
            if (ctlInit(ref args, out _apiHandle) != 0 || _apiHandle == IntPtr.Zero)
            { Dispose(); return false; }
            uint count = 0;
            if (ctlEnumerateDevices(_apiHandle, ref count, null) != 0 || count == 0)
            { Dispose(); return false; }
            count = Math.Min(count, MaxDevices);
            var handles = new IntPtr[count];
            if (ctlEnumerateDevices(_apiHandle, ref count, handles) != 0)
            { Dispose(); return false; }
            var cards = new List<IntelGpuCard>();
            for (int i = 0; i < count; i++)
            {
                var p = new DeviceProperties { Size = (uint)Marshal.SizeOf<DeviceProperties>(), Version = 2 };
                if (ctlGetDeviceProperties(handles[i], ref p) != 0 || p.DeviceType != 1 || p.VendorId != 0x8086)
                    continue;
                // IGCL даёт флаг integrated; LHM тоже определяет класс адаптера по нему.
                var card = new IntelGpuCard(i, p.Name ?? "Intel GPU", p.PciDeviceId,
                    (p.GraphicsAdapterProperties & 1) != 0);
                cards.Add(card);
                _handles[i] = handles[i];
                _fanCounts[i] = CountFans(handles[i]);
            }
            _cards = cards;
            if (cards.Count > 0) return true;
        }
        catch { /* Отсутствующий экспорт и несовместимый ABI трактуем как отсутствие IGCL. */ }
        Dispose();
        return false;
    }

    public IReadOnlyList<IntelGpuCard> Cards() => _cards;
    public int FanCount(IntelGpuCard card) => _fanCounts.GetValueOrDefault(card.Index);

    public void BeginUpdate(IntelGpuCard card)
    {
        if (!_handles.TryGetValue(card.Index, out IntPtr handle)) return;
        _telemetry.Remove(card.Index);
        _memoryClocks.Remove(card.Index);
        _memory.Remove(card.Index);
        var t = new Telemetry { Size = (uint)Marshal.SizeOf<Telemetry>(), Version = 1,
            Psu = new Psu[PsuCount], FanSpeed = new Item[MaxFans] };
        try { if (ctlPowerTelemetryGet(handle, ref t) == 0) _telemetry[card.Index] = t; }
        catch (EntryPointNotFoundException) { }
        if (!card.Integrated)
        {
            ReadMemoryClock(card.Index, handle);
            ReadMemory(card.Index, handle);
        }
    }

    public IntelGpuValue? Read(IntelGpuCard card, IntelGpuReading reading, int index = 0)
    {
        if (!_handles.TryGetValue(card.Index, out IntPtr handle)) return null;
        if (reading == IntelGpuReading.MemoryClock && _memoryClocks.TryGetValue(card.Index, out double frequency))
            return new(frequency);
        if (reading == IntelGpuReading.MemoryTotalBytes && _memory.TryGetValue(card.Index, out var memory))
            return new(memory.Total);
        if (reading == IntelGpuReading.MemoryUsedBytes && _memory.TryGetValue(card.Index, out memory))
            return new(memory.Used);
        if (reading == IntelGpuReading.FanRpm) return ReadFan(handle, index);
        if (!_telemetry.TryGetValue(card.Index, out Telemetry t)) return null;
        Item item = reading switch
        {
            IntelGpuReading.Timestamp => t.Timestamp,
            IntelGpuReading.GpuEnergy => t.GpuEnergy,
            IntelGpuReading.TotalEnergy => t.TotalEnergy,
            IntelGpuReading.CoreTemperature => t.GpuTemperature,
            IntelGpuReading.MemoryTemperature => t.VramTemperature,
            IntelGpuReading.CoreClock => t.GpuClock,
            IntelGpuReading.MemoryClock => t.VramClock,
            IntelGpuReading.CoreVoltage => t.GpuVoltage,
            IntelGpuReading.MemoryVoltage => t.VramVoltage,
            IntelGpuReading.GlobalActivity => t.GlobalActivity,
            IntelGpuReading.RenderActivity => t.RenderActivity,
            IntelGpuReading.MediaActivity => t.MediaActivity,
            IntelGpuReading.MemoryReadBandwidth => t.VramReadBandwidth,
            IntelGpuReading.MemoryWriteBandwidth => t.VramWriteBandwidth,
            _ => default
        };
        double? value = Decode(item);
        if (value is null) return null;
        IntelGpuUnit unit = item.Units switch
        {
            14 => IntelGpuUnit.MegabytesPerSecond,
            12 => IntelGpuUnit.GigabytesPerSecond,
            _ => IntelGpuUnit.Native
        };
        return new(value.Value, unit);
    }

    private static double? Decode(Item item)
    {
        if (!item.Supported) return null;
        double value = item.Type switch
        {
            0 => item.Value.I8, 1 => item.Value.U8, 2 => item.Value.I16, 3 => item.Value.U16,
            4 => item.Value.I32, 5 => item.Value.U32, 6 => item.Value.I64, 7 => item.Value.U64,
            8 => item.Value.Float, 9 => item.Value.Double, _ => double.NaN
        };
        return double.IsFinite(value) ? value : null;
    }

    private int CountFans(IntPtr handle)
    {
        try { uint count = 0; return ctlEnumFans(handle, ref count, null) == 0 ? (int)Math.Min(count, MaxFans) : 0; }
        catch (EntryPointNotFoundException) { return 0; }
    }
    private IntelGpuValue? ReadFan(IntPtr handle, int index)
    {
        try
        {
            uint count = (uint)MaxFans;
            var fans = new IntPtr[MaxFans];
            if (ctlEnumFans(handle, ref count, fans) != 0 || index < 0 || index >= count) return null;
            int speed = -1;
            return ctlFanGetState(fans[index], 0, ref speed) == 0 && speed >= 0 ? new(speed) : null;
        }
        catch (EntryPointNotFoundException) { return null; }
    }
    private void ReadMemoryClock(int index, IntPtr handle)
    {
        try
        {
            uint count = 0;
            if (ctlEnumFrequencyDomains(handle, ref count, null) != 0 || count == 0) return;
            count = Math.Min(count, 32);
            var domains = new IntPtr[count];
            if (ctlEnumFrequencyDomains(handle, ref count, domains) != 0) return;
            for (int i = 0; i < count; i++)
            {
                var p = new FrequencyProperties { Size = (uint)Marshal.SizeOf<FrequencyProperties>() };
                if (ctlFrequencyGetProperties(domains[i], ref p) != 0 || p.Type != 1) continue;
                var state = new FrequencyState { Size = (uint)Marshal.SizeOf<FrequencyState>() };
                if (ctlFrequencyGetState(domains[i], ref state) == 0 && state.Actual >= 0)
                { _memoryClocks[index] = state.Actual / 8; return; }
            }
        }
        catch (EntryPointNotFoundException) { }
    }
    private void ReadMemory(int index, IntPtr handle)
    {
        try
        {
            uint count = 0;
            if (ctlEnumMemoryModules(handle, ref count, null) != 0 || count == 0) return;
            count = Math.Min(count, 32);
            var modules = new IntPtr[count];
            if (ctlEnumMemoryModules(handle, ref count, modules) != 0) return;
            double total = 0, used = 0;
            for (int i = 0; i < count; i++)
            {
                var p = new MemoryProperties { Size = (uint)Marshal.SizeOf<MemoryProperties>() };
                if (ctlMemoryGetProperties(modules[i], ref p) != 0 || p.Location != 1) continue;
                var state = new MemoryState { Size = (uint)Marshal.SizeOf<MemoryState>() };
                if (ctlMemoryGetState(modules[i], ref state) != 0 || state.Total == 0 || state.Free > state.Total) continue;
                total += state.Total;
                used += state.Total - state.Free;
            }
            if (total > 0) _memory[index] = (total, used);
        }
        catch (EntryPointNotFoundException) { }
    }

    public void Dispose()
    {
        if (_apiHandle != IntPtr.Zero) { try { ctlClose(_apiHandle); } catch { } }
        _apiHandle = IntPtr.Zero;
        if (_library != IntPtr.Zero) NativeLibrary.Free(_library);
        _library = IntPtr.Zero;
        _cards = [];
        _handles.Clear();
        _telemetry.Clear();
        _fanCounts.Clear();
        _memoryClocks.Clear();
        _memory.Clear();
    }
}
