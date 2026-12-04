using SystemMonitor.Hardware;
using SystemMonitor.Monitoring;
using SystemMonitor.Tests.Fixtures;
using Xunit;

namespace SystemMonitor.Tests;

public class HybridCpuTests
{
    private static (SystemMonitor.Models.CpuSnapshot cpu, List<SystemMonitor.Models.PerCoreInfo> perCore) Build(
        (string name, double? value)[] loads,
        (string name, double? value)[]? clocks = null)
    {
        var cpu = TreeFactory.Cpu(loads: loads, clocks: clocks);
        var snap = new SnapshotBuilder().Build(new[] { cpu }, "test", false, 1000);
        return (snap.Cpu!, snap.Cpu!.PerCore);
    }

    [Fact]
    public void HybridCpu_PAndECores_DetectedAndAveraged()
    {
        var p = Enumerable.Range(1, 8).Select(i => ($"P-Core #{i}", (double?)i * 10)).ToArray();
        var e = Enumerable.Range(1, 16).Select(i => ($"E-Core #{i}", (double?)i)).ToArray();
        var (cpu, _) = Build(p.Concat(e).Append(("CPU Total", (double?)55.0)).ToArray());

        Assert.Equal(8, cpu.PCount);
        Assert.Equal(16, cpu.ECount);
        Assert.Equal(24, cpu.Threads);
        Assert.NotNull(cpu.PCoreLoad);
        Assert.Equal(45, cpu.PCoreLoad!.Value, 1);      // avg of 10..80
        Assert.NotNull(cpu.ECoreLoad);
        Assert.Equal(8.5, cpu.ECoreLoad!.Value, 1);     // avg of 1..16
        Assert.NotNull(cpu.Load);
        Assert.Equal(55, cpu.Load!.Value, 1);           // total preferred over avg
    }

    [Fact]
    public void LegacyCpu_GenericCores_WithoutPE()
    {
        var loads = Enumerable.Range(1, 12).Select(i => ($"CPU Core #{i}", (double?)(double)i)).ToArray();
        var (cpu, perCore) = Build(loads);

        Assert.Null(cpu.PCount);
        Assert.Null(cpu.ECount);
        Assert.Null(cpu.PCoreLoad);
        Assert.Null(cpu.ECoreLoad);
        Assert.Equal(12, cpu.Threads);
        Assert.NotNull(cpu.Load);
        Assert.Equal(6.5, cpu.Load!.Value, 1);
        Assert.All(perCore, c => Assert.Equal("generic", c.CoreType));
    }

    [Fact]
    public void AggregateSensors_AreNotCountedAsCores()
    {
        var p = new[] { ("P-Core #1", 30.0), ("P-Cores Average", 33.3) }
            .Select(t => (t.Item1, (double?)t.Item2)).ToArray();
        var (cpu, perCore) = Build(p);

        Assert.Equal(1, cpu.PCount);
        Assert.Single(perCore, c => c.CoreType == "p");
    }

    [Fact]
    public void PerCore_PairsWithClocks_AndSortedPFirst()
    {
        var loads = new[] { ("P-Core #1", 20.0), ("P-Core #2", 40.0), ("E-Core #1", 5.0), ("E-Core #2", 15.0) }
            .Select(t => (t.Item1, (double?)t.Item2)).ToArray();
        var clocks = new[]
        {
            ("P-Core #1", 5000.0), ("P-Core #2", 4800.0),
            ("E-Core #1", 3800.0), ("E-Core #2", 3700.0)
        }.Select(t => (t.Item1, (double?)t.Item2)).ToArray();

        var (_, perCore) = Build(loads, clocks);

        Assert.Equal(4, perCore.Count);
        Assert.Equal("p", perCore[0].CoreType);
        Assert.Equal("p", perCore[1].CoreType);
        Assert.Equal("e", perCore[2].CoreType);
        Assert.Equal("e", perCore[3].CoreType);
        Assert.Equal(5000, perCore[0].Clock);
        Assert.Equal(3800, perCore[2].Clock);
    }
}

