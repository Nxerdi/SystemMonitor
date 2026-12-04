using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using SystemMonitor.Hardware;
using SystemMonitor.Monitoring;
using Xunit;

namespace SystemMonitor.Tests;

/// <summary>
/// Контракт Linux-сервера (server/linux/sm-server.py) с клиентом: дерево, которое сервер отдаёт на искусственной
/// файловой системе из его тестов (testdata/golden_tree.json), должно разбираться настоящим клиентом и превращаться
/// в нормальный снимок. Python здесь не запускается — файл сверяют тесты самого сервера, а эти тесты проверяют
/// принимающую сторону, поэтому расхождение форматов ловится в любом из двух наборов.
/// </summary>
public class LinuxServerContractTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 5, 12, 0, 0, TimeSpan.Zero);

    private static string GoldenPath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, "server", "linux", "testdata", "golden_tree.json");
            if (File.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        throw new FileNotFoundException("server/linux/testdata/golden_tree.json не найден выше " + AppContext.BaseDirectory);
    }

    /// Дерево сервера с «свежим» collected_at, иначе клиент справедливо сочтёт эталон устаревшим.
    private static string FreshGolden()
    {
        var node = JsonNode.Parse(File.ReadAllText(GoldenPath()))!.AsObject();
        node["collected_at"] = Now.ToUnixTimeSeconds();
        return node.ToJsonString();
    }

    private sealed class StubHandler(string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });
    }

    private static async Task<IReadOnlyList<HardwareDto>> ReceiveAsync()
    {
        using var src = new RemoteSmSource("Linux", "http://10.0.0.8:8086/", "tok", new StubHandler(FreshGolden()), () => Now);
        await src.UpdateAsync(CancellationToken.None);
        Assert.True(src.Online, src.LastError);
        return src.EnumerateTree();
    }

    private static IEnumerable<HardwareDto> Flatten(IEnumerable<HardwareDto> nodes) =>
        nodes.SelectMany(n => new[] { n }.Concat(Flatten(n.SubHardware)));

    [Fact]
    public void GoldenTreeParsesAsProtocolV1WithConsistentParentsAndUniqueIdentifiers()
    {
        var tree = JsonSerializer.Deserialize<SmTreeEnvelope>(File.ReadAllText(GoldenPath()), SmProtocol.Json)!;

        Assert.Equal(SmProtocol.Version, tree.Protocol);
        Assert.NotEmpty(tree.Hardware);
        var sensors = Flatten(tree.Hardware).SelectMany(h => h.Sensors.Select(s => (Hw: h, Sensor: s))).ToList();
        Assert.All(sensors, x => Assert.Equal(x.Hw.Identifier, x.Sensor.Parent));
        Assert.Equal(sensors.Count, sensors.Select(x => x.Sensor.Identifier).Distinct().Count());
        Assert.Equal(tree.Hardware.Count, tree.Hardware.Select(h => h.Identifier).Distinct().Count());
    }

    [Fact]
    public async Task ClientAcceptsTheLinuxServerTreeWithoutLosingAnything()
    {
        var expected = JsonSerializer.Deserialize<SmTreeEnvelope>(File.ReadAllText(GoldenPath()), SmProtocol.Json)!;

        var received = await ReceiveAsync();

        var ids = (IEnumerable<HardwareDto> t) => Flatten(t).SelectMany(h => h.Sensors).Select(s => s.Identifier).OrderBy(x => x).ToList();
        Assert.Equal(ids(expected.Hardware), ids(received));
    }

    [Fact]
    public async Task DashboardIsBuiltFromTheLinuxTreeLikeFromAnyOtherSource()
    {
        var tree = await ReceiveAsync();

        var snap = new SnapshotBuilder().Build(tree, "remote", false, Now.ToUnixTimeSeconds());

        Assert.NotNull(snap.Cpu);
        Assert.Equal(40, snap.Cpu!.Load);
        Assert.Equal(42, snap.Cpu.Temperature);
        Assert.NotNull(snap.Memory);
        Assert.Equal(50, snap.Memory!.Load);
        Assert.Equal(1.0, snap.Memory.TotalGb!.Value, 3);
        // NVMe, SATA SSD и HDD различаются по идентификатору узла (/nvme, /ssd, /hdd) так же, как у остальных источников
        Assert.Equal(["HDD", "NVMe", "SSD"], snap.Storage.Select(s => s.Media).OrderBy(x => x).ToArray());
        Assert.All(snap.Storage, s => Assert.NotNull(s.ReadRateBytesSec));
        var nic = Assert.Single(snap.Network);
        Assert.Equal("eth0", nic.Name);
        Assert.NotNull(nic.DownloadBytesSec);
        var fan = Assert.Single(snap.Fans);
        Assert.Equal(1200, fan.Rpm);
    }
}
