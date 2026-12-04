// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
using System.Runtime.Intrinsics.X86;

namespace SystemMonitor.Hardware.Native.Pawn.Amd;

internal sealed record AmdCore(int Number, int Node, IReadOnlyList<int> Threads);

internal sealed record AmdTopology(IReadOnlyList<AmdCore> Cores)
{
    internal static AmdTopology Detect(int logicalCount)
    {
        if (!X86Base.IsSupported) return new AmdTopology([]);
        var groups = new Dictionary<(int Node, int Core), List<int>>();
        for (int cpu = 0; cpu < logicalCount; cpu++)
        {
            using (CpuAffinity.Pin(cpu))
            {
                if ((uint)X86Base.CpuId(unchecked((int)0x80000000), 0).Eax < 0x8000001E)
                    continue;
                var leaf = X86Base.CpuId(unchecked((int)0x8000001E), 0);
                int core = leaf.Ebx & 0xFF;
                int node = leaf.Ecx & 0xFF;
                if (!groups.TryGetValue((node, core), out var threads))
                    groups[(node, core)] = threads = [];
                threads.Add(cpu);
            }
        }

        // LHM сортирует группы по CPUID CoreId и нумерует ядра подряд, включая пропуски аппаратных ID.
        var result = groups.OrderBy(x => x.Key.Core).ThenBy(x => x.Key.Node)
            .Select((x, i) => new AmdCore(i + 1, x.Key.Node, (IReadOnlyList<int>)x.Value))
            .ToArray();
        return new AmdTopology(result);
    }
}
