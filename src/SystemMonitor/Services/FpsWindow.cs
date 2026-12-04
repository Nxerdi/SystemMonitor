namespace SystemMonitor.Services;

public sealed record FrameTimeSample(double TimestampMs, double DurationMs);

/// Bounded monotonic Present intervals: current FPS over 1s, lows over 30s.
internal sealed class FpsWindow
{
    private readonly Queue<double> _stamps = new();
    internal double Last { get; private set; } = double.NegativeInfinity;

    internal void Add(double stamp)
    {
        if (!double.IsFinite(stamp) || stamp <= Last) return;
        _stamps.Enqueue(stamp);
        Last = stamp;
        while (_stamps.Count > 1 && (_stamps.Peek() < stamp - 30_000 || _stamps.Count > 120_000))
            _stamps.Dequeue();
    }

    /// <summary>
    /// Сырая копия под локом вызывающего — быстро (просто копия массива), без
    /// сортировки/усреднения. Агрегация (<see cref="Compute"/>) считается уже вне
    /// лока: иначе ETW-поток (десятки-сотни Present/с во время игры) блокируется
    /// на всё время тяжёлого подсчёта по ВСЕМ swap chain разом, а не на копию.
    /// </summary>
    internal (double[] Stamps, double Last) RawSnapshot() => (_stamps.ToArray(), Last);

    internal static FpsProcessStat? Compute(double[] stamps, int pid, string name, double now, double last)
    {
        if (now - last >= 1000) return null;
        var recent = new List<FrameTimeSample>();
        var history = new List<FrameTimeSample>();
        var intervals = new List<double>();
        for (var i = 1; i < stamps.Length; i++)
        {
            if (stamps[i - 1] < now - 30_000) continue;
            var dt = stamps[i] - stamps[i - 1];
            intervals.Add(dt);
            // Overlap polling windows so network/request latency does not drop frames.
            if (stamps[i] >= now - 2000) history.Add(new(stamps[i], dt));
            if (stamps[i] >= now - 1000) recent.Add(new(stamps[i], dt));
        }
        if (recent.Count < 2) return null;
        var avg = recent.Average(s => s.DurationMs);
        intervals.Sort((a, b) => b.CompareTo(a));
        double? Low(int fraction) => intervals.Count < fraction ? null
            : Math.Round(1000 / intervals.Take((int)Math.Ceiling(intervals.Count / (double)fraction)).Average(), 1);
        return new(pid, name, Math.Round(1000 / avg, 1), Math.Round(avg, 2),
            Low(100), Low(1000), recent.Count, history.ToArray());
    }
}
