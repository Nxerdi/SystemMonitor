using SystemMonitor.Hardware;
using SystemMonitor.Monitoring;
using Xunit;

namespace SystemMonitor.Tests;

public class PawnIntegrationTests
{
    private static HardwareDto MemoryNode(string name, double used, double available, double load)
    {
        var id = "/ram/" + name;
        var hw = new HardwareDto { Identifier = id, Name = name, Type = "memory" };
        hw.Sensors.Add(new SensorDto { Identifier = id + "/load/0", Parent = id, Name = "Memory", Type = "Load", Value = load });
        hw.Sensors.Add(new SensorDto { Identifier = id + "/data/0", Parent = id, Name = "Memory Used", Type = "Data", Value = used });
        hw.Sensors.Add(new SensorDto { Identifier = id + "/data/1", Parent = id, Name = "Memory Available", Type = "Data", Value = available });
        return hw;
    }

    [Fact]
    public void PhysicalMemoryIsUsedEvenWhenVirtualMemoryComesFirstInTheTree()
    {
        // порядок как у LHM на реальной машине: Virtual Memory, затем Total Memory
        var snap = new SnapshotBuilder().Build(new[]
        {
            MemoryNode("Virtual Memory", 24.92, 22.91, 52.1),
            MemoryNode("Total Memory", 19.49, 12.34, 61.2),
        }, "test", false, 1000);

        Assert.Equal(19.49, snap.Memory!.UsedGb);
        Assert.Equal(31.83, snap.Memory.TotalGb);
        Assert.Equal(61.2, snap.Memory.Load!.Value, 1);
    }

    [Fact]
    public void HybridCpuLoadIsFoldedIntoPhysicalCoresWithPerTypeNumbering()
    {
        // 2 P-ядра с SMT (потоки 0-1, 2-3) и 2 E-ядра (потоки 4, 5)
        var map = new List<(ulong Mask, byte Eff)> { (0b000011, 1), (0b001100, 1), (0b010000, 0), (0b100000, 0) };
        var load = new[] { 10d, 30, 5, 0, 7, 2 };

        var cores = CpuLoadSynthesis.PerCore(map, load);

        // по датчику на поток: у P-ядер с SMT два с общим именем, у E-ядер один
        Assert.Equal(new[] { "P-Core #1", "P-Core #1", "P-Core #2", "P-Core #2", "E-Core #1", "E-Core #2" }, cores.Select(c => c.Name));
        Assert.Equal(new[] { 10d, 30, 5, 0, 7, 2 }, cores.Select(c => c.Value));
    }

    [Fact]
    public void SynthesizedLoadsGiveTheDashboardRightCoreAndThreadCounts()
    {
        // 2 P-ядра с SMT + 2 E-ядра -> 2 P, 2 E, 6 потоков (как у LHM на гибридных CPU)
        var map = new List<(ulong Mask, byte Eff)> { (0b000011, 1), (0b001100, 1), (0b010000, 0), (0b100000, 0) };
        var cpu = new HardwareDto { Identifier = "/intelcpu/0", Name = "Intel Test", Type = "cpu" };
        int i = 0;
        foreach (var (name, value) in CpuLoadSynthesis.PerCore(map, new[] { 10d, 30, 5, 0, 7, 2 }))
            cpu.Sensors.Add(new SensorDto { Identifier = $"/x/load/{i++}", Parent = cpu.Identifier, Name = name, Type = "Load", Value = value });

        var snap = new SnapshotBuilder().Build(new[] { cpu }, "test", false, 1000).Cpu!;

        Assert.Equal(2, snap.PCount);
        Assert.Equal(2, snap.ECount);
        Assert.Equal(6, snap.Threads);
        Assert.Equal(new[] { "P-Core #1", "P-Core #2", "E-Core #1", "E-Core #2" }, snap.PerCore.Select(c => c.Name));
        Assert.Equal(new[] { 30d, 5, 7, 2 }, snap.PerCore.Select(c => c.Load!.Value)); // поток ядра с наибольшей нагрузкой
    }

    [Fact]
    public void NonHybridCpuGetsPlainCoreNames()
    {
        var map = new List<(ulong Mask, byte Eff)> { (0b0011, 0), (0b1100, 0) };
        var cores = CpuLoadSynthesis.PerCore(map, new[] { 1d, 4, 2, 3 });
        Assert.Equal(new[] { "CPU Core #1", "CPU Core #1", "CPU Core #2", "CPU Core #2" }, cores.Select(c => c.Name));
        Assert.Equal(new[] { 1d, 4, 2, 3 }, cores.Select(c => c.Value));
    }

    [Fact]
    public void CoresWithoutKnownThreadsAreSkippedAndEmptyInputGivesNothing()
    {
        Assert.Empty(CpuLoadSynthesis.PerCore(new List<(ulong, byte)>(), new[] { 1d }));
        Assert.Empty(CpuLoadSynthesis.PerCore(new List<(ulong, byte)> { (0b1, 0) }, Array.Empty<double>()));
        // маска ссылается на поток за пределами массива нагрузок
        Assert.Empty(CpuLoadSynthesis.PerCore(new List<(ulong, byte)> { (0b100, 0) }, new[] { 1d, 2 }));
    }
}
