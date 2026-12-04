using System.Text.Json;
using SystemMonitor.Hardware;
using Xunit;

namespace SystemMonitor.Server.Tests;

public class CollectorTests
{
    private sealed class FakeSource(List<HardwareDto> tree) : IHardwareSource
    {
        public string Kind => "fake";
        public bool ElevatedRecommended => false;
        public int Updates;
        public void Update() => Updates++;
        public IReadOnlyList<HardwareDto> EnumerateTree() => tree;
        public void Dispose() { }
    }

    private static HardwareDto Hw(params SensorDto[] sensors)
    {
        var hw = new HardwareDto { Identifier = "/cpu/0", Name = "Тестовый CPU «Ryzen»", Type = "cpu" };
        hw.Sensors.AddRange(sensors);
        hw.SubHardware.Add(new HardwareDto { Identifier = "/cpu/0/sub", Parent = "/cpu/0", Name = "sub", Type = "superio" });
        return hw;
    }

    private static SensorDto S(string id, double? v, string type = "Temperature") =>
        new() { Identifier = id, Parent = "/cpu/0", Name = id, Type = type, Value = v };

    [Fact]
    public void TickPublishesAnImmutableSerializedSnapshotAndCountsSequence()
    {
        var store = new SnapshotStore();
        var source = new FakeSource([Hw(S("/cpu/0/temperature/0", 55.5))]);
        var collector = new SensorCollector(new ServerConfig { Name = "Сервер-1" }, store, _ => source);

        collector.Tick(source);
        var first = store.Latest!;
        collector.Tick(source);
        var second = store.Latest!;

        Assert.Equal(2, source.Updates);
        Assert.Equal(1, first.Seq);
        Assert.Equal(2, second.Seq);
        Assert.Equal("fake", second.SourceKind);
        var env = JsonSerializer.Deserialize<SmTreeEnvelope>(second.TreeJson, SmProtocol.Json)!;
        Assert.Equal("Сервер-1", env.Machine);
        Assert.Equal(55.5, env.Hardware[0].Sensors[0].Value);
        Assert.Equal("Тестовый CPU «Ryzen»", env.Hardware[0].Name);   // кириллица и кавычки не портятся в UTF-8
        Assert.Equal("/cpu/0", env.Hardware[0].SubHardware[0].Parent);
    }

    [Fact]
    public void NotANumberAndInfinityAndMissingValuesSurviveTheRoundTrip()
    {
        // датчик может отдать NaN/∞ (деление на ноль в драйвере): сериализация не должна падать и ронять весь снимок
        var store = new SnapshotStore();
        var source = new FakeSource([Hw(S("/a", double.NaN), S("/b", double.PositiveInfinity), S("/c", null), S("/d", -3.25))]);
        new SensorCollector(new ServerConfig(), store, _ => source).Tick(source);

        var sensors = JsonSerializer.Deserialize<SmTreeEnvelope>(store.Latest!.TreeJson, SmProtocol.Json)!.Hardware[0].Sensors;
        Assert.True(double.IsNaN(sensors[0].Value!.Value));
        Assert.True(double.IsPositiveInfinity(sensors[1].Value!.Value));
        Assert.Null(sensors[2].Value);
        Assert.Equal(-3.25, sensors[3].Value);
    }

    [Fact]
    public void SourceFactoryBuildsTheRequestedSourceKind()
    {
        using var mock = SourceFactory.Create(new ServerConfig { Source = "mock" });
        using var native = SourceFactory.Create(new ServerConfig { Source = "native" });
        Assert.Equal("mock", mock.Kind);
        Assert.Equal("native", native.Kind);
    }

    [Fact]
    public void ModuleStatusesAreNamedLikeTheProtocolDocumentsThem()
    {
        using var native = SourceFactory.Create(new ServerConfig { Source = "native" });
        var store = new SnapshotStore();
        new SensorCollector(new ServerConfig(), store, _ => native).Tick(native);
        Assert.Empty(store.Latest!.Modules);      // у native/mock модулей pawn нет

        Assert.Equal("active", SensorCollector.StatusName(Hardware.Native.Pawn.PawnModuleStatus.Active));
        Assert.Equal("not_applicable", SensorCollector.StatusName(Hardware.Native.Pawn.PawnModuleStatus.NotApplicable));
        Assert.Equal("disabled", SensorCollector.StatusName(Hardware.Native.Pawn.PawnModuleStatus.DisabledByUser));
        Assert.Equal("failed", SensorCollector.StatusName(Hardware.Native.Pawn.PawnModuleStatus.Failed));
    }
}
