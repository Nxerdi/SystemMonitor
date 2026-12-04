using SystemMonitor.Hardware.Native.Pawn.IntelGpu;
using Xunit;

namespace SystemMonitor.Tests;

public sealed class PawnIntelGpuTests
{
    [Fact]
    public void ArcExposesLhmNamesTypesAndIdentifiers()
    {
        var api = new FakeApi();
        api.SetAll();
        using var module = new IntelGpuModule(api);
        Assert.True(module.TryOpen());
        module.Update();
        api.Values[(0, IntelGpuReading.Timestamp, 0)] = new(2);
        api.Values[(0, IntelGpuReading.GpuEnergy, 0)] = new(110);
        api.Values[(0, IntelGpuReading.TotalEnergy, 0)] = new(220);
        api.Values[(0, IntelGpuReading.GlobalActivity, 0)] = new(1.5);
        api.Values[(0, IntelGpuReading.RenderActivity, 0)] = new(1.25);
        api.Values[(0, IntelGpuReading.MediaActivity, 0)] = new(1.1);
        module.Update();
        var node = Assert.Single(module.Snapshot());
        Assert.Equal("gpu-intel", module.Id);
        Assert.Equal("gpu-intel", node.Type);
        Assert.Equal("/gpu-intel/0x56A0", node.Identifier);
        Assert.Equal("Intel Arc A770", node.Name);
        var expected = new (string Type, int Index, string Name)[]
        {
            ("Power",0,"GPU Package"),("Power",1,"GPU Total"),
            ("Temperature",0,"GPU Core"),("Temperature",1,"GPU Memory"),
            ("Clock",0,"GPU Core"),("Clock",1,"GPU Memory"),
            ("Voltage",0,"GPU Core"),("Voltage",1,"GPU Memory"),
            ("Load",0,"GPU Core"),("Load",1,"GPU Render/Compute"),
            ("Load",2,"GPU Media"),("Load",3,"GPU Memory"),
            ("Data",0,"GPU Memory Free"),("Data",1,"GPU Memory Used"),("Data",2,"GPU Memory Total"),
            ("Throughput",0,"GPU Memory Read"),("Throughput",1,"GPU Memory Write"),
            ("Fan",0,"GPU Fan 1"),("Fan",1,"GPU Fan 2")
        };
        Assert.Equal(expected.Length, node.Sensors.Count);
        foreach (var (type, index, name) in expected)
        {
            var sensor = Assert.Single(node.Sensors.Where(s => s.Identifier ==
                $"/gpu-intel/0x56A0/{type.ToLowerInvariant()}/{index}"));
            Assert.Equal(type, sensor.Type);
            Assert.Equal(name, sensor.Name);
            Assert.Equal(node.Identifier, sensor.Parent);
        }
        var values = node.Sensors.ToDictionary(s => s.Identifier, s => s.Value);
        Assert.Equal(10, values["/gpu-intel/0x56A0/power/0"]);
        Assert.Equal(20, values["/gpu-intel/0x56A0/power/1"]);
        Assert.Equal(50, values["/gpu-intel/0x56A0/load/0"]);
        Assert.Equal(25, values["/gpu-intel/0x56A0/load/1"]);
        Assert.Equal(10, values["/gpu-intel/0x56A0/load/2"]!.Value, 5);
        Assert.Equal(1024d * 1024 * 1024, values["/gpu-intel/0x56A0/data/1"]);
        Assert.Equal(25, values["/gpu-intel/0x56A0/load/3"]);
        Assert.Equal(12d * 1_048_576, values["/gpu-intel/0x56A0/throughput/0"]);
        Assert.Equal(2d * 1_073_741_824, values["/gpu-intel/0x56A0/throughput/1"]);
    }

    [Fact]
    public void IntegratedOnlyExposesIgclTelemetry()
    {
        var api = new FakeApi { CardsList = [new(1, "Intel(R) Iris Xe Graphics", 0x9A49, true,
            @"PCI\VEN_8086&DEV_9A49\3&11583659&0&10")] };
        api.Values[(1, IntelGpuReading.CoreTemperature, 0)] = new(51);
        api.Values[(1, IntelGpuReading.CoreClock, 0)] = new(800);
        api.Values[(1, IntelGpuReading.CoreVoltage, 0)] = new(0.85);
        using var module = new IntelGpuModule(api);
        Assert.True(module.TryOpen());
        module.Update();
        var node = Assert.Single(module.Snapshot());
        Assert.Equal("gpu-intel", node.Type);
        Assert.Equal("/gpu-intel-integrated/PCI%5CVEN_8086%26DEV_9A49%5C3%2611583659%260%2610", node.Identifier);
        Assert.Equal(new[] { ("Temperature", "GPU Core"), ("Clock", "GPU Core"), ("Voltage", "GPU Core") },
            node.Sensors.Select(s => (s.Type, s.Name)));
        Assert.All(node.Sensors, s => Assert.EndsWith("/0", s.Identifier));
    }

