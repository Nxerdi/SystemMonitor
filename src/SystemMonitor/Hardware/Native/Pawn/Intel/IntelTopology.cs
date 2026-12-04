// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
using System.Runtime.Intrinsics.X86;

namespace SystemMonitor.Hardware.Native.Pawn.Intel;

internal enum IntelCoreKind { Unknown, Performance, Efficient }

internal sealed record IntelCore(int LogicalCpu, IntelCoreKind Kind);

internal sealed record IntelTopology(IReadOnlyList<IntelCore> Cores, bool CoreThermal, bool PackageThermal, bool HasTsc)
{
    public static IntelTopology Detect(int logicalCount)
    {
        var cores = new SortedDictionary<uint, IntelCore>();
        bool coreThermal = false, packageThermal = false, hasTsc = false;
        if (!X86Base.IsSupported) return new IntelTopology([], false, false, false);

        uint firstPackage = uint.MaxValue;
        for (int cpu = 0; cpu < logicalCount; cpu++)
        {
            using (CpuAffinity.Pin(cpu))
            {
                var maxLeaf = (uint)X86Base.CpuId(0, 0).Eax;
                var leaf1 = X86Base.CpuId(1, 0);
                if (cpu == 0)
                {
                    hasTsc = (leaf1.Edx & (1 << 4)) != 0;
                    if (maxLeaf >= 6)
                    {
                        var flags = X86Base.CpuId(6, 0).Eax;
                        coreThermal = (flags & 1) != 0;
                        packageThermal = (flags & 0x40) != 0;
                    }
                }

                int apic = (int)((uint)leaf1.Ebx >> 24);
                int smtShift = 0, packageShift = 0;
                int topologyLeaf = 0;
                if (maxLeaf >= 0x1F && ((X86Base.CpuId(0x1F, 0).Ecx >> 8) & 0xFF) != 0)
                    topologyLeaf = 0x1F;
                else if (maxLeaf >= 0xB && ((X86Base.CpuId(0xB, 0).Ecx >> 8) & 0xFF) != 0)
                    topologyLeaf = 0xB;
                if (topologyLeaf != 0)
                {
                    for (int level = 0; level < 8; level++)
                    {
                        var part = X86Base.CpuId(topologyLeaf, level);
                        int levelType = (part.Ecx >> 8) & 0xFF;
                        if (levelType == 0 || (part.Ebx & 0xFFFF) == 0) break;
                        apic = part.Edx;
                        if (levelType == 1) smtShift = part.Eax & 0x1F;
                        packageShift = part.Eax & 0x1F;
                    }
                }
                else
                {
                    // До CPUID 0xB ширина SMT следует из числа потоков и ядер в CPUID 1/4.
                    int threads = ((int)((uint)leaf1.Ebx >> 16) & 0xFF);
                    int coreSlots = maxLeaf >= 4 ? ((X86Base.CpuId(4, 0).Eax >> 26) & 0x3F) + 1 : 1;
                    smtShift = Log2Ceiling(Math.Max(1, threads / coreSlots));
                    packageShift = smtShift + Log2Ceiling(coreSlots);
                }

                uint package = (uint)apic >> packageShift;
                if (firstPackage == uint.MaxValue) firstPackage = package;
                if (package != firstPackage) continue;

                uint coreId = (uint)apic >> smtShift;
                if (cores.ContainsKey(coreId)) continue;
                var kind = IntelCoreKind.Unknown;
                if (maxLeaf >= 0x1A)
                    kind = ((uint)X86Base.CpuId(0x1A, 0).Eax >> 24) switch
                    {
                        0x40 => IntelCoreKind.Performance,
                        0x20 => IntelCoreKind.Efficient,
                        _ => IntelCoreKind.Unknown
                    };
                cores.Add(coreId, new IntelCore(cpu, kind));
            }
        }
        return new IntelTopology(cores.Values.ToArray(), coreThermal, packageThermal, hasTsc);
    }

    private static int Log2Ceiling(int value)
    {
        int bits = 0;
        for (int n = value - 1; n > 0; n >>= 1) bits++;
        return bits;
    }
}
