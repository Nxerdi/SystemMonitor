using SystemMonitor.Hardware.Native.Pawn;
using SystemMonitor.Hardware.Native.Pawn.Amd;
using Xunit;

namespace SystemMonitor.Tests;

public class PawnAmdZenTests
{
    private sealed class FakeRegisters : IAmdRegisters
    {
        private readonly Dictionary<(int, uint), ulong> _msr = [];
        private readonly Dictionary<uint, uint> _smn = [];
        public void Msr(uint address, ulong value, int cpu = 0) => _msr[(cpu, address)] = value;
        public void Smn(uint address, uint value) => _smn[address] = value;
        public void RemoveSmn(uint address) => _smn.Remove(address);
        public void RemoveMsr(uint address, int cpu = 0) => _msr.Remove((cpu, address));
        public bool TryReadMsr(uint address, int logicalCpu, out ulong value) =>
            _msr.TryGetValue((logicalCpu, address), out value) || _msr.TryGetValue((0, address), out value);
        public bool TryReadSmn(uint address, out uint value) => _smn.TryGetValue(address, out value);
    }

    private sealed class FakeTiming : IAmdTiming
    {
        public double Seconds { get; set; }
        public double TscMHz { get; set; } = 4000;
    }

    private sealed class FakePm : IAmdPmTable
    {
        public uint Version { get; init; } = 0x00621202;
        public IReadOnlyList<AmdPmSensor> Sensors { get; init; } = [];
        public float[] Values { get; set; } = [];
        public float[] Read() => Values;
    }

    private static readonly CpuIdentity Cpu = new("AuthenticAMD", "AMD Ryzen 9 5900X 12-Core Processor", 0x19, 0x21, 0, 4);

    private static (AmdZenCpuReader Reader, FakeRegisters Registers, FakeTiming Timing) Create(bool twoCcd = false, IAmdPmTable? pm = null)
    {
        var registers = new FakeRegisters();
        var timing = new FakeTiming();
        registers.Msr(AmdZenCpuReader.PowerUnit, 16UL << 8);
        registers.Msr(AmdZenCpuReader.PackageEnergy, 1000);
        registers.Msr(AmdZenCpuReader.CoreEnergy, 2000);
        registers.Msr(AmdZenCpuReader.Pstate0, 0x08A0);
        registers.Msr(AmdZenCpuReader.HardwarePstate, (0x40UL << 14) | 0x08A0);
        registers.Msr(AmdZenCpuReader.Mperf, 100_000);
        registers.Msr(AmdZenCpuReader.Aperf, 100_000);
        registers.Smn(AmdZenCpuReader.Tctl, 600u << 21);
        registers.Smn(AmdZenCpuReader.Svi + 8, 0);
        registers.Smn(AmdZenCpuReader.Svi + 0x10, 0x50u << 16);
        registers.Smn(AmdZenCpuReader.Svi + 0xC, 0x60u << 16);
        registers.Smn(AmdZenCpuReader.CcdZen2, 3000);
        if (twoCcd) registers.Smn(AmdZenCpuReader.CcdZen2 + 4, 3200);
        var topology = new AmdTopology([new AmdCore(1, 0, [0, 1]), new AmdCore(2, 0, [2, 3])]);
        return (new AmdZenCpuReader(Cpu, topology, registers, timing, pm), registers, timing);
    }

    [Fact]
    public void PprThermalLayoutAndModelOffsets()
    {
        Assert.Equal(75, AmdZenCpuReader.DecodeTctl(600u << 21));
        Assert.Equal(26, AmdZenCpuReader.DecodeTctl((600u << 21) | 0x80000));
        Assert.Equal(26, AmdZenCpuReader.DecodeTctl((600u << 21) | 0x30000));
        Assert.Equal(-20, AmdZenCpuReader.TemperatureOffset("AMD Ryzen 7 1800X"));
        Assert.Equal(-27, AmdZenCpuReader.TemperatureOffset("AMD Ryzen Threadripper 2950X"));
        Assert.Equal(-10, AmdZenCpuReader.TemperatureOffset("AMD Ryzen 7 2700X"));
        Assert.Equal(0, AmdZenCpuReader.TemperatureOffset(Cpu.Brand));
    }

