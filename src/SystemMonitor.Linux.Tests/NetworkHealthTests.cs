using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using SystemMonitor.Central;
using SystemMonitor.Api;
using Xunit;

namespace SystemMonitor.Linux.Tests;

[Collection("env")]
public sealed class NetworkHealthTests
{
    [Fact]
    public void OnlySimultaneousDistinctValidMacsAreConflicts()
    {
        var rows = new (string, string)[]
        {
            ("192.168.2.5", "AA:BB:CC:DD:EE:02"), ("192.168.2.5", "aa-bb-cc-dd-ee-02"),
            ("192.168.2.5", "aa:bb:cc:dd:ee:04"), ("192.168.2.6", "aa:bb:cc:dd:ee:02"),
            ("192.168.2.6", "ff:ff:ff:ff:ff:ff"), ("192.168.2.6", "01:00:5e:00:00:01"),
            ("192.168.2.6", "00:00:00:00:00:00"), ("::1", "aa:bb:cc:dd:ee:04"),
            ("127.0.0.1", "aa:bb:cc:dd:ee:04"), ("224.1.1.1", "aa:bb:cc:dd:ee:04")
        };
        var conflict = Assert.Single(IpConflictDetector.Detect(rows));
        Assert.Equal("192.168.2.5", conflict.Ip); Assert.Equal(new[] { "aa:bb:cc:dd:ee:02", "aa:bb:cc:dd:ee:04" }, conflict.Macs);
        Assert.Null(IpConflictDetector.NormalizeMac("aa:bb-cc:dd:ee:02"));
        Assert.Empty(IpConflictDetector.Detect([("192.168.2.5", "aa:bb:cc:dd:ee:02")]));
        Assert.Empty(IpConflictDetector.Detect([("192.168.2.5", "aa:bb:cc:dd:ee:04")]));
    }

    [Fact]
    public void VpnRemindersWaitFiveMinutesSurviveRestartAndAreCancelledOnRecovery()
    {
        using var dir = new TempDir(); var path = Path.Combine(dir.Path, "events.db");
        var store = new IncidentStore(path);
        void Sample(IncidentStore s, double value, long time) => s.Sample("vpn", "vpn.example.net:443", "vpn.example.net", "Нет связи с VPN: vpn.example.net:443", "vpn.unavailable", value, .5, 0, 0, 10, time);
        Sample(store, 1, 100); var opened = store.Next(100)!; store.Delivery(opened.Id, 101, 1, null, 0);
        store.Remind("vpn", 300, 400); Assert.Null(store.Next(400));
        store = new IncidentStore(path); store.Remind("vpn", 300, 401);
        var reminder = store.Next(401)!; Assert.Contains("Напоминание", reminder.Text); Assert.Contains("ID проблемы: 1", reminder.Text);
        store.Remind("vpn", 300, 1000); Assert.Equal(reminder.Id, store.Next(1000)!.Id);
        store.Delivery(reminder.Id, 1000, null, "temporary error", 30);
        Sample(store, 0, 1010); Sample(store, 0, 1020);
        var recovery = store.Next(1020)!; Assert.NotEqual(reminder.Id, recovery.Id); Assert.Contains("Связь с VPN восстановлена", recovery.Text);
        store.Delivery(recovery.Id, 1020, 2, null, 0); store.Remind("vpn", 300, 2000); Assert.Null(store.Next(2000));
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
    }

    [Fact]
    public async Task ConflictRecoveryRequiresFreshScansAndMissingDataNeverClearsIt()
    {
        using var dir = new TempDir(); string snapshot = Path.Combine(dir.Path, "arp.json"), settings = Path.Combine(dir.Path, "central.json");
        File.WriteAllText(settings, JsonSerializer.Serialize(new CentralSettings { VpnEnabled = false, DuplicateIpEnabled = true, ArpSnapshotPath = snapshot }, JsonOpts.Default));
        using var env = new EnvScope().Set("SM_CENTRAL_CONFIG", settings);
        var store = new IncidentStore(Path.Combine(dir.Path, "db")); var monitor = new NetworkHealthMonitor(new CentralSettingsStore(), store);
        void Report(long time, bool conflict, string? error = null) => File.WriteAllText(snapshot, JsonSerializer.Serialize(new ArpScan(time, "192.168.2.0/24", conflict ? [new("192.168.2.9", "aa:bb:cc:dd:ee:02"), new("192.168.2.9", "aa:bb:cc:dd:ee:04")] : [new("192.168.2.9", "aa:bb:cc:dd:ee:02")], error), JsonOpts.Default));
        Report(100, true); await monitor.PollAsync(100, default); Assert.Single(store.List(true));
        Report(110, false); await monitor.PollAsync(110, default);
        await monitor.PollAsync(140, default); Assert.Single(store.List(true)); // same old scan cannot confirm recovery
        Report(141, false, "collector error"); await monitor.PollAsync(141, default); Assert.Single(store.List(true));
        Report(150, false); await monitor.PollAsync(150, default); Assert.Single(store.List(true));
        Report(180, false); await monitor.PollAsync(180, default); Assert.Empty(store.List(true));
        Assert.Contains("устранено", IncidentStore.Message(1, "LAN", "192.168.2.9", "Conflict", "ip.duplicate", 0, .5, 100, 180));
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
    }

    [Fact]
    public async Task TcpProbeDistinguishesAnOpenPortFromAClosedPort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        Assert.True(await NetworkHealthMonitor.CanConnect("127.0.0.1", port, default));
        listener.Stop(); Assert.False(await NetworkHealthMonitor.CanConnect("127.0.0.1", port, default));
    }
}
