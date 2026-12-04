using SystemMonitor.Hardware.Native.Pawn;
using SystemMonitor.Hardware.Native.Pawn.Intel;
using Xunit;

namespace SystemMonitor.Tests;

public class PawnIntelCpuTests
{
    private sealed class FakeMsr : IMsrReader
    {
        private readonly Dictionary<(int, uint), ulong> _registers = [];
        public void Set(uint msr, ulong value, int cpu = 0) => _registers[(cpu, msr)] = value;
        public bool TryRead(uint msr, int logicalCpu, out ulong value) =>
            _registers.TryGetValue((logicalCpu, msr), out value) || _registers.TryGetValue((0, msr), out value);
    }

    private sealed class FakeTiming : IIntelTiming
    {
        public double Seconds { get; set; }
        public double TscMHz { get; set; } = 3200;
    }

    private static readonly CpuIdentity Cpu = new("GenuineIntel", "Intel(R) Core(TM) i9-14900KF CPU @ 3.20GHz", 6, 0xB7, 1, 32);

    private static IntelTopology HybridTopology()
    {
        var cores = new List<IntelCore>();
        for (int i = 0; i < 8; i++) cores.Add(new IntelCore(i * 2, IntelCoreKind.Performance));
        for (int i = 0; i < 16; i++) cores.Add(new IntelCore(16 + i, IntelCoreKind.Efficient));
        return new IntelTopology(cores, true, true, true);
    }

    private static (IntelCpuReader Reader, FakeMsr Msr, FakeTiming Timing) CreateHybrid()
    {
        var msr = new FakeMsr();
        var timing = new FakeTiming();
        msr.Set(IntelCpuReader.TemperatureTarget, 0x805A1400);
        msr.Set(IntelCpuReader.ThermStatus, 0x88220280);
        msr.Set(IntelCpuReader.PackageThermStatus, 0x882A2280);
        msr.Set(IntelCpuReader.RaplPowerUnit, 0x000A0E03);
        msr.Set(IntelCpuReader.PlatformInfo, 0x00080838F1812000);
        msr.Set(IntelCpuReader.PerfStatus, (0x2D91UL << 32) | 0x3200);
        foreach (var register in IntelCpuReader.EnergyRegisters) msr.Set(register, 1000);
        return (new IntelCpuReader(Cpu, HybridTopology(), msr, timing), msr, timing);
    }

    [Fact]
    public void RealThermalRegistersDecodeTjMaxDistanceAndTemperature()
    {
        Assert.True(IntelCpuReader.DecodeTemperature(0x88220280, 90, out var core, out var distance));
        Assert.Equal(34, distance);
        Assert.Equal(56, core);
        Assert.True(IntelCpuReader.DecodeTemperature(0x882A2280, 90, out var package, out _));
        Assert.Equal(48, package);
        Assert.Equal(90UL, (0x805A1400UL >> 16) & 0xFF);
    }

    [Fact]
    public void InvalidThermalReadingClearsTemperatureAndDistance()
    {
        var (reader, msr, _) = CreateHybrid();
        reader.Update();
        msr.Set(IntelCpuReader.ThermStatus, 0x00220280);
        reader.Update();
        var sensors = reader.Snapshot().Sensors;
        Assert.Null(sensors.Single(s => s.Identifier == "/intelcpu/0/temperature/2").Value);
        Assert.Null(sensors.Single(s => s.Identifier == "/intelcpu/0/temperature/27").Value);
        Assert.Null(sensors.Single(s => s.Identifier == "/intelcpu/0/temperature/0").Value);
        Assert.Null(sensors.Single(s => s.Identifier == "/intelcpu/0/temperature/1").Value);
    }

    [Fact]
    public void RaplUnitsAndCounterWrapProduceWatts()
    {
        Assert.Equal(1.0 / 16384, 1.0 / (1 << ((0x000A0E03 >> 8) & 0x1F)));
        Assert.Equal(32.0 / 16384, IntelCpuReader.PowerWatts(0xFFFF_FFF0, 0x10, 1.0 / 16384, 1));
        var (reader, msr, timing) = CreateHybrid();
        msr.Set(0x611, 1032);
        timing.Seconds = 1;
        reader.Update();
        Assert.Equal(32.0 / 16384, reader.Snapshot().Sensors.Single(s => s.Identifier == "/intelcpu/0/power/0").Value);
    }