public class CpuDetectionTests
{
    private static SystemMonitor.Models.CpuSnapshot Build(
        (string name, double? value)[]? loads = null,
        (string name, double? value)[]? temps = null,
        (string name, double? value)[]? clocks = null,
        (string name, double? value)[]? voltages = null,
        (string name, double? value)[]? powers = null,
        HardwareDto? motherboard = null)
    {
        var list = new List<HardwareDto> { TreeFactory.Cpu(loads: loads, temps: temps, clocks: clocks, voltages: voltages, powers: powers) };
        if (motherboard != null) list.Add(motherboard);
        return new SnapshotBuilder().Build(list, "test", false, 1000).Cpu!;
    }

    [Fact]
    public void TotalLoad_VariantsRecognized()
    {
        Assert.Equal(42, Build(loads: new (string name, double? value)[] { ("CPU Total", 42.0) }).Load);
        Assert.Equal(43, Build(loads: new (string name, double? value)[] { ("Total", 43.0) }).Load);
    }

    [Fact]
    public void PackageTemperature_PreferredOverSuperIo()
    {
        var mb = TreeFactory.MotherboardWithSuperIo(temps: new (string name, double? value)[] { ("CPU", 71.0) }, fans: Array.Empty<(string, double?)>());
        var cpu = Build(temps: new (string name, double? value)[] { ("CPU Package", 75.0), ("Core Max", 79.0) }, motherboard: mb);
        Assert.Equal(75, cpu.Temperature);
    }

    [Fact]
    public void Temperature_FallsBackToSuperIoCpuSensor()
    {
        var mb = TreeFactory.MotherboardWithSuperIo(
            temps: new (string name, double? value)[] { ("CPU", 68.0), ("System", 35.0) },
            fans: Array.Empty<(string, double?)>());
        var cpu = Build(motherboard: mb);
        Assert.Equal(68, cpu.Temperature);
    }

    [Fact]
    public void Voltage_Power_Clock_Detected()
    {
        var cpu = Build(
            clocks: new (string name, double? value)[] { ("Bus Speed", 99.0), ("Core #1", 4600.0), ("Core #2", 4400.0) },
            voltages: new (string name, double? value)[] { ("CPU VCore", 1.245) },
            powers: new (string name, double? value)[] { ("CPU Package", 88.5) });

        Assert.NotNull(cpu.Clock);
        Assert.Equal(4500, cpu.Clock!.Value, 0);
        Assert.NotNull(cpu.ClockMax);
        Assert.Equal(4600, cpu.ClockMax!.Value, 0);
        Assert.NotNull(cpu.Voltage);
        Assert.Equal(1.245, cpu.Voltage!.Value, 3);
        Assert.NotNull(cpu.Power);
        Assert.Equal(88.5, cpu.Power!.Value, 1);
    }

    [Fact]
    public void MissingSensors_DoNotBreak_Build()
    {
        var emptyCpu = TreeFactory.Cpu(name: "Bare CPU");
        var snap = new SnapshotBuilder().Build(new[] { emptyCpu }, "test", false, 12345);

        Assert.NotNull(snap);
        Assert.NotNull(snap.Cpu);
        Assert.Null(snap.Cpu!.Temperature);
        Assert.Null(snap.Cpu.Load);
        Assert.Null(snap.Cpu.Power);
        Assert.Null(snap.Cpu.Voltage);
        Assert.Null(snap.Cpu.Clock);
        Assert.Equal(0, snap.Cpu.Threads);
        Assert.Empty(snap.Gpus);
        Assert.NotNull(snap.Memory);
        // RAM may be filled by the Win32 fallback even with no LHM memory hardware
        Assert.True(snap.Timestamp == 12345);
    }

    [Fact]
    public void CompletelyEmptyTree_ProducesSkeletonSnapshot()
    {
        var snap = new SnapshotBuilder().Build(Array.Empty<HardwareDto>(), "test", true, 999);
        Assert.NotNull(snap);
        Assert.Null(snap.Cpu?.Load);
        Assert.Empty(snap.Storage);
        Assert.Empty(snap.Fans);
        Assert.True(snap.Elevated);
    }
}


