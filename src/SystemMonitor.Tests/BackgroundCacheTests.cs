using System.Diagnostics;
using SystemMonitor.Hardware.Native;
using Xunit;

namespace SystemMonitor.Tests;

/// Медленный источник (WMI) не должен блокировать поток сбора: значение обновляется в фоне.
public class BackgroundCacheTests
{
    [Fact]
    public void HangingLoaderDoesNotBlockTheFirstCallForever()
    {
        using var gate = new ManualResetEventSlim(false);
        var cache = new BackgroundCache<int>(7, () => { gate.Wait(); return 0; }, TimeSpan.FromMinutes(1), TimeSpan.FromMilliseconds(200));
        try
        {
            var sw = Stopwatch.StartNew();
            var result = cache.Get();
            Assert.Equal(7, result);
            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(3), $"Get() blocked for {sw.Elapsed}");
        }
        finally
        {
            gate.Set();
        }
    }

    [Fact]
    public void ValueAppearsAfterBackgroundLoadFinishes()
    {
        var cache = new BackgroundCache<int>(0, () => 42, TimeSpan.FromMinutes(1), TimeSpan.FromSeconds(2));
        Assert.Equal(42, cache.Get());
    }

    [Fact]
    public void StaleValueIsReturnedWhileRefreshRuns()
    {
        using var gate = new ManualResetEventSlim(false);
        var blocked = false;
        var cache = new BackgroundCache<int>(0, () => { if (blocked) gate.Wait(); return 1; }, TimeSpan.Zero, TimeSpan.FromSeconds(2));
        Assert.Equal(1, cache.Get());
        blocked = true;
        try
        {
            var sw = Stopwatch.StartNew();
            Assert.Equal(1, cache.Get());
            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(1), $"Get() blocked for {sw.Elapsed}");
        }
        finally
        {
            gate.Set();
        }
    }

    [Fact]
    public void FailingLoaderKeepsInitialValueAndDoesNotThrow()
    {
        var cache = new BackgroundCache<int>(99, () => throw new InvalidOperationException("fail"), TimeSpan.FromMinutes(1), TimeSpan.FromSeconds(2));
        Assert.Equal(99, cache.Get());
    }
}
