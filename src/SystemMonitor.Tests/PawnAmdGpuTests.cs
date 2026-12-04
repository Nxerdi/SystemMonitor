using SystemMonitor.Hardware.Native.Pawn.Amd;
using Xunit;

namespace SystemMonitor.Tests;

public sealed class PawnAmdGpuTests
{
    [Fact]
    public void Rx6600MatchesGoldenWithoutD3dAndConvertsUnits()
    {
        using var module = new AmdGpuModule(new FakeApi());
        Assert.True(module.TryOpen());
        module.Update();
        var node = Assert.Single(module.Snapshot());
        Assert.Equal("gpu-amd", module.Id);
        Assert.Equal("gpu-amd", node.Type);
        Assert.Equal("/gpu-amd/0", node.Identifier);
        Assert.Equal("AMD Radeon RX 6600", node.Name);
        string path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Fixtures", "golden-gpu-amd.tsv"));
        var expected = File.ReadAllLines(path).Select(line => line.Split('\t'))
            .Where(row => row.Length >= 3 && !row[2].StartsWith("D3D ", StringComparison.Ordinal))
            .Select(row => (Id: row[0], Type: row[1], Name: row[2]))
            .OrderBy(row => row.Id).ToArray();
        var actual = node.Sensors.Select(s => (Id: s.Identifier, s.Type, s.Name)).OrderBy(s => s.Id).ToArray();
        Assert.Equal(expected, actual);
        Assert.All(node.Sensors, sensor => Assert.Equal(node.Identifier, sensor.Parent));
        var sensors = node.Sensors.ToDictionary(s => s.Identifier, s => s.Value);
        Assert.Equal(0, sensors["/gpu-amd/0/voltage/0"]);
        Assert.Equal(15, sensors["/gpu-amd/0/power/3"]);
        Assert.Equal(1740, sensors["/gpu-amd/0/clock/2"]);
        Assert.Equal(49, sensors["/gpu-amd/0/temperature/7"]);
        Assert.Equal(437, sensors["/gpu-amd/0/smalldata/0"]);
        Assert.Equal(7739, sensors["/gpu-amd/0/smalldata/1"]);
        Assert.Equal(8176, sensors["/gpu-amd/0/smalldata/2"]);
    }

    [Fact]
    public void MissingReadingsOnlyRemoveTheirSensors()
    {
        var api = new FakeApi();
        api.Values.Remove((AmdGpuReading.PmLog, 27));
        api.Values.Remove((AmdGpuReading.PmLog, 14));
        api.Values.Remove((AmdGpuReading.MemoryUsedMegabytes, 0));
        using var module = new AmdGpuModule(api);
        Assert.True(module.TryOpen());
        module.Update();
        var sensors = Assert.Single(module.Snapshot()).Sensors;
        Assert.DoesNotContain(sensors, x => x.Name == "GPU Hot Spot");
        Assert.DoesNotContain(sensors, x => x.Type == "Fan");
        Assert.DoesNotContain(sensors, x => x.Name == "GPU Memory Used");
        Assert.DoesNotContain(sensors, x => x.Name == "GPU Memory Free");
        Assert.Contains(sensors, x => x.Identifier == "/gpu-amd/0/smalldata/2");
        Assert.Contains(sensors, x => x.Name == "GPU Package");
    }

