using Microsoft.Data.Sqlite;
using SystemMonitor.Central;
using Xunit;

namespace SystemMonitor.Linux.Tests;

public sealed class CentralIncidentTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sm-central-" + Guid.NewGuid().ToString("N"));
    private string Db => Path.Combine(_dir, "events.db");
    [Fact]
    public void IncidentSurvivesRestartAndMissingDataNeverResolvesIt()
    {
        var store = new IncidentStore(Db);
        void Sample(IncidentStore s, double? value, long now) => s.Sample("host:gpu", "Server", "192.168.2.101", "GPU hot", "gpu0.temperature", value, 80, 3, 10, 30, now);
        Sample(store, 81, 100); Assert.Empty(store.List(true)); Sample(store, 82, 110);
        var first = Assert.Single(store.List(true)); Assert.Equal(100, first.StartedAt);
        var restarted = new IncidentStore(Db);
        Sample(restarted, null, 115); Assert.Single(restarted.List(true));
        Sample(restarted, 76, 120); Sample(restarted, 79, 140); Sample(restarted, 76, 150); Sample(restarted, 76, 170);
        Assert.Single(restarted.List(true)); Sample(restarted, 76, 180); Assert.Empty(restarted.List(true));
        var resolved = Assert.Single(restarted.List(false)); Assert.Equal(first.Id, resolved.Id); Assert.Equal(180, resolved.ResolvedAt);
        var opened = restarted.Next(200)!; Assert.Contains("Проблема", opened.Text);
        restarted.Delivery(opened.Id, 200, 42, null, 0);
        var recovery = restarted.Next(201)!; Assert.Contains("Исправлено", recovery.Text); Assert.Contains(first.Id.ToString(), recovery.Text);
        restarted.Delivery(recovery.Id, 201, 43, null, 0); Assert.Null(restarted.Next(202));
    }
    [Fact]
    public void FailedDeliveryKeepsOrderAndSurvivesRestartWithoutOpeningDuplicates()
    {
        var store = new IncidentStore(Db);
        for (int t = 100; t < 160; t += 5) store.Sample("h:offline", "S", "192.168.2.5", "Offline", "unavailable", 1, .5, 0, 30, 10, t);
        Assert.Single(store.List(true)); var first = store.Next(200)!;
        store.Delivery(first.Id, 200, null, "temporary outage", 30);
        var restarted = new IncidentStore(Db); Assert.Null(restarted.Next(220)); Assert.Equal(first.Id, restarted.Next(230)!.Id);
        restarted.Sample("h:offline", "S", "192.168.2.5", "Offline", "unavailable", 0, .5, 0, 30, 10, 240);
        restarted.Sample("h:offline", "S", "192.168.2.5", "Offline", "unavailable", 0, .5, 0, 30, 10, 250);
        Assert.Equal(first.Id, restarted.Next(260)!.Id);
        restarted.Delivery(first.Id, 260, 1, null, 0); Assert.Contains("снова в сети", restarted.Next(261)!.Text);
    }
    [Fact]
    public void ThresholdIsStrictAndLongGapsDoNotCountAsContinuousSamples()
    {
        var s = new IncidentRuntime(); Assert.Equal(IncidentChange.None, IncidentTransition.Step(s, 80, 80, 3, 10, 30, 100));
        IncidentTransition.Step(s, 81, 80, 3, 10, 30, 110);
        Assert.Equal(IncidentChange.None, IncidentTransition.Step(s, 81, 80, 3, 10, 30, 180));
        Assert.Equal(IncidentChange.Open, IncidentTransition.Step(s, 81, 80, 3, 10, 30, 190));
        Assert.Equal(IncidentChange.None, IncidentTransition.Step(s, double.NaN, 80, 3, 10, 30, 195)); Assert.True(s.Active);
    }
    [Fact]
    public void RouterCountersHandleResetGapsAndOneGigabitCapacity()
    {
        Assert.Equal(750_000_000d, PortRate.BitsPerSecond(true, 8, 800_000_000, 50_000_000));
        Assert.Equal(75d, PortRate.BitsPerSecond(true, 8, 800_000_000, 50_000_000) / 1_000_000_000 * 100);
        Assert.Null(PortRate.BitsPerSecond(true, -5, 100, 10));
        Assert.Null(PortRate.BitsPerSecond(true, 60, 100, 10));
        Assert.Null(PortRate.BitsPerSecond(true, 5, 1, 100));
        Assert.Null(PortRate.BitsPerSecond(false, 5, 100, 10));
        Assert.Null(PortRate.BitsPerSecond(true, 5, 100, null));
        Assert.Equal(0d, PortRate.BitsPerSecond(true, 5, 100, 100));
    }
    [Fact]
    public void RemovingAHostRetainsHistoryCancelsNotificationsAndDoesNotClaimRecovery()
    {
        var store = new IncidentStore(Db);
        store.Sample("vm-90:offline", "example-home", "192.168.2.90", "Offline", "unavailable", 1, .5, 0, 0, 10, 100);
        store.Sample("vm-9:offline", "Sibling", "192.168.2.9", "Offline", "unavailable", 1, .5, 0, 0, 10, 100);
        store.ReconcileMonitoredTabs(["vm-9"], 110);
        Assert.Equal("vm-9:offline", Assert.Single(store.List(true)).Key);
        var retired = Assert.Single(store.List(false), i => i.Key == "vm-90:offline");
        Assert.Equal("removed", retired.Resolution); Assert.Equal(110, retired.ResolvedAt);
        var queued = store.Next(120)!; Assert.Contains("192.168.2.9", queued.Text);
        store.Delivery(queued.Id, 120, 10, null, 0); Assert.Null(store.Next(120));
        store = new IncidentStore(Db); Assert.Equal("removed", Assert.Single(store.List(false), i => i.Key == "vm-90:offline").Resolution);
        store.Sample("vm-90:offline", "example-home", "192.168.2.90", "Offline", "unavailable", 1, .5, 0, 0, 10, 200);
        Assert.Equal(2, store.List(true).Count); // re-adding starts a new incident, not the retired state
    }
    [Fact]
    public void HostRemovalNeverRetiresRouterVpnOrIpConflictIncidents()
    {
        var store = new IncidentStore(Db);
        foreach (var (key, metric) in new[] { ("local:cpu.load", "cpu.load"), ("router:offline", "unavailable"), ("vpn:unavailable", "vpn.unavailable"), ("ip:192.168.2.90", "ip.duplicate") })
            store.Sample(key, "Host", "192.168.2.90", "Problem", metric, 100, 80, 0, 0, 10, 100);
        store.ReconcileMonitoredTabs([], 110); Assert.Equal(4, store.List(true).Count);
    }
    public void Dispose() { SqliteConnection.ClearAllPools(); if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }
}
