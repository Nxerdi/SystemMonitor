using SystemMonitor.Services;
using Xunit;

namespace SystemMonitor.Tests;

public class FpsTests
{
    // GetSnapshot теперь копирует сырые метки под локом и считает агрегаты
    // (сортировку/усреднение) отдельно, статическим FpsWindow.Compute — так
    // тяжёлый подсчёт по тысячам сэмплов не держит ETW-поток под _gate. Тесты
    // дергают тот же путь через этот маленький хелпер.
    private static FpsProcessStat? Snapshot(FpsWindow window, int pid, string name, double now)
    {
        var (stamps, last) = window.RawSnapshot();
        return FpsWindow.Compute(stamps, pid, name, now, last);
    }

    [Fact]
    public void RegularFramesHaveCorrectRateAndIntervals()
    {
        var window = new FpsWindow();
        for (var i = 0; i <= 120; i++) window.Add(i * 1000.0 / 60);
        var stat = Snapshot(window, 1, "dota2", 2000)!;
        Assert.Equal(60, stat.Fps);
        Assert.Equal(16.67, stat.FrametimeMs);
        Assert.Equal(60, stat.Low1PctFps);
        Assert.Null(stat.Low01PctFps);
        Assert.All(stat.FrameTimes, p => Assert.InRange(p.DurationMs, 16.66, 16.68));
    }

    [Fact]
    public void StoppedProcessDoesNotKeepItsLastFps()
    {
        var window = new FpsWindow();
        for (var i = 0; i <= 100; i++) window.Add(i * 10);
        Assert.NotNull(Snapshot(window, 1, "game", 1000));
        Assert.Null(Snapshot(window, 1, "game", 2000));
    }

    [Fact]
    public void DuplicateAndInvalidTimestampsCannotProduceInfinity()
    {
        var window = new FpsWindow();
        foreach (var stamp in new[] { 0d, 10, 10, 5, double.NaN, double.PositiveInfinity, 20 }) window.Add(stamp);
        var stat = Snapshot(window, 1, "game", 20)!;
        Assert.Equal(100, stat.Fps);
        Assert.Equal(2, stat.SampleCount);
    }

    [Fact]
    public void LowsAverageSlowestIntervalsRatherThanSinglePercentile()
    {
        var window = new FpsWindow();
        var t = 0d;
        window.Add(t);
        for (var i = 0; i < 1000; i++) { t += i == 0 ? 100 : 10; window.Add(t); }
        var stat = Snapshot(window, 1, "game", t)!;
        Assert.Equal(100, stat.Fps);
        Assert.Equal(52.6, stat.Low1PctFps); // worst 10: (100 + 9*10)/10 = 19ms
        Assert.Equal(10, stat.Low01PctFps);
        for (var i = 0; i < 3100; i++) { t += 10; window.Add(t); }
        Assert.Equal(100, Snapshot(window, 1, "game", t)!.Low01PctFps);
    }

    [Fact]
    public void IndependentSwapChainsAreNotSummed()
    {
        var a = new FpsWindow();
        var b = new FpsWindow();
        for (var i = 0; i <= 60; i++) { a.Add(i * 1000.0 / 60); b.Add(i * 1000.0 / 60 + 5); }
        Assert.Equal(60, Snapshot(a, 1, "game", 1005)!.Fps);
        Assert.Equal(60, Snapshot(b, 1, "game", 1005)!.Fps);
    }
}