    [Fact]
    public void ResetAndZeroElapsedDoNotCreateInvalidLoadOrPower()
    {
        var api = new FakeApi();
        api.Values[(0, IntelGpuReading.Timestamp, 0)] = new(10);
        api.Values[(0, IntelGpuReading.GpuEnergy, 0)] = new(50);
        api.Values[(0, IntelGpuReading.GlobalActivity, 0)] = new(5);
        using var module = new IntelGpuModule(api);
        Assert.True(module.TryOpen());
        module.Update();
        Assert.Empty(module.Snapshot()[0].Sensors);
        api.Values[(0, IntelGpuReading.GpuEnergy, 0)] = new(40);
        api.Values[(0, IntelGpuReading.GlobalActivity, 0)] = new(4);
        module.Update();
        Assert.Empty(module.Snapshot()[0].Sensors);
        api.Values[(0, IntelGpuReading.Timestamp, 0)] = new(11);
        module.Update();
        Assert.Equal(0, module.Snapshot()[0].Sensors.Single(s => s.Type == "Power").Value);
        Assert.Equal(0, module.Snapshot()[0].Sensors.Single(s => s.Type == "Load").Value);
        api.Values[(0, IntelGpuReading.Timestamp, 0)] = new(12);
        api.Values[(0, IntelGpuReading.GpuEnergy, 0)] = new(50);
        api.Values[(0, IntelGpuReading.GlobalActivity, 0)] = new(4.4);
        module.Update();
        Assert.Equal(10, module.Snapshot()[0].Sensors.Single(s => s.Type == "Power").Value);
        Assert.Equal(40, module.Snapshot()[0].Sensors.Single(s => s.Type == "Load").Value!.Value, 5);
    }

    [Fact]
    public void MissingReadingsAreSkippedIndividually()
    {
        var api = new FakeApi();
        api.Values[(0, IntelGpuReading.CoreTemperature, 0)] = new(42);
        api.Values[(0, IntelGpuReading.CoreClock, 0)] = new(double.NaN);
        api.Values[(0, IntelGpuReading.MemoryTotalBytes, 0)] = new(400);
        api.Values[(0, IntelGpuReading.MemoryUsedBytes, 0)] = new(500);
        using var module = new IntelGpuModule(api);
        Assert.True(module.TryOpen());
        module.Update();
        Assert.Equal("GPU Core", Assert.Single(module.Snapshot()[0].Sensors).Name);
    }

    [Fact]
    public void NoLibraryOrCardsMeansNoModule()
    {
        using var noLibrary = new IntelGpuModule(new FakeApi { Available = false });
        Assert.False(noLibrary.TryOpen());
        Assert.Empty(noLibrary.Snapshot());
        using var noCards = new IntelGpuModule(new FakeApi { CardsList = [] });
        Assert.False(noCards.TryOpen());
    }

    private sealed class FakeApi : IIntelGpuApi
    {
        public bool Available = true;
        public IReadOnlyList<IntelGpuCard> CardsList = [new(0, "Intel Arc A770", 0x56A0, false)];
        public readonly Dictionary<(int, IntelGpuReading, int), IntelGpuValue> Values = [];
        public bool TryOpen() => Available;
        public IReadOnlyList<IntelGpuCard> Cards() => CardsList;
        public int FanCount(IntelGpuCard card) => card.Integrated ? 0 : Values.ContainsKey((card.Index, IntelGpuReading.FanRpm, 1)) ? 2 : 0;
        public void BeginUpdate(IntelGpuCard card) { }
        public IntelGpuValue? Read(IntelGpuCard card, IntelGpuReading reading, int index = 0) =>
            Values.TryGetValue((card.Index, reading, index), out var value) ? value : null;
        public void Dispose() { }
        public void SetAll()
        {
            void Put(IntelGpuReading kind, double value, IntelGpuUnit unit = IntelGpuUnit.Native, int index = 0) =>
                Values[(0, kind, index)] = new(value, unit);
            Put(IntelGpuReading.Timestamp, 1);
            Put(IntelGpuReading.GpuEnergy, 100);
            Put(IntelGpuReading.TotalEnergy, 200);
            Put(IntelGpuReading.GlobalActivity, 1);
            Put(IntelGpuReading.RenderActivity, 1);
            Put(IntelGpuReading.MediaActivity, 1);
            Put(IntelGpuReading.CoreTemperature, 55);
            Put(IntelGpuReading.MemoryTemperature, 60);
            Put(IntelGpuReading.CoreClock, 1800);
            Put(IntelGpuReading.MemoryClock, 2000);
            Put(IntelGpuReading.CoreVoltage, 0.9);
            Put(IntelGpuReading.MemoryVoltage, 1.1);
            Put(IntelGpuReading.MemoryTotalBytes, 4d * 1024 * 1024 * 1024);
            Put(IntelGpuReading.MemoryUsedBytes, 1d * 1024 * 1024 * 1024);
            Put(IntelGpuReading.MemoryReadBandwidth, 12, IntelGpuUnit.MegabytesPerSecond);
            Put(IntelGpuReading.MemoryWriteBandwidth, 2, IntelGpuUnit.GigabytesPerSecond);
            Put(IntelGpuReading.FanRpm, 1200, index: 0);
            Put(IntelGpuReading.FanRpm, 1300, index: 1);
        }
    }
}
