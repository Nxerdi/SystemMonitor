// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
using System.Diagnostics;
using System.Runtime.Intrinsics.X86;

namespace SystemMonitor.Hardware.Native.Pawn.Amd;

public sealed class AmdZenCpuModule : IPawnSensorModule
{
    private PawnIoModule? _pawn;
    private PawnIoModule? _smu;
    private AmdZenCpuReader? _reader;

    public string Id => "amd-zen-cpu";

    public bool TryOpen()
    {
        var cpu = HostInfo.Cpu;
        if (!cpu.IsAmd || cpu.Family is not (0x17 or 0x19 or 0x1A) || !X86Base.IsSupported)
            return false;
        var topology = AmdTopology.Detect(cpu.LogicalProcessors);
        if (topology.Cores.Count == 0) return false;
        _pawn = PawnIoModule.TryLoad("AMDFamily17");
        if (_pawn is null) return false;
        try
        {
            _smu = PawnIoModule.TryLoad("RyzenSMU");
            var pm = _smu is null ? null : AmdSmuTable.TryCreate(_smu);
            _reader = new AmdZenCpuReader(cpu, topology, new PawnRegisters(_pawn),
                new AmdTiming(), pm);
            return true;
        }
        catch
        {
            Dispose();
            return false;
        }
    }

    public void Update()
    {
        if (_reader is null) return;
        // SMN идёт через PCI-конфигурацию: на время опроса держим общий мьютекс шины; не получили — пропускаем тик
        using var gate = new PciBusMutex(10);
        if (gate.Acquired) _reader.Update();
    }

    public IReadOnlyList<HardwareDto> Snapshot() => _reader is null ? [] : [_reader.Snapshot()];

    public void Dispose()
    {
        _reader = null;
        _smu?.Dispose();
        _smu = null;
        _pawn?.Dispose();
        _pawn = null;
    }

    private sealed class PawnRegisters(PawnIoModule pawn) : IAmdRegisters
    {
        public bool TryReadMsr(uint address, int logicalCpu, out ulong value)
        {
            using (CpuAffinity.Pin(logicalCpu))
            {
                bool ok = pawn.TryRead("ioctl_read_msr", out long raw, address);
                value = unchecked((ulong)raw);
                return ok;
            }
        }

        public bool TryReadSmn(uint address, out uint value)
        {
            bool ok = pawn.TryRead("ioctl_read_smn", out long raw, address);
            value = unchecked((uint)raw);
            return ok;
        }
    }

    private sealed class AmdTiming : IAmdTiming
    {
        public double Seconds => (double)Stopwatch.GetTimestamp() / Stopwatch.Frequency;
        public double TscMHz { get; } = DetectTscMHz();

        private static double DetectTscMHz()
        {
            if (!X86Base.IsSupported) return 0;
            uint maxLeaf = (uint)X86Base.CpuId(0, 0).Eax;
            if (maxLeaf >= 0x15)
            {
                var ratio = X86Base.CpuId(0x15, 0);
                if (ratio.Eax > 0 && ratio.Ebx > 0 && ratio.Ecx > 0)
                    return (double)(uint)ratio.Ecx * (uint)ratio.Ebx / (uint)ratio.Eax / 1_000_000;
            }
            return maxLeaf >= 0x16 ? (uint)X86Base.CpuId(0x16, 0).Eax & 0xFFFF : 0;
        }
    }
}
