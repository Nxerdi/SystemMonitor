using System.Net.NetworkInformation;
using SystemMonitor.Configuration;
using SystemMonitor.Hardware;
using SystemMonitor.Hardware.Native;
using SystemMonitor.Monitoring;
using Xunit;

namespace SystemMonitor.Tests;

/// Сетевая секция снапшота: один и тот же разбор для нативных интерфейсов
/// и для `/nic/*`, приходящих от удалённого LHM.
public class NetworkTests
{
    private static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    private static HardwareDto Nic(
        string id,
        string name,
        double? util,
        double? uploadedGb,
        double? downloadedGb,
        double? upBps,
        double? downBps,
        Dictionary<string, string>? meta = null)
    {
        var hw = new HardwareDto { Identifier = id, Name = name, Type = "network", Meta = meta };
        hw.Sensors.Add(new SensorDto { Identifier = $"{id}/load/1", Parent = id, Name = "Network Utilization", Type = "Load", Value = util });
        hw.Sensors.Add(new SensorDto { Identifier = $"{id}/data/2", Parent = id, Name = "Data Uploaded", Type = "Data", Value = uploadedGb });
        hw.Sensors.Add(new SensorDto { Identifier = $"{id}/data/3", Parent = id, Name = "Data Downloaded", Type = "Data", Value = downloadedGb });
        hw.Sensors.Add(new SensorDto { Identifier = $"{id}/throughput/7", Parent = id, Name = "Upload Speed", Type = "Throughput", Value = upBps });
        hw.Sensors.Add(new SensorDto { Identifier = $"{id}/throughput/8", Parent = id, Name = "Download Speed", Type = "Throughput", Value = downBps });
        return hw;
    }

    [Fact]
    public void RemoteStyleNic_IsParsedWithoutMeta()
    {
        // так выглядит узел от LHM Web Server: идентификатор URL-кодирован, Meta нет
        var tree = new List<HardwareDto>
        {
            Nic("/nic/%7B597C9C32-ABD7-461A-87FD-58496AEA720B%7D", "Ethernet", 0.1, 9.9, 99.1, 151195, 1937.8)
        };
        var snap = new SnapshotBuilder().Build(tree, "remote", false, Now);

        var nic = Assert.Single(snap.Network);
        Assert.Equal("Ethernet", nic.Name);
        Assert.Equal(151195, nic.UploadBytesSec);
        Assert.Equal(1937.8, nic.DownloadBytesSec);
        Assert.Equal(9.9, nic.UploadedGb);
        Assert.Equal(99.1, nic.DownloadedGb);
        Assert.Equal(0.1, nic.UtilizationPct);
        Assert.Null(nic.Up);                       // удалённый источник состояние линка не сообщает
        Assert.Null(nic.LinkSpeedBps);
        Assert.Equal("", nic.Kind);
        Assert.Equal("-nic--7b597c9c32-abd7-461a-87fd-58496aea720b-7d", nic.Id);
    }

    [Fact]
    public void NativeStyleNic_TakesKindStatusAndLinkSpeedFromMeta()
    {
        var meta = new Dictionary<string, string>
        {
            [NativeNetwork.MetaKind] = "Wi-Fi",
            [NativeNetwork.MetaStatus] = "up",
            [NativeNetwork.MetaSpeed] = "1000000000"
        };
        var tree = new List<HardwareDto> { Nic("/nic/{GUID}", "Беспроводная сеть", 1.2, 1, 2, 100, 200, meta) };

        var nic = Assert.Single(new SnapshotBuilder(local: true).Build(tree, "native", false, Now).Network);
        Assert.Equal("Wi-Fi", nic.Kind);
        Assert.True(nic.Up);
        Assert.Equal(1_000_000_000L, nic.LinkSpeedBps);
    }

    [Fact]
    public void DownInterfacesSinkBelowActiveOnes()
    {
        var up = new Dictionary<string, string> { [NativeNetwork.MetaStatus] = "up" };
        var down = new Dictionary<string, string> { [NativeNetwork.MetaStatus] = "down" };
        var tree = new List<HardwareDto>
        {
            Nic("/nic/a", "Отключённый", null, 0, 0, 0, 0, down),
            Nic("/nic/b", "Тихий", 0, 0.1, 0.2, 0, 0, up),
            Nic("/nic/c", "Рабочий", 5, 1, 2, 5000, 90000, up)
        };

        var order = new SnapshotBuilder().Build(tree, "native", false, Now).Network.Select(n => n.Name).ToArray();
        Assert.Equal(new[] { "Рабочий", "Тихий", "Отключённый" }, order);
    }

    [Fact]
    public void NicWithoutSensors_DegradesToNulls()
    {
        var tree = new List<HardwareDto> { new() { Identifier = "/nic/x", Name = "Пустой", Type = "network" } };
        var nic = Assert.Single(new SnapshotBuilder().Build(tree, "native", false, Now).Network);

        Assert.Null(nic.UploadBytesSec);
        Assert.Null(nic.DownloadBytesSec);
        Assert.Null(nic.UtilizationPct);
        Assert.Null(nic.Up);
    }

    [Fact]
    public void History_AppendsPerNicAndTotalThroughput()
    {
        var tree = new List<HardwareDto>
        {
            Nic("/nic/a", "A", 1, 1, 1, 1000, 2000),
            Nic("/nic/b", "B", 1, 1, 1, 500, 4000)
        };
        var snap = new SnapshotBuilder().Build(tree, "native", false, Now);

        var store = new HistoryStore(new AppConfig());
        store.AppendSnapshot(snap);
        var series = store.SnapshotWindow();

        Assert.Equal(1500, series["net.upload"][^1].Value);
        Assert.Equal(6000, series["net.download"][^1].Value);
        Assert.Contains("net.-nic-a.upload", series.Keys);
        Assert.Contains("net.-nic-b.download", series.Keys);
        Assert.Equal("B/s", Units.ForMetricKey("net.upload"));
        Assert.Equal("B/s", Units.ForMetricKey("net.-nic-a.download"));
    }

    [Theory]
    [InlineData(NetworkInterfaceType.Ethernet, "Ethernet")]
    [InlineData(NetworkInterfaceType.GigabitEthernet, "Ethernet")]
    [InlineData(NetworkInterfaceType.Wireless80211, "Wi-Fi")]
    [InlineData(NetworkInterfaceType.Ppp, "PPP")]
    public void KindOf_MapsAdapterTypesToShortLabels(NetworkInterfaceType type, string expected)
        => Assert.Equal(expected, NativeNetwork.KindOf(type));

    [Fact]
    public void NativeNetwork_EnumeratesThisMachineWithoutThrowing()
    {
        var net = new NativeNetwork();
        net.Update();
        net.Update();                              // второй тик даёт скорости
        var tree = net.Tree();

        Assert.All(tree, hw =>
        {
            Assert.Equal("network", hw.Type);
            Assert.StartsWith("/nic/", hw.Identifier);
            Assert.NotNull(hw.Meta);
            Assert.Contains(hw.Sensors, s => s.Name == "Upload Speed" && s.Type == "Throughput");
            Assert.Contains(hw.Sensors, s => s.Name == "Data Downloaded" && s.Type == "Data");
        });
    }
}