    [Fact]
    public void PlatformRatioClockAndVidUseRealRegisterLayout()
    {
        Assert.Equal(32UL, (0x00080838F1812000UL >> 8) & 0xFF);
        Assert.Equal(52, IntelCpuReader.ClockRatio(0x3400, IntelArchitecture.RaptorLake));
        Assert.Equal(1.0, IntelCpuReader.DecodeVid(0x200000000000));
        var (reader, _, _) = CreateHybrid();
        reader.Update();
        var sensors = reader.Snapshot().Sensors;
        Assert.Equal(100, sensors.Single(s => s.Identifier == "/intelcpu/0/clock/0").Value);
        Assert.Equal(5000, sensors.Single(s => s.Identifier == "/intelcpu/0/clock/1").Value);
        Assert.Equal(3200, IntelCpuReader.BrandClockMHz(Cpu.Brand));
    }

    [Fact]
    public void CoreTwoUsesSteppingTjMaxAndLegacyClockRatio()
    {
        var cpu = new CpuIdentity("GenuineIntel", "Intel(R) Core(TM)2 Duo CPU @ 2.40GHz", 6, 0x0F, 0x06, 2);
        var topology = new IntelTopology([new IntelCore(0, IntelCoreKind.Unknown), new IntelCore(1, IntelCoreKind.Unknown)], true, false, true);
        var msr = new FakeMsr();
        msr.Set(IntelCpuReader.PerfStatus, 0x0A00UL << 32 | 0x0A00);
        msr.Set(IntelCpuReader.ThermStatus, 0x88220280);
        var reader = new IntelCpuReader(cpu, topology, msr, new FakeTiming { TscMHz = 0 });
        reader.Update();
        var sensors = reader.Snapshot().Sensors;
        Assert.Equal(56, sensors.Single(s => s.Identifier == "/intelcpu/0/temperature/0").Value);
        Assert.Equal(240, sensors.Single(s => s.Identifier == "/intelcpu/0/clock/0").Value);
        Assert.Equal(2400, sensors.Single(s => s.Identifier == "/intelcpu/0/clock/1").Value);
    }

    [Fact]
    public void HybridSensorNamesIdentifiersAndOrderMatchGoldenLayout()
    {
        var (reader, _, timing) = CreateHybrid();
        timing.Seconds = 1;
        reader.Update();
        var node = reader.Snapshot();
        Assert.Equal("/intelcpu/0", node.Identifier);
        Assert.Equal("Intel Core i9-14900KF", node.Name);
        Assert.Equal("cpu", node.Type);

        var cores = Enumerable.Range(1, 8).Select(i => $"P-Core #{i}")
            .Concat(Enumerable.Range(1, 16).Select(i => $"E-Core #{i}")).ToArray();
        var expected = new List<(string Id, string Type, string Name)>();
        void Add(string type, int index, string name) => expected.Add(($"/intelcpu/0/{type.ToLowerInvariant()}/{index}", type, name));
        Add("Temperature", 0, "Core Max");
        Add("Temperature", 1, "Core Average");
        for (int i = 0; i < cores.Length; i++) Add("Temperature", i + 2, cores[i]);
        Add("Temperature", 26, "CPU Package");
        for (int i = 0; i < cores.Length; i++) Add("Temperature", i + 27, cores[i] + " Distance to TjMax");
        for (int i = 0; i < cores.Length; i++) Add("Clock", i + 1, cores[i]);
        Add("Power", 0, "CPU Package");
        Add("Power", 1, "CPU Cores");
        Add("Power", 3, "CPU Memory");
        Add("Power", 4, "CPU Platform");
        Add("Voltage", 0, "CPU Core");
        for (int i = 0; i < cores.Length; i++) Add("Voltage", i + 1, cores[i]);
        Add("Clock", 0, "Bus Speed");

        Assert.Equal(105, node.Sensors.Count);
        Assert.Equal(expected, node.Sensors.Select(s => (s.Identifier, s.Type, s.Name)));
        Assert.DoesNotContain(node.Sensors, s => s.Type == "Load" || s.Name == "CPU Graphics");
    }

    [Theory]
    [InlineData(0x0F, "Core")]
    [InlineData(0x1A, "Nehalem")]
    [InlineData(0x2A, "SandyBridge")]
    [InlineData(0x3A, "IvyBridge")]
    [InlineData(0x3C, "Haswell")]
    [InlineData(0x3D, "Broadwell")]
    [InlineData(0x4E, "Skylake")]
    [InlineData(0x8E, "KabyLake")]
    [InlineData(0x97, "AlderLake")]
    [InlineData(0xB7, "RaptorLake")]
    [InlineData(0xCC, "PantherLake")]
    public void FamilySixModelSelectsMicroarchitecture(int model, string expected) =>
        Assert.Equal(expected, IntelCpuReader.Architecture(model).ToString());
}
