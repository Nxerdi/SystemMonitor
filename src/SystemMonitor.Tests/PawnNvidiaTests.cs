using SystemMonitor.Hardware.Native.Pawn.Nvidia;
using Xunit;

namespace SystemMonitor.Tests;

public sealed class PawnNvidiaTests
{
    [Fact]
    public void Rtx3060MatchesGoldenWithoutD3dAndConvertsUnits()
    {
        using var module = new NvidiaModule(new FakeApi());
        Assert.True(module.TryOpen());
        module.Update();
        var node = Assert.Single(module.Snapshot());
        Assert.Equal("gpu-nvidia", module.Id);
        Assert.Equal("gpu-nvidia", node.Type);
        Assert.Equal("/gpu-nvidia/0", node.Identifier);
        Assert.Equal("NVIDIA GeForce RTX 3060", node.Name);

        var actual = node.Sensors.ToDictionary(s => s.Identifier);
        string path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Fixtures", "golden-gpu-nvidia.tsv"));
        var expected = File.ReadAllLines(path).Select(x => x.Split('\t'))
            .Where(x => x.Length >= 3 && !x[2].StartsWith("D3D ", StringComparison.Ordinal))
            .ToArray();
        Assert.Equal(expected.Length, actual.Count);
        foreach (var row in expected)
        {
            // В самом дампе /load/3 указан дважды: GPU Bus и GPU Memory.
            string id = row[2] == "GPU Memory" && row[1] == "Load" ? "/gpu-nvidia/0/load/6" : row[0];
            Assert.True(actual.TryGetValue(id, out var sensor), id);
            Assert.Equal(row[1], sensor!.Type);
            Assert.Equal(row[2], sensor.Name);
            Assert.Equal(node.Identifier, sensor.Parent);
        }
        Assert.Equal(25.476, actual["/gpu-nvidia/0/power/0"].Value!.Value, 3);
        Assert.Equal(13_949_952, actual["/gpu-nvidia/0/throughput/0"].Value);
        Assert.Equal(12_288, actual["/gpu-nvidia/0/smalldata/2"].Value);
        Assert.Equal(0.64375, actual["/gpu-nvidia/0/voltage/0"].Value!.Value, 5);
        Assert.InRange(actual["/gpu-nvidia/0/load/6"].Value!.Value, 14.72, 14.74);
    }

    [Fact]
    public void FailedReadingOnlyRemovesThatSensor()
    {
        var api = new FakeApi();
        using var module = new NvidiaModule(api);
        Assert.True(module.TryOpen());
        api.Failed = NvidiaReading.HotSpotTemperature;
        module.Update();
        var node = Assert.Single(module.Snapshot());
        Assert.DoesNotContain(node.Sensors, x => x.Name == "GPU Hot Spot");
        Assert.Contains(node.Sensors, x => x.Name == "GPU Core" && x.Type == "Temperature");
        Assert.Contains(node.Sensors, x => x.Name == "GPU Package");
    }

    [Fact]
    public void NoLibrariesOrCardsMeansNoModule()
    {
        using var noLibraries = new NvidiaModule(new FakeApi { Available = false });
        Assert.False(noLibraries.TryOpen());
        Assert.Empty(noLibraries.Snapshot());
        using var noCards = new NvidiaModule(new FakeApi { HasCards = false });
        Assert.False(noCards.TryOpen());
    }

    [Fact]
    public void PciBusMatchingIgnoresDifferentEnumerationOrder()
    {
        NvidiaCard[] cards = [new(0, "GPU A", 4), new(1, "GPU B", 2), new(2, "GPU C", null)];
        var match = NvidiaMatching.ByPciBus(cards, [(2u, "NVML B"), (4u, "NVML A")]);
        Assert.Equal("NVML A", match[0]);
        Assert.Equal("NVML B", match[1]);
        Assert.False(match.ContainsKey(2));
    }

    private sealed class FakeApi : INvidiaApi
    {
        public bool Available = true;
        public bool HasCards = true;
        public NvidiaReading? Failed;
        public bool TryOpen() => Available;
        public IReadOnlyList<NvidiaCard> Cards() => HasCards ? [new(0, "GeForce RTX 3060", 1)] : [];
        public double? Read(NvidiaCard card, NvidiaReading reading, int index = 0)
        {
            if (reading == Failed) throw new InvalidOperationException("NVAPI unavailable");
            return reading switch
            {
                NvidiaReading.CoreTemperature => 41,
                NvidiaReading.HotSpotTemperature => 51.78125,
                NvidiaReading.CoreClockKHz => 577_000,
                NvidiaReading.MemoryClockKHz => 810_000,
                NvidiaReading.FanRpm when index is 1 or 2 => 0,
                NvidiaReading.FanPercent when index is 1 or 2 => 0,
                NvidiaReading.CoreLoad => 23,
                NvidiaReading.MemoryControllerLoad => 23,
                NvidiaReading.VideoLoad => 0,
                NvidiaReading.BusLoad => 0,
                NvidiaReading.GpuPowerPercentMilli => 14_713,
                NvidiaReading.BoardPowerPercentMilli => 14_704,
                NvidiaReading.CoreMicrovolts => 643_750,
                NvidiaReading.MemoryTotalBytes => 12_288d * 1_048_576,
                NvidiaReading.MemoryFreeBytes => 10_478d * 1_048_576,
                NvidiaReading.PackageMilliwatts => 25_476,
                NvidiaReading.PcieRxKBytes => 13_623,
                NvidiaReading.PcieTxKBytes => 4_638,
                _ => null
            };
        }
        public void Dispose() { }
    }
}