    [Fact]
    public void CcdDecodeAndDynamicIndicesMatchLhm()
    {
        Assert.True(AmdZenCpuReader.TryDecodeCcd(3000, out var first));
        Assert.Equal(70, first);
        Assert.True(AmdZenCpuReader.TryDecodeCcd(3200, out var second));
        Assert.Equal(95, second);
        Assert.False(AmdZenCpuReader.TryDecodeCcd(0, out _));
        var (reader, _, _) = Create(true);
        reader.Update();
        var sensors = reader.Snapshot().Sensors;
        Assert.Equal("Core (Tctl/Tdie)", sensors.Single(x => x.Identifier == "/amdcpu/0/temperature/2").Name);
        Assert.Equal(new[] { "CCD1 (Tdie)", "CCD2 (Tdie)", "CCDs Max (Tdie)", "CCDs Average (Tdie)" },
            sensors.Where(x => x.Type == "Temperature" && x.Name.StartsWith("CCD"))
                .OrderBy(x => x.Identifier).Select(x => x.Name));
        Assert.Equal(95, sensors.Single(x => x.Identifier == "/amdcpu/0/temperature/7").Value);
        Assert.Equal(82.5, sensors.Single(x => x.Identifier == "/amdcpu/0/temperature/8").Value);
    }

    [Fact]
    public void SingleCcdDoesNotCreateMaxOrAverage()
    {
        var (reader, _, _) = Create();
        reader.Update();
        Assert.Equal("CCD1 (Tdie)", reader.Snapshot().Sensors.Single(x => x.Identifier == "/amdcpu/0/temperature/5").Name);
        Assert.DoesNotContain(reader.Snapshot().Sensors, x => x.Name == "CCDs Max (Tdie)");
    }

    [Fact]
    public void PackageAndCoreEnergyKeepLhmWrapRule()
    {
        Assert.Equal(31.0 / 65536, AmdZenCpuReader.EnergyWatts(0xFFFF_FFF0, 0x10, 1.0 / 65536, 1));
        var (reader, registers, timing) = Create();
        reader.Update();
        timing.Seconds = 1;
        registers.Msr(AmdZenCpuReader.PackageEnergy, 1032);
        registers.Msr(AmdZenCpuReader.CoreEnergy, 2064);
        reader.Update();
        var sensors = reader.Snapshot().Sensors;
        Assert.Equal(32.0 / 65536, sensors.Single(x => x.Identifier == "/amdcpu/0/power/0").Value);
        Assert.Equal(64.0 / 65536, sensors.Single(x => x.Identifier == "/amdcpu/0/power/1").Value);
    }

    [Fact]
    public void PstateVidClocksAndBrandName()
    {
        Assert.Equal(1.15, AmdZenCpuReader.DecodeVid(0x40), 8);
        Assert.Equal(40, AmdZenCpuReader.PstateMultiplier(0x08A0, 0x19));
        Assert.Equal(4000, AmdZenCpuReader.CoreClockMHz(0x08A0, 0x19, 100));
        Assert.Equal(40, AmdZenCpuReader.PstateMultiplier(0x320, 0x1A));
        Assert.Equal(4000, AmdZenCpuReader.CoreClockMHz(0x320, 0x1A, 100));
        Assert.Equal("AMD Ryzen 9 5900X", AmdZenCpuReader.NormalizeName(Cpu.Brand));
        var (reader, registers, timing) = Create();
        reader.Update();
        timing.Seconds = 1;
        registers.Msr(AmdZenCpuReader.Mperf, 5_000_100_000);
        registers.Msr(AmdZenCpuReader.Aperf, 4_000_100_000);
        reader.Update();
        var sensors = reader.Snapshot().Sensors;
        Assert.Equal(100, sensors.Single(x => x.Identifier == "/amdcpu/0/clock/0").Value);
        Assert.Equal(3200, sensors.Single(x => x.Identifier == "/amdcpu/0/clock/3").Value);
        Assert.Equal(4000, sensors.Single(x => x.Identifier == "/amdcpu/0/clock/4").Value);
        Assert.Equal(1.15, sensors.Single(x => x.Identifier == "/amdcpu/0/voltage/3").Value!.Value, 8);
    }

