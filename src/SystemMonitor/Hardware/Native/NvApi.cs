using System.Runtime.InteropServices;
using SystemMonitor.Services;

namespace SystemMonitor.Hardware.Native;

/// Direct access to the NVIDIA driver user-mode interface (nvapi64.dll),
/// which ships with the GPU driver - no third-party applications involved.
public static class NvApi
{
    private static bool _initTried;
    private static bool _ok;
    private static IntPtr _dll;
    private static QueryInterfaceFn? _queryInterface;

    private delegate IntPtr QueryInterfaceFn(uint id);
    private delegate int GenericFn(IntPtr gpu);

    private static IntPtr _initFn;
    private static IntPtr _uninitFn;
    private static IntPtr _enumPhysFn;
    private static IntPtr _nameFn;
    private static IntPtr _thermalFn;
    private static IntPtr _clocksFn;
    private static IntPtr _memInfoFn;
    private static IntPtr _tachFn;

    [DllImport("kernel32.dll", CharSet = CharSet.Ansi)]
    private static extern IntPtr LoadLibraryA(string name);

    private static T GetDelegate<T>(IntPtr ptr) where T : class =>
        ptr == IntPtr.Zero ? throw new InvalidOperationException() : Marshal.GetDelegateForFunctionPointer<T>(ptr);

    public static bool Available
    {
        get
        {
            EnsureInit();
            return _ok;
        }
    }

    private static void EnsureInit()
    {
        if (_initTried) return;
        _initTried = true;
        try
        {
            _dll = LoadLibraryA("nvapi64.dll");
            if (_dll == IntPtr.Zero) { AppLog.Debug("nvapi64.dll not present"); return; }
            var qip = GetProcAddress(_dll, "nvapi_QueryInterface");
            if (qip == IntPtr.Zero) return;
            _queryInterface = GetDelegate<QueryInterfaceFn>(qip);

            _initFn = Q(0x0150E828);
            _uninitFn = Q(0xD22BDD7E);
            _enumPhysFn = Q(0xE5AC921F);
            _nameFn = Q(0xCEEE8E9F);
            _thermalFn = Q(0xE3640A56);
            _clocksFn = Q(0x1BD69F49);
            _memInfoFn = Q(0x07F9B368);
            _tachFn = Q(0x1BE08F16);

            if (_initFn == IntPtr.Zero || _enumPhysFn == IntPtr.Zero) return;

            var init = GetDelegate<GenericFn>(_initFn);
            int status = init(IntPtr.Zero);
            if (status != 0) { AppLog.Debug($"nvapi init failed 0x{status:X}"); return; }
            _ok = true;
            AppLog.Info("NVAPI initialized (direct NVIDIA driver access)");
        }
        catch (Exception ex)
        {
            AppLog.Debug($"nvapi unavailable: {ex.Message}");
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Ansi)]
    private static extern IntPtr GetProcAddress(IntPtr module, string name);

    private static IntPtr Q(uint id)
    {
        try { return _queryInterface!(id); }
        catch { return IntPtr.Zero; }
    }

    public sealed class GpuInfo
    {
        public string Name = "";
        public double? Temperature;
        public double? CoreClockMhz;
        public double? MemoryClockMhz;
        public double? MemoryUsedGb;
        public double? MemoryTotalGb;
        public double? FanRpm;
    }

    public static List<GpuInfo> ReadGpus()
    {
        var list = new List<GpuInfo>();
        if (!Available) return list;
        try
        {
            var handles = new IntPtr[64];
            int count = 0;
            var enumFn = GetDelegate<EnumGpusFn>(_enumPhysFn);
            int st = enumFn(handles, out count);
            if (st != 0 || count == 0) return list;

            for (int i = 0; i < count; i++)
            {
                var g = new GpuInfo { Name = GetName(handles[i]) };
                g.Temperature = ReadTemp(handles[i]);
                var clocks = ReadClocks(handles[i]);
                g.CoreClockMhz = clocks?.core;
                g.MemoryClockMhz = clocks?.mem;
                g.MemoryUsedGb = ReadMemoryUsed(handles[i]);
                g.FanRpm = ReadTach(handles[i]);
                list.Add(g);
            }
        }
        catch (Exception ex)
        {
            AppLog.Debug($"nvapi read failed: {ex.Message}");
        }
        return list;
    }

    private delegate int EnumGpusFn([In, Out] IntPtr[] handles, out int count);
    private delegate int GetNameFn(IntPtr gpu, [Out] byte[] name, int len);

