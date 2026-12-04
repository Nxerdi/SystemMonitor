using SystemMonitor.Hardware;
using Xunit;

namespace SystemMonitor.Tests;

/// Мердж не должен менять узлы источника: кэширующий источник отдаёт одни и те же объекты каждый тик.
public class CompositeSourceTests
{
    private sealed class FakeSource : IHardwareSource
    {
        public List<HardwareDto> Tree = new();
        public string Kind => "fake";
        public bool ElevatedRecommended => false;
        public void Update() { }
        public IReadOnlyList<HardwareDto> EnumerateTree() => Tree;
        public void Dispose() { }
    }

    private static SensorDto Sensor(string id, string name, string type, double? value) =>
        new() { Identifier = id, Name = name, Type = type, Value = value };

    private static HardwareDto Node(string id, string name, string type, params SensorDto[] sensors) =>
        new() { Identifier = id, Name = name, Type = type, Sensors = sensors.ToList() };

    private static double? ValueOf(IReadOnlyList<HardwareDto> tree, string hwType, string sensorName) =>
        tree.Single(h => h.Type == hwType).Sensors.Single(s => s.Name == sensorName).Value;

    [Fact]
    public void NativeCpuLoadFollowsEveryTick()
    {
        var primary = new FakeSource { Tree = { Node("/cpu/0", "CPU", "cpu") } };
        var native = Sensor("/native/cpu/load/total", "CPU Total", "Load", 10);
        var enricher = new FakeSource { Tree = { Node("/native/cpu", "CPU", "cpu", native) } };
        var composite = new CompositeSource(primary, enricher);

        Assert.Equal(10.0, ValueOf(composite.EnumerateTree(), "cpu", "CPU Total"));

        native.Value = 55;
        Assert.Equal(55.0, ValueOf(composite.EnumerateTree(), "cpu", "CPU Total"));
    }

    [Fact]
    public void PrimaryNodesAreNotMutated()
    {
        var primary = new FakeSource { Tree = { Node("/cpu/0", "CPU", "cpu") } };
        var enricher = new FakeSource
        {
            Tree = { Node("/native/cpu", "CPU", "cpu", Sensor("/native/cpu/load/total", "CPU Total", "Load", 10)) }
        };

        new CompositeSource(primary, enricher).EnumerateTree();

        Assert.Empty(primary.Tree.Single(h => h.Type == "cpu").Sensors);
    }

    [Fact]
    public void NativeStorageRatesFollowEveryTick()
    {
        var primary = new FakeSource { Tree = { Node("/nvme/0", "Disk", "storage") } };
        var native = Sensor("/native/pd/0/read", "Read Rate", "Throughput", 100);
        var enricher = new FakeSource { Tree = { Node("/native/pd/0", "Disk", "storage", native) } };
        var composite = new CompositeSource(primary, enricher);

        Assert.Equal(100.0, ValueOf(composite.EnumerateTree(), "storage", "Read Rate"));

        native.Value = 250;
        Assert.Equal(250.0, ValueOf(composite.EnumerateTree(), "storage", "Read Rate"));
    }

    [Fact]
    public void CloneTreeCopiesDeeply()
    {
        var child = Node("/child", "Child", "cpu", Sensor("/child/s1", "ChildSensor", "Load", 42));
        var h = Node("/parent", "Parent", "cpu", Sensor("/parent/s1", "ParentSensor", "Load", 7));
        h.SubHardware.Add(child);
        h.Meta = new Dictionary<string, string> { ["k"] = "v" };

        var c = CompositeSource.CloneTree(h);

        Assert.False(ReferenceEquals(c, h));
        Assert.False(ReferenceEquals(c.Sensors, h.Sensors));
        Assert.False(ReferenceEquals(c.Sensors[0], h.Sensors[0]));
        Assert.Equal(h.Sensors[0].Value, c.Sensors[0].Value);
        Assert.False(ReferenceEquals(c.SubHardware.Single(), child));
        Assert.Equal("ChildSensor", c.SubHardware.Single().Sensors.Single().Name);
        Assert.False(ReferenceEquals(c.Meta, h.Meta));
        Assert.Equal("v", c.Meta!["k"]);
    }
}