    [Fact]
    public void SmuSlotsPrecedePerCoreIdsAndOverrideVid()
    {
        var pm = new FakePm
        {
            Sensors = [new(21, "SoC Power", "Power"), new(54, "SoC Voltage", "Voltage")],
            Values = new float[600]
        };
        pm.Values[21] = 12;
        pm.Values[54] = 1.1f;
        pm.Values[317] = 1.2f;
        pm.Values[333] = 55;
        var (reader, _, _) = Create(pm: pm);
        reader.Update();
        var sensors = reader.Snapshot().Sensors;
        Assert.Equal("SoC Power", sensors.Single(x => x.Identifier == "/amdcpu/0/power/1").Name);
        Assert.Equal("Core #1 (SMU)", sensors.Single(x => x.Identifier == "/amdcpu/0/power/2").Name);
        Assert.Equal("Core #1", sensors.Single(x => x.Identifier == "/amdcpu/0/temperature/3").Name);
        Assert.Equal(55, sensors.Single(x => x.Identifier == "/amdcpu/0/temperature/3").Value);
        Assert.Equal(1.2, sensors.Single(x => x.Identifier == "/amdcpu/0/voltage/4").Value!.Value, 5);
        // «Core VIDs» у LHM — среднее по ВСЕМ ядрам, включая нули у ядер без значения (здесь 2 ядра, VID только у первого)
        Assert.Equal(0.6, sensors.Single(x => x.Identifier == "/amdcpu/0/voltage/2").Value!.Value, 5);
    }

    [Fact]
    public void FailedReadsDoNotProduceZeroTemperaturesOrVoltages()
    {
        var (reader, registers, _) = Create();
        reader.Update();
        registers.RemoveSmn(AmdZenCpuReader.Tctl);
        registers.RemoveSmn(AmdZenCpuReader.Svi + 8);
        registers.RemoveSmn(AmdZenCpuReader.CcdZen2);
        registers.RemoveMsr(AmdZenCpuReader.HardwarePstate);
        reader.Update();
        var sensors = reader.Snapshot().Sensors;
        Assert.Null(sensors.Single(x => x.Identifier == "/amdcpu/0/temperature/2").Value);
        Assert.Null(sensors.Single(x => x.Identifier == "/amdcpu/0/temperature/5").Value);
        Assert.Null(sensors.Single(x => x.Identifier == "/amdcpu/0/voltage/0").Value);
        Assert.Null(sensors.Single(x => x.Identifier == "/amdcpu/0/voltage/3").Value);
    }

    [Fact]
    public void OneOrTwoCcdLayoutsKeepCoreSlotsAndNeverExposeLoad()
    {
        var (reader, _, _) = Create(true);
        reader.Update();
        var node = reader.Snapshot();
        Assert.Equal("/amdcpu/0", node.Identifier);
        Assert.Equal("AMD Ryzen 9 5900X", node.Name);
        Assert.Equal("cpu", node.Type);
        Assert.Equal("Core #1", node.Sensors.Single(x => x.Identifier == "/amdcpu/0/clock/3").Name);
        Assert.Equal("Core #2 (Effective)", node.Sensors.Single(x => x.Identifier == "/amdcpu/0/clock/6").Name);
        Assert.Equal("Core #2 VID", node.Sensors.Single(x => x.Identifier == "/amdcpu/0/voltage/4").Name);
        Assert.DoesNotContain(node.Sensors, x => x.Type == "Load");
    }
}