    private static string GetName(IntPtr gpu)
    {
        try
        {
            if (_nameFn == IntPtr.Zero) return "";
            var fn = GetDelegate<GetNameFn>(_nameFn);
            var buf = new byte[256];
            if (fn(gpu, buf, buf.Length) == 0)
            {
                int end = Array.IndexOf(buf, (byte)0);
                if (end > 0) return System.Text.Encoding.ASCII.GetString(buf, 0, end);
            }
        }
        catch { }
        return "";
    }

    private delegate int ThermalFn(IntPtr gpu, int sensorIndex, IntPtr settings);

    [StructLayout(LayoutKind.Sequential)]
    private struct NvThermalSettings
    {
        public uint Version;
        public uint Count;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 3)]
        public Sensor[] Sensors;

        [StructLayout(LayoutKind.Sequential)]
        public struct Sensor
        {
            public uint Controller;
            public uint DefaultMin;
            public uint DefaultMax;
            public uint CurrentTemp;
            public uint Target;
        }
    }

    private static double? ReadTemp(IntPtr gpu)
    {
        try
        {
            if (_thermalFn == IntPtr.Zero) return null;
            var s = new NvThermalSettings
            {
                Version = (uint)Marshal.SizeOf<NvThermalSettings>() | 0x10000,
                Sensors = new NvThermalSettings.Sensor[3]
            };
            var ptr = Marshal.AllocHGlobal(Marshal.SizeOf<NvThermalSettings>());
            try
            {
                Marshal.StructureToPtr(s, ptr, false);
                var fn = GetDelegate<ThermalFn>(_thermalFn);
                if (fn(gpu, 0, ptr) != 0) return null;
                var res = Marshal.PtrToStructure<NvThermalSettings>(ptr);
                if (res.Count > 0) return res.Sensors[0].CurrentTemp;
            }
            finally { Marshal.FreeHGlobal(ptr); }
        }
        catch { }
        return null;
    }

    private delegate int ClocksFn(IntPtr gpu, IntPtr clocks);

    [StructLayout(LayoutKind.Sequential)]
    private struct NvClocks
    {
        public uint Version;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 64)]
        public uint[] Clock;

        public static NvClocks Create() => new()
        {
            Version = (uint)(4 + 64 * 4) | 0x10000,
            Clock = new uint[64]
        };
    }

    private static (double? core, double? mem)? ReadClocks(IntPtr gpu)
    {
        try
        {
            if (_clocksFn == IntPtr.Zero) return null;
            var c = NvClocks.Create();
            var ptr = Marshal.AllocHGlobal(Marshal.SizeOf<NvClocks>());
            try
            {
                Marshal.StructureToPtr(c, ptr, false);
                var fn = GetDelegate<ClocksFn>(_clocksFn);
                if (fn(gpu, ptr) != 0) return null;
                var res = Marshal.PtrToStructure<NvClocks>(ptr);
                double? core = res.Clock[0] > 0 ? res.Clock[0] / 1000.0 : null;
                double? mem = res.Clock[4] > 0 ? res.Clock[4] / 1000.0 : null;
                return (core, mem);
            }
            finally { Marshal.FreeHGlobal(ptr); }
        }
        catch { return null; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NvMemoryInfo
    {
        public uint Version;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 64)]
        public uint[] Values;

        public static NvMemoryInfo Create() => new()
        {
            Version = (uint)(4 + 64 * 4) | 0x10000,
            Values = new uint[64]
        };
    }

    /// values[4] = current dedicated usage KB (verified empirically on modern drivers)
    private static double? ReadMemoryUsed(IntPtr gpu)
    {
        try
        {
            if (_memInfoFn == IntPtr.Zero) return null;
            var m = NvMemoryInfo.Create();
            var ptr = Marshal.AllocHGlobal(Marshal.SizeOf<NvMemoryInfo>());
            try
            {
                Marshal.StructureToPtr(m, ptr, false);
                var fn = GetDelegate<ClocksFn>(_memInfoFn);
                if (fn(gpu, ptr) != 0) return null;
                var res = Marshal.PtrToStructure<NvMemoryInfo>(ptr);
                double used = res.Values[4] / 1048576.0;
                return used > 0 ? used : null;
            }
            finally { Marshal.FreeHGlobal(ptr); }
        }
        catch { return null; }
    }

    private delegate int TachFn(IntPtr gpu, out uint rpm);

    private static double? ReadTach(IntPtr gpu)
    {
        try
        {
            if (_tachFn == IntPtr.Zero) return null;
            var fn = GetDelegate<TachFn>(_tachFn);
            if (fn(gpu, out var rpm) == 0 && rpm > 0 && rpm != 0xFFFFFFFF) return rpm;
        }
        catch { }
        return null;
    }
}
