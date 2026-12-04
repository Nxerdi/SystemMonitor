// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
using System.Runtime.InteropServices;
using System.Text;

namespace SystemMonitor.Hardware.Native.Pawn.Nvidia;

/// <summary>Только чтение NVAPI/NVML. Неподдерживаемые вызовы возвращают null.</summary>
public sealed class NativeNvidiaApi : INvidiaApi
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr QueryInterface(uint id);
    private delegate int Init();
    private delegate int Enumerate([Out] IntPtr[] handles, out int count);
    private delegate int Name(IntPtr gpu, StringBuilder name);
    private delegate int Bus(IntPtr gpu, out uint bus);
    private delegate int GpuBuffer(IntPtr gpu, [In, Out] byte[] data);
    private delegate int Thermal(IntPtr gpu, int target, [In, Out] byte[] data);
    private delegate int NvmlCount(out uint count);
    private delegate int NvmlHandleByIndex(uint index, out IntPtr handle);
    private delegate int NvmlPciInfo(IntPtr gpu, [Out] byte[] info);
    private delegate int NvmlPower(IntPtr gpu, out uint milliwatts);
    private delegate int NvmlThroughput(IntPtr gpu, int counter, out uint kilobytes);

    private delegate int NvmlName(IntPtr gpu, StringBuilder name, uint length);
    private delegate int NvmlUInt(IntPtr gpu, out uint value);
    private delegate int NvmlIndexedUInt(IntPtr gpu, uint index, out uint value);
    private delegate int NvmlBuffer(IntPtr gpu, [Out] byte[] data);

    private double? ReadNvml(NvidiaCard card, NvidiaReading reading, int index)
    {
        if (!_nvmlHandles.TryGetValue(card.Index, out var gpu)) return null;
        try
        {
            if (reading is NvidiaReading.MemoryTotalBytes or NvidiaReading.MemoryFreeBytes)
            {
                var fn = Export<NvmlBuffer>(_nvml, "nvmlDeviceGetMemoryInfo");
                var data = new byte[24];
                return fn is not null && fn(gpu, data) == 0 ? U64(data, reading == NvidiaReading.MemoryTotalBytes ? 0 : 8) : null;
            }
            if (reading is NvidiaReading.CoreLoad or NvidiaReading.MemoryControllerLoad)
            {
                var fn = Export<NvmlBuffer>(_nvml, "nvmlDeviceGetUtilizationRates");
                var data = new byte[8];
                return fn is not null && fn(gpu, data) == 0 ? U32(data, reading == NvidiaReading.CoreLoad ? 0 : 4) : null;
            }
            string? export = reading switch
            {
                NvidiaReading.CoreTemperature => "nvmlDeviceGetTemperature",
                NvidiaReading.CoreClockKHz or NvidiaReading.MemoryClockKHz => "nvmlDeviceGetClockInfo",
                NvidiaReading.FanPercent when index == 1 => "nvmlDeviceGetFanSpeed",
                NvidiaReading.PackageMilliwatts => "nvmlDeviceGetPowerUsage",
                NvidiaReading.PcieRxKBytes or NvidiaReading.PcieTxKBytes => "nvmlDeviceGetPcieThroughput",
                _ => null
            };
            if (export is null) return null;
            uint value;
            int status;
            if (reading is NvidiaReading.FanPercent or NvidiaReading.PackageMilliwatts)
            {
                var fn = Export<NvmlUInt>(_nvml, export);
                if (fn is null) return null;
                status = fn(gpu, out value);
            }
            else
            {
                var fn = Export<NvmlIndexedUInt>(_nvml, export);
                if (fn is null) return null;
                uint kind = reading == NvidiaReading.MemoryClockKHz ? 2u : reading == NvidiaReading.PcieRxKBytes ? 1u : 0u;
                status = fn(gpu, kind, out value);
            }
            return status == 0 ? value * (reading is NvidiaReading.CoreClockKHz or NvidiaReading.MemoryClockKHz ? 1000d : 1d) : null;
        }
        catch { return null; }
    }

    private IntPtr _nvapi;
    private IntPtr _nvml;
    private Init? _nvapiShutdown;
    private Init? _nvmlShutdown;
    private bool _nvapiStarted;
    private bool _nvmlStarted;
    private QueryInterface? _query;
    private readonly Dictionary<int, IntPtr> _nvapiHandles = [];
    private readonly Dictionary<int, IntPtr> _nvmlHandles = [];
    private readonly Dictionary<IntPtr, uint> _thermalMasks = [];
    private IReadOnlyList<NvidiaCard> _cards = [];

    public bool TryOpen()
    {
        Dispose();
        if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess) return false;
        try
        {
            // Только два доверенных расположения nvml.dll из драйвера NVIDIA.
            string system = Path.Combine(Environment.SystemDirectory, "nvml.dll");
            string programFiles = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "NVIDIA Corporation", "NVSMI", "nvml.dll");
            string? nvmlPath = new[] { system, programFiles }.FirstOrDefault(File.Exists);
            if (nvmlPath is not null && NativeLibrary.TryLoad(nvmlPath, out _nvml))
            {
                var nvmlInit = Export<Init>(_nvml, "nvmlInit_v2") ?? Export<Init>(_nvml, "nvmlInit");
                _nvmlStarted = nvmlInit is not null && nvmlInit() == 0;
                if (_nvmlStarted) _nvmlShutdown = Export<Init>(_nvml, "nvmlShutdown");
            }
            try
            {
                if (NativeLibrary.TryLoad(Path.Combine(Environment.SystemDirectory, "nvapi64.dll"), out _nvapi) &&
                    NativeLibrary.TryGetExport(_nvapi, "nvapi_QueryInterface", out var query))
                {
                    _query = Marshal.GetDelegateForFunctionPointer<QueryInterface>(query);
                    var initialize = Nvapi<Init>(0x0150E828);
                    _nvapiStarted = initialize is not null && initialize() == 0;
                    if (_nvapiStarted) _nvapiShutdown = Nvapi<Init>(0xD22BDD7E);
                }
            }
            catch { /* NVML remains available for compute-only cards. */ }
            var enumerate = Nvapi<Enumerate>(0xE5AC921F);

            var handles = new IntPtr[64];
            int count = 0;
            if (!_nvapiStarted || enumerate is null || enumerate(handles, out count) != 0 || count is < 1 or > 64) count = 0;
            var getName = Nvapi<Name>(0xCEEE8E9F);
            var getBus = Nvapi<Bus>(0x1BE0B8E5);
            var cards = new List<NvidiaCard>();
            for (int i = 0; i < count; i++)
            {
                if (handles[i] == IntPtr.Zero) continue;
                var title = new StringBuilder(64);
                if (getName is null || getName(handles[i], title) != 0) title.Append("NVIDIA GPU");
                uint? bus = getBus is not null && getBus(handles[i], out uint busId) == 0 ? busId : null;
                _nvapiHandles[i] = handles[i];
                cards.Add(new NvidiaCard(i, title.ToString(), bus));
            }
            var countNvml = Export<NvmlCount>(_nvml, "nvmlDeviceGetCount_v2");
            var byIndex = Export<NvmlHandleByIndex>(_nvml, "nvmlDeviceGetHandleByIndex_v2");
            var pciInfo = Export<NvmlPciInfo>(_nvml, "nvmlDeviceGetPciInfo_v2");

            if (_nvmlStarted && countNvml is not null && byIndex is not null &&
                countNvml(out uint nvmlCount) == 0)
            {
                for (uint i = 0; i < Math.Min(nvmlCount, 64); i++)
                {
                    if (byIndex(i, out var handle) != 0 || handle == IntPtr.Zero) continue;
                    var info = new byte[64];
                    uint? bus = pciInfo is not null && pciInfo(handle, info) == 0 ? U32(info, 20) : null;
                    var existing = bus.HasValue ? cards.FirstOrDefault(c => c.PciBus == bus) : null;
                    if (existing is not null) _nvmlHandles[existing.Index] = handle;
                    else
                    {
                        var title = new StringBuilder(96);
                        var name = Export<NvmlName>(_nvml, "nvmlDeviceGetName");
                        if (name is null || name(handle, title, 96) != 0) title.Append("NVIDIA GPU");
                        int cardIndex = cards.Count == 0 ? 0 : cards.Max(c => c.Index) + 1;
                        cards.Add(new NvidiaCard(cardIndex, title.ToString(), bus));
                        _nvmlHandles[cardIndex] = handle;
                    }
                }
            }

            _cards = cards;
            if (cards.Count > 0) return true;
        }
        catch { /* Отсутствующий драйвер или несовместимый ABI — обычное отсутствие модуля. */ }
        Dispose();
        return false;
    }

    public IReadOnlyList<NvidiaCard> Cards() => _cards;

    public double? Read(NvidiaCard card, NvidiaReading reading, int index = 0)
    {
        if (!_nvapiHandles.TryGetValue(card.Index, out var gpu)) return ReadNvml(card, reading, index);
        try
        {
            if (reading is NvidiaReading.PackageMilliwatts or NvidiaReading.PcieRxKBytes or NvidiaReading.PcieTxKBytes)
            {
                if (!_nvmlHandles.TryGetValue(card.Index, out var nvml)) return null;
                if (reading == NvidiaReading.PackageMilliwatts)
                {
                    var power = Export<NvmlPower>(_nvml, "nvmlDeviceGetPowerUsage");
                    return power is not null && power(nvml, out uint mw) == 0 ? mw : null;
                }
                var throughput = Export<NvmlThroughput>(_nvml, "nvmlDeviceGetPcieThroughput");
                int counter = reading == NvidiaReading.PcieRxKBytes ? 1 : 0;
                return throughput is not null && throughput(nvml, counter, out uint kb) == 0 ? kb : null;
            }
            double? value = reading switch
            {
                NvidiaReading.CoreTemperature => CoreTemperature(gpu),
                NvidiaReading.HotSpotTemperature => HotSpot(gpu, card.Name),
                NvidiaReading.CoreClockKHz => Clock(gpu, 0),
                NvidiaReading.MemoryClockKHz => Clock(gpu, 4),
                NvidiaReading.FanRpm => Fan(gpu, index, false),
                NvidiaReading.FanPercent => Fan(gpu, index, true),
                NvidiaReading.CoreLoad => Load(gpu, 0),
                NvidiaReading.MemoryControllerLoad => Load(gpu, 1),
                NvidiaReading.VideoLoad => Load(gpu, 2),
                NvidiaReading.BusLoad => Load(gpu, 3),
                NvidiaReading.GpuPowerPercentMilli => PowerPercent(gpu, 0),
                NvidiaReading.BoardPowerPercentMilli => PowerPercent(gpu, 1),
                NvidiaReading.CoreMicrovolts => CoreMicrovolts(gpu),
                NvidiaReading.MemoryTotalBytes => Memory(gpu, false),
                NvidiaReading.MemoryFreeBytes => Memory(gpu, true),
                _ => null
            };
            return value ?? ReadNvml(card, reading, index);
        }
        catch { return ReadNvml(card, reading, index); }
    }

    private static uint U32(byte[] b, int offset) => BitConverter.ToUInt32(b, offset);
    private static ulong U64(byte[] b, int offset) => BitConverter.ToUInt64(b, offset);
    private static byte[] Buffer(int size, int version)
    {
        var data = new byte[size];
        BitConverter.GetBytes((uint)(size | (version << 16))).CopyTo(data, 0);
        return data;
    }
    private byte[]? Call(uint id, IntPtr gpu, int size, int version)
    {
        var fn = Nvapi<GpuBuffer>(id);
        if (fn is null) return null;
        var data = Buffer(size, version);
        return fn(gpu, data) == 0 ? data : null;
    }
    private double? CoreTemperature(IntPtr gpu)
    {
        var fn = Nvapi<Thermal>(0xE3640A56);
        if (fn is null) return null;
        // NV_GPU_THERMAL_SETTINGS v2: версия, число датчиков, затем до трёх записей по 20 байт
        // (controller, defaultMin, defaultMax, currentTemp, target). Как у LHM: индекс датчика All (15),
        // ядро — запись с target = GPU (1).
        var data = Buffer(68, 2);
        BitConverter.GetBytes(3u).CopyTo(data, 4);
        if (fn(gpu, 15, data) != 0) return null;
        int count = (int)Math.Min(U32(data, 4), 3);
        for (int i = 0; i < count; i++)
        {
            int entry = 8 + i * 20;
            if (U32(data, entry + 16) == 1) return U32(data, entry + 12);
        }
        return null;
    }
    private double? HotSpot(IntPtr gpu, string name)
    {
        if (name.StartsWith("NVIDIA GeForce RTX 50", StringComparison.OrdinalIgnoreCase)) return null;
        var fn = Nvapi<GpuBuffer>(0x65FE3AAD);
        if (fn is null) return null;
        if (!_thermalMasks.TryGetValue(gpu, out uint mask))
        {
            mask = 0;
            // LHM находит поддерживаемый набор каналов последовательным опросом маски.
            for (int bit = 0; bit < 32; bit++)
            {
                var probe = Buffer(168, 2);
                BitConverter.GetBytes(1u << bit).CopyTo(probe, 4);
                if (fn(gpu, probe) != 0) break;
                mask = bit == 31 ? uint.MaxValue : (2u << bit) - 1;
            }
            _thermalMasks[gpu] = mask;
        }
        if (mask == 0) return null;
        var data = Buffer(168, 2);
        BitConverter.GetBytes(mask).CopyTo(data, 4);
        if (fn(gpu, data) != 0) return null;
        // Для RTX 30/40 hotspot — канал 1, значение в 1/256 °C.
        int raw = BitConverter.ToInt32(data, 40 + 4);
        return raw > 0 ? raw / 256.0 : null;
    }
    private double? Clock(IntPtr gpu, int domain)
    {
        var data = Call(0xDCB616C3, gpu, 264, 1) ??
            Call(0xDCB616C3, gpu, 264, 2) ?? Call(0xDCB616C3, gpu, 264, 3);
        int offset = 8 + domain * 8;
        return data is not null && (U32(data, offset) & 1) != 0 ? U32(data, offset + 4) : null;
    }
    private double? Fan(IntPtr gpu, int id, bool percent)
    {
        var data = Call(0x35AED5E8, gpu, 1704, 1);
        if (data is null) return null;
        int count = (int)Math.Min(U32(data, 4), 32);
        for (int i = 0; i < count; i++)
        {
            int offset = 40 + i * 52;
            if (U32(data, offset) == id) return U32(data, offset + (percent ? 16 : 4));
        }
        return null;
    }
    private double? Load(IntPtr gpu, int domain)
    {
        var data = Call(0x60DED2ED, gpu, 72, 1);
        int offset = 8 + domain * 8;
        if (data is not null && U32(data, offset) != 0) return U32(data, offset + 4);
        data = Call(0x189A1FDF, gpu, 136, 1);
        offset = 8 + domain * 16;
        return data is not null && U32(data, offset) != 0 ? U32(data, offset + 4) : null;
    }
    private double? PowerPercent(IntPtr gpu, int domain)
    {
        var data = Call(0x0EDCF624E, gpu, 72, 1);
        if (data is null) return null;
        int count = (int)Math.Min(U32(data, 4), 4);
        for (int i = 0; i < count; i++)
        {
            int offset = 8 + i * 16;
            if (U32(data, offset) == domain) return U32(data, offset + 8);
        }
        return null;
    }
    private double? CoreMicrovolts(IntPtr gpu)
    {
        var data = Call(0x465F9BCF, gpu, 76, 1);
        return data is null ? null : U64(data, 40);
    }
    private double? Memory(IntPtr gpu, bool free)
    {
        var data = Call(0xC0599498, gpu, 80, 1);
        return data is null ? null : U64(data, free ? 40 : 8);
    }
    // Обёртки над функциями драйвера создаются один раз: Update() идёт каждую секунду, а вызовов за тик ~25.
    private readonly Dictionary<(uint, Type), Delegate?> _nvapiCache = [];
    private readonly Dictionary<(string, Type), Delegate?> _exportCache = [];

    private T? Nvapi<T>(uint id) where T : Delegate
    {
        if (_query is null) return null;
        if (_nvapiCache.TryGetValue((id, typeof(T)), out var cached)) return (T?)cached;
        IntPtr pointer = _query(id);
        var created = pointer == IntPtr.Zero ? null : Marshal.GetDelegateForFunctionPointer<T>(pointer);
        _nvapiCache[(id, typeof(T))] = created;
        return created;
    }

    private T? Export<T>(IntPtr library, string name) where T : Delegate
    {
        if (library == IntPtr.Zero) return null;
        if (_exportCache.TryGetValue((name, typeof(T)), out var cached)) return (T?)cached;
        var created = NativeLibrary.TryGetExport(library, name, out var pointer)
            ? Marshal.GetDelegateForFunctionPointer<T>(pointer) : null;
        _exportCache[(name, typeof(T))] = created;
        return created;
    }

    public void Dispose()
    {
        if (_nvmlStarted) { try { _nvmlShutdown?.Invoke(); } catch { } }
        if (_nvapiStarted) { try { _nvapiShutdown?.Invoke(); } catch { } }
        _nvmlStarted = _nvapiStarted = false;
        if (_nvml != IntPtr.Zero) NativeLibrary.Free(_nvml);
        if (_nvapi != IntPtr.Zero) NativeLibrary.Free(_nvapi);
        _nvml = _nvapi = IntPtr.Zero;
        _query = null;
        _nvapiCache.Clear();
        _exportCache.Clear();
        _nvapiShutdown = _nvmlShutdown = null;
        _nvmlHandles.Clear();
        _nvapiHandles.Clear();
        _thermalMasks.Clear();
        _cards = [];
    }
}
