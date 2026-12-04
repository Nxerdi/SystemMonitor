using System.Runtime.InteropServices;

namespace SystemMonitor.Hardware.Native;

/// Low-level Windows CPU sampling: per-core load, frequencies, hybrid P/E map.
public static class NativeCpu
{
    private const int SystemProcessorPerformanceInformation = 8;

    [DllImport("ntdll.dll")]
    private static extern int NtQuerySystemInformation(int cls, IntPtr info, int len, out int returned);

    [DllImport("powrprof.dll")]
    private static extern int CallNtPowerInformation(int level, IntPtr inBuf, int inLen, IntPtr outBuf, int outLen);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetLogicalProcessorInformationEx(int relation, IntPtr buffer, ref uint length);

    private const int RelationProcessorCore = 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcPerfInfo
    {
        public long Idle;
        public long Kernel;
        public long User;
        public long Dpc;
        public long Interrupt;
        public ulong InterruptCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessorPowerInfo
    {
        public uint Number;
        public uint MaxMhz;
        public uint CurrentMhz;
        public uint MhzLimit;
        public uint MaxIdleState;
        public uint CurrentIdleState;
    }

    public sealed class Sample
    {
        public double? TotalLoad;
        public double[] CoreLoad = Array.Empty<double>();
        public uint[] CurrentMhz = Array.Empty<uint>();
        public uint[] BaseMhz = Array.Empty<uint>();
        /// per logical processor: 0 = E-core, >0 = P-core; null when unknown
        public byte[]? EfficiencyClass;
        public int PhysicalCores;
        /// physical cores in enumeration order: (affinityMask, efficiencyClass)
        public List<(ulong Mask, byte Eff)> CoreMap = new();
    }

    private static ProcPerfInfo[]? _prev;
    private static readonly object Gate = new();

    public static Sample Collect()
    {
        lock (Gate)
        {
            var s = new Sample();
            s.CoreLoad = ReadCoreLoads();
            var totalBusy = 0.0; var totalTime = 0.0;
            if (_prev != null && s.CoreLoad.Length > 0)
            {
                for (int i = 0; i < s.CoreLoad.Length; i++) { totalBusy += s.CoreLoad[i]; totalTime += 100; }
                s.TotalLoad = totalTime > 0 ? Math.Min(100, totalBusy / s.CoreLoad.Length) : null;
            }
            ReadFrequencies(s);
            s.EfficiencyClass = ReadEfficiencyMap(s);
            return s;
        }
    }

    private static double[] ReadCoreLoads()
    {
        int size = Marshal.SizeOf<ProcPerfInfo>();
        int count = Environment.ProcessorCount;
        var buf = Marshal.AllocHGlobal(size * count);
        try
        {
            int ret;
            int status = NtQuerySystemInformation(SystemProcessorPerformanceInformation, buf, size * count, out ret);
            if (status != 0 || ret < size) return Array.Empty<double>();

            var cur = new ProcPerfInfo[count];
            for (int i = 0; i < count; i++)
                cur[i] = Marshal.PtrToStructure<ProcPerfInfo>(buf + i * size);

            if (_prev == null || _prev.Length != count)
            {
                _prev = cur;
                return Array.Empty<double>();
            }

            var loads = new double[count];
            for (int i = 0; i < count; i++)
            {
                long idleD = cur[i].Idle - _prev[i].Idle;
                long kernD = cur[i].Kernel - _prev[i].Kernel;
                long userD = cur[i].User - _prev[i].User;
                long total = kernD + userD;
                loads[i] = total <= 0 ? 0 : Math.Clamp((total - idleD) * 100.0 / total, 0, 100);
            }
            _prev = cur;
            return loads;
        }
        catch (Exception ex)
        {
            Services.AppLog.Debug("native cpu loads failed: " + ex.Message);
            return Array.Empty<double>();
        }
        finally
        {
            Marshal.FreeHGlobal(buf);
        }
    }

    private static void ReadFrequencies(Sample s)
    {
        try
        {
            int item = Marshal.SizeOf<ProcessorPowerInfo>();
            int size = item * Environment.ProcessorCount;
            var buf = Marshal.AllocHGlobal(size);
            try
            {
                if (CallNtPowerInformation(11, IntPtr.Zero, 0, buf, size) == 0)
                {
                    var arr = new uint[Environment.ProcessorCount];
                    var basemhz = new uint[Environment.ProcessorCount];
                    for (int i = 0; i < Environment.ProcessorCount; i++)
                    {
                        var pi = Marshal.PtrToStructure<ProcessorPowerInfo>(buf + i * item);
                        arr[i] = pi.CurrentMhz;
                        basemhz[i] = pi.MaxMhz;
                    }
                    s.CurrentMhz = arr;
                    s.BaseMhz = basemhz;
                    Services.AppLog.Debug($"native freq: cpu0={arr[0]}MHz base={basemhz[0]}MHz");
                }
                else
                {
                    Services.AppLog.Debug("native freq: CallNtPowerInformation nonzero");
                }
            }
            finally { Marshal.FreeHGlobal(buf); }
        }
        catch (Exception ex) { Services.AppLog.Debug("native freq failed: " + ex.Message); }
    }

    /// Parses GetLogicalProcessorInformationEx(RelationProcessorCore).
    /// Layout verified on Win11: header 8 bytes (Relationship+Size),
    /// PROCESSOR_RELATIONSHIP: Flags@+0, EfficiencyClass@+1 (abs +9),
    /// affinity mask (ULONG64) at abs +32, group number (WORD) at abs +40.
    /// Internal for unit-testing against synthetic buffers.
    internal static byte[]? ParseEfficiency(byte[] raw, out int physicalCores, List<(ulong Mask, byte Eff)>? coreMap = null)
    {
        physicalCores = 0;
        var map = new SortedDictionary<int, byte>();
        int pos = 0;
        while (pos + 48 <= raw.Length)
        {
            int relation = BitConverter.ToInt32(raw, pos);
            uint size = BitConverter.ToUInt32(raw, pos + 4);
            if (size < 32 || pos + (int)size > raw.Length) break;
            if (relation == RelationProcessorCore)
            {
                byte eff = raw[pos + 9];
                ulong mask = BitConverter.ToUInt64(raw, pos + 32);
                ushort group = BitConverter.ToUInt16(raw, pos + 40);
                coreMap?.Add((mask, eff));
                physicalCores++;
                ulong m = mask;
                while (m != 0)
                {
                    int bit = System.Numerics.BitOperations.TrailingZeroCount(m);
                    map[(int)(bit + 64L * group)] = eff;
                    m &= m - 1;
                }
            }
            pos += (int)size;
        }
        if (map.Count == 0) return null;
        var list = new byte[map.Keys.Max() + 1];
        foreach (var kv in map) list[kv.Key] = kv.Value;
        return list;
    }

    private static byte[]? ReadEfficiencyMap(Sample s)
    {
        try
        {
            uint len = 0;
            GetLogicalProcessorInformationEx(RelationProcessorCore, IntPtr.Zero, ref len);
            if (len == 0)
            {
                Services.AppLog.Debug("native eff: GLPIEx returned len=0");
                return null;
            }
            var buf = Marshal.AllocHGlobal((int)len);
            try
            {
                if (!GetLogicalProcessorInformationEx(RelationProcessorCore, buf, ref len))
                {
                    Services.AppLog.Debug("native eff: GLPIEx second call failed");
                    return null;
                }
                var raw = new byte[len];
                Marshal.Copy(buf, raw, 0, (int)len);
                return ParseEfficiency(raw, out s.PhysicalCores, s.CoreMap);
            }
            finally { Marshal.FreeHGlobal(buf); }
        }
        catch (Exception ex) { Services.AppLog.Debug("native eff2: " + ex.Message); return null; }
    }
}
