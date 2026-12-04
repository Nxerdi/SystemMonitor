using SystemMonitor.Monitoring;
using Xunit;

namespace SystemMonitor.Tests;

public class RingBufferTests
{
    [Fact]
    public void Count_NeverExceedsCapacity()
    {
        var rb = new RingBuffer<int>(5);
        for (int i = 0; i < 100; i++) rb.Add(i);
        Assert.Equal(5, rb.Count);
        Assert.Equal(5, rb.Capacity);
    }

    [Fact]
    public void Order_IsOldestFirst_AndOverwritesOldest()
    {
        var rb = new RingBuffer<int>(3);
        rb.Add(1); rb.Add(2); rb.Add(3);
        Assert.Equal(new[] { 1, 2, 3 }, rb.ToArray());

        rb.Add(4);
        Assert.Equal(new[] { 2, 3, 4 }, rb.ToArray());
    }

    [Fact]
    public async Task Concurrent_Adds_StayBounded()
    {
        var rb = new RingBuffer<long>(64);
        var tasks = Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
        {
            for (int i = 0; i < 5000; i++) rb.Add(i);
        }));
        await Task.WhenAll(tasks);
        Assert.True(rb.Count <= 64);
        Assert.Equal(64, rb.Count);
    }
}

public class HistoryStoreTests
{
    private static SystemMonitor.Configuration.AppConfig Cfg(int minutes = 60, int maxPts = 7200, int refreshMs = 1000) =>
        new()
        {
            History = new() { DurationMinutes = minutes, MaxPointsPerMetric = maxPts },
            Collector = new() { RefreshIntervalMs = refreshMs }
        };

    [Fact]
    public void AppendSnapshot_PopulatesExpectedKeys()
    {
        var store = new HistoryStore(Cfg());
        var snap = new SystemMonitor.Models.SystemSnapshot
        {
            Timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            Cpu = new() { Temperature = 55, Load = 30, PCoreLoad = 40, ECoreLoad = 20 },
            Gpus = { new() { Index = 0, Temperature = 50, Load = 10 } },
            Memory = new() { Load = 60 },
            Storage = { new() { Id = "-hdd-0", Temperature = 41 } }
        };
        store.AppendSnapshot(snap);

        Assert.Contains("cpu.temperature", store.Keys);
        Assert.Contains("cpu.load", store.Keys);
        Assert.Contains("cpu.p_core_load", store.Keys);
        Assert.Contains("cpu.e_core_load", store.Keys);
        Assert.Contains("gpu0.temperature", store.Keys);
        Assert.Contains("memory.load", store.Keys);
        Assert.Contains("storage.-hdd-0.temperature", store.Keys);
    }

    [Fact]
    public void Window_TrimsOldPoints()
    {
        var cfg = Cfg(minutes: 1);
        var store = new HistoryStore(cfg);
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        store.Append("cpu.load", now - 3600, 10);
        store.Append("cpu.load", now - 10, 20);
        store.Append("cpu.load", now, 30);

        var series = store.GetSeries("cpu.load", 1);
        Assert.NotNull(series);
        var points = series!.Value.points;
        Assert.Equal(2, points.Length);
        Assert.Equal(20, points[0].Value);
        Assert.Equal(30, points[^1].Value);
    }

    [Fact]
    public void Bounded_UnderMassiveAppends()
    {
        var cfg = Cfg(minutes: 60, maxPts: 7200, refreshMs: 1000);
        var store = new HistoryStore(cfg);
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        for (int i = 0; i < 20000; i++)
            store.Append("cpu.load", now + i, i);

        var series = store.GetSeries("cpu.load", 60)!;
        Assert.True(series.Value.points.Length <= 7200 + 16,
            $"history grew unbounded: {series.Value.points.Length}");
    }

    [Fact]
    public void StorageKeySuffix_SanitizesIdentifier()
    {
        Assert.Equal("-hdd-0", HistoryStore.StorageKeySuffix("/hdd/0"));
        Assert.Equal("-cpu-0", HistoryStore.StorageKeySuffix("\\CPU\\0".Replace('\\', '/')));
    }
}
