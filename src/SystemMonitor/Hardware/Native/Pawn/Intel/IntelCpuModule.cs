// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
using System.Diagnostics;
using System.Runtime.Intrinsics.X86;

namespace SystemMonitor.Hardware.Native.Pawn.Intel;

public sealed class IntelCpuModule : IPawnSensorModule
{
    private PawnIoModule? _pawn;
    private IntelCpuReader? _reader;

    public string Id => "intel-cpu";

    public bool TryOpen()
    {
        var cpu = HostInfo.Cpu;
        if (!cpu.IsIntel || cpu.Family != 6 || !X86Base.IsSupported) return false;
        var topology = IntelTopology.Detect(cpu.LogicalProcessors);
        if (topology.Cores.Count == 0) return false;
        _pawn = PawnIoModule.TryLoad("IntelMSR");
        if (_pawn is null) return false;
        try
        {
            _reader = new IntelCpuReader(cpu, topology, new PawnMsrReader(_pawn), new IntelTiming());
            return true;
        }
        catch
        {
            _pawn.Dispose();
            _pawn = null;
            return false;
        }
    }

    public void Update() => _reader?.Update();

    public IReadOnlyList<HardwareDto> Snapshot() => _reader is null ? [] : [_reader.Snapshot()];

    public void Dispose()
    {
        _reader = null;
        _pawn?.Dispose();
        _pawn = null;
    }

    private sealed class PawnMsrReader(PawnIoModule pawn) : IMsrReader
    {
        public bool TryRead(uint msr, int logicalCpu, out ulong value)
        {
            using (CpuAffinity.Pin(logicalCpu))
            {
                bool ok = pawn.TryRead("ioctl_read_msr", out long raw, msr);
                value = unchecked((ulong)raw);
                return ok;
            }
        }
    }

    private sealed class IntelTiming : IIntelTiming
    {
        public double Seconds => (double)Stopwatch.GetTimestamp() / Stopwatch.Frequency;
        public double TscMHz { get; } = DetectTscMHz();

        private static double DetectTscMHz()
        {
            // CPUID 0x15: TSC/crystal ratio; 0x16: базовая частота, если частота кварца не указана.
            uint maxLeaf = (uint)X86Base.CpuId(0, 0).Eax;
            if (maxLeaf >= 0x15)
            {
                var ratio = X86Base.CpuId(0x15, 0);
                if (ratio.Eax > 0 && ratio.Ebx > 0 && ratio.Ecx > 0)
                    return (double)(uint)ratio.Ecx * (uint)ratio.Ebx / (uint)ratio.Eax / 1_000_000;
            }
            if (maxLeaf >= 0x16)
                return (uint)X86Base.CpuId(0x16, 0).Eax & 0xFFFF;
            return 0;
        }
    }
}