    [Fact]
    public void LegacyOverdriveUsesLhmUnitsAndIndices()
    {
        var api = new FakeApi { Card = new AmdGpuCard(2, "Radeon R9", 1, 0, 130, 7, true) };
        api.Values.Clear();
        api.Values[(AmdGpuReading.Od5TemperatureMilliC, 0)] = 47_000;
        api.Values[(AmdGpuReading.Od5CoreClock10KHz, 0)] = 110_000;
        api.Values[(AmdGpuReading.Od5MemoryClock10KHz, 0)] = 150_000;
        api.Values[(AmdGpuReading.Od5CoreMillivolts, 0)] = 950;
        api.Values[(AmdGpuReading.Od5CoreLoad, 0)] = 110;
        api.Values[(AmdGpuReading.Od5FanRpm, 0)] = 1200;
        api.Values[(AmdGpuReading.Od5FanPercent, 0)] = 40;
        api.Values[(AmdGpuReading.Od6Power256Watts, 0)] = 31 * 256 + 255;
        api.Values[(AmdGpuReading.OdnTemperature, 7)] = 63;
        api.Values[(AmdGpuReading.OdnTemperature, 1)] = 48_000;
        using var module = new AmdGpuModule(api);
        Assert.True(module.TryOpen());
        module.Update();
        var sensors = Assert.Single(module.Snapshot()).Sensors.ToDictionary(s => s.Identifier);
        Assert.Equal(48, sensors["/gpu-amd/2/temperature/0"].Value);
        Assert.Equal(63, sensors["/gpu-amd/2/temperature/7"].Value);
        Assert.Equal(1100, sensors["/gpu-amd/2/clock/0"].Value);
        Assert.Equal(1500, sensors["/gpu-amd/2/clock/2"].Value);
        Assert.Equal(0.95, sensors["/gpu-amd/2/voltage/0"].Value);
        Assert.Equal(100, sensors["/gpu-amd/2/load/0"].Value);
        Assert.Equal(31, sensors["/gpu-amd/2/power/3"].Value);
    }

    [Fact]
    public void IntegratedGpuCanUsePmLogWithoutOverdrive()
    {
        var api = new FakeApi { Card = new AmdGpuCard(1, "AMD Radeon Graphics", 0, 0, 148, -1, false) };
        api.Values.Clear();
        api.Values[(AmdGpuReading.PmLog, 28)] = 55;
        api.Values[(AmdGpuReading.PmLog, 73)] = 18;
        api.Values[(AmdGpuReading.PmLog, 19)] = 34;
        using var module = new AmdGpuModule(api);
        Assert.True(module.TryOpen());
        module.Update();
        var sensors = Assert.Single(module.Snapshot()).Sensors.ToDictionary(s => s.Identifier);
        Assert.Equal(55, sensors["/gpu-amd/1/temperature/0"].Value);
        Assert.Equal(18, sensors["/gpu-amd/1/power/3"].Value);
        Assert.Equal(34, sensors["/gpu-amd/1/load/0"].Value);
    }

    [Fact]
    public void NoLibraryOrNoCardsMeansNoModule()
    {
        using var noLibrary = new AmdGpuModule(new FakeApi { Available = false });
        Assert.False(noLibrary.TryOpen());
        Assert.Empty(noLibrary.Snapshot());
        using var noCards = new AmdGpuModule(new FakeApi { HasCards = false });
        Assert.False(noCards.TryOpen());
    }

    private sealed class FakeApi : IAmdGpuApi
    {
        public bool Available = true;
        public bool HasCards = true;
        public AmdGpuCard Card = new(0, "AMD Radeon RX 6600", 1, 0, 143, 8, true);
        public readonly Dictionary<(AmdGpuReading, int), double> Values = new()
        {
            [(AmdGpuReading.PmLog, 1)] = 0,
            [(AmdGpuReading.PmLog, 2)] = 1740,
            [(AmdGpuReading.PmLog, 8)] = 49,
            [(AmdGpuReading.PmLog, 27)] = 49,
            [(AmdGpuReading.PmLog, 19)] = 0,
            [(AmdGpuReading.PmLog, 20)] = 0,
            [(AmdGpuReading.PmLog, 14)] = 0,
            [(AmdGpuReading.PmLog, 15)] = 0,
            [(AmdGpuReading.PmLog, 21)] = 0,
            [(AmdGpuReading.PmLog, 23)] = 15,
            [(AmdGpuReading.FullscreenFps, 0)] = 0,
            [(AmdGpuReading.MemoryUsedMegabytes, 0)] = 437,
            [(AmdGpuReading.MemoryTotalBytes, 0)] = 8176d * 1_048_576
        };
        public bool TryOpen() => Available;
        public IReadOnlyList<AmdGpuCard> Cards() => HasCards ? [Card] : [];
        public void BeginUpdate(AmdGpuCard card) { }
        public double? Read(AmdGpuCard card, AmdGpuReading reading, int index = 0) =>
            Values.TryGetValue((reading, index), out double value) ? value : null;
        public void Dispose() { }
    }
}
