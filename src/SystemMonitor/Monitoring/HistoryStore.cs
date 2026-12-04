using System.Collections.Concurrent;
using System.Text;
using SystemMonitor.Configuration;
using SystemMonitor.Models;

namespace SystemMonitor.Monitoring;

public sealed class HistoryPoint
{
    public long Ts { get; set; }
    public double? Value { get; set; }

    public HistoryPoint() { }
    public HistoryPoint(long ts, double? value) { Ts = ts; Value = value; }
}

/// Fixed-capacity ring buffer, thread-safe, never grows beyond capacity.
public sealed class RingBuffer<T>
{
    private readonly T[] _items;
    private readonly object _gate = new();
    private int _head;
    private int _count;

    public RingBuffer(int capacity)
    {
        if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity));
        _items = new T[capacity];
    }

    public int Capacity => _items.Length;
    public int Count { get { lock (_gate) return _count; } }

    public void Add(T item)
    {
        lock (_gate)
        {
            _items[_head] = item;
            _head = (_head + 1) % _items.Length;
            if (_count < _items.Length) _count++;
        }
    }

    /// Snapshot oldest-first.
    public T[] ToArray()
    {
        lock (_gate)
        {
            var arr = new T[_count];
            var start = (_head - _count + _items.Length) % _items.Length;
            for (int i = 0; i < _count; i++)
                arr[i] = _items[(start + i) % _items.Length];
            return arr;
        }
    }
}

public sealed class MetricHistory
{
    private readonly object _gate = new();
    private RingBuffer<HistoryPoint> _buffer;
    private readonly Func<int> _capacityProvider;
    private readonly Func<int> _durationMinutesProvider;

    public string Key { get; }
    public string Unit { get; }

    public MetricHistory(string key, string unit, Func<int> capacityProvider, Func<int> durationMinutesProvider)
    {
        Key = key;
        Unit = unit;
        _capacityProvider = capacityProvider;
        _durationMinutesProvider = durationMinutesProvider;
        _buffer = new RingBuffer<HistoryPoint>(Math.Max(8, capacityProvider()));
    }

    public void Append(long ts, double? value)
    {
        lock (_gate)
        {
            if (_buffer.Capacity != Math.Max(8, _capacityProvider()))
                _buffer = new RingBuffer<HistoryPoint>(Math.Max(8, _capacityProvider()));
            _buffer.Add(new HistoryPoint(ts, value));
        }
    }

    /// Points within the last N minutes, oldest-first.
    public HistoryPoint[] Window()
    {
        var cutoff = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - (long)_durationMinutesProvider() * 60;
        return Window(cutoff);
    }

    public HistoryPoint[] Window(long cutoffTs)
    {
        var all = _buffer.ToArray();
        int from = 0;
        while (from < all.Length && all[from].Ts < cutoffTs) from++;
        if (from == 0) return all;
        var dst = new HistoryPoint[all.Length - from];
        Array.Copy(all, from, dst, 0, dst.Length);
        return dst;
    }
}

public sealed class HistoryStore
{
    private readonly ConcurrentDictionary<string, MetricHistory> _metrics = new();
    private readonly AppConfig _config;
    private long _lastAppendTs;

    public HistoryStore(AppConfig config) => _config = config;

    private int Capacity => Math.Min(
        _config.History.MaxPointsPerMetric,
        Math.Max(60, (int)Math.Ceiling(_config.History.DurationMinutes * 60.0 * 1000 / _config.Collector.RefreshIntervalMs)) + 16);

    private int DurationMin => _config.History.DurationMinutes;

    public IEnumerable<string> Keys => _metrics.Keys;

    private MetricHistory GetOrCreate(string key)
    {
        return _metrics.GetOrAdd(key, k => new MetricHistory(k, Units.ForMetricKey(k), () => Capacity, () => DurationMin));
    }

    public void Append(string key, long ts, double? value) => GetOrCreate(key).Append(ts, value);

    public void AppendSnapshot(SystemSnapshot snap)
    {
        if (snap.Timestamp <= 0) return;
        Interlocked.Exchange(ref _lastAppendTs, snap.Timestamp);

        // набор ключей — общий с алертами и каталогом метрик, см. MetricKeys
        foreach (var (key, value) in MetricKeys.Flatten(snap))
            Append(key, snap.Timestamp, value);
    }

    /// key -> points trimmed to durationMinutes
    public Dictionary<string, HistoryPoint[]> SnapshotWindow(IEnumerable<string>? keys = null)
    {
        var cutoff = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - DurationMin * 60L;
        var result = new Dictionary<string, HistoryPoint[]>();
        foreach (var (key, hist) in _metrics)
        {
            if (keys != null && !keys.Contains(key)) continue;
            result[key] = hist.Window(cutoff);
        }
        return result;
    }

    public (string key, string unit, HistoryPoint[] points)? GetSeries(string key, int minutes)
    {
        if (!_metrics.TryGetValue(key, out var h)) return null;
        var cutoff = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - Math.Clamp(minutes, 1, DurationMin) * 60L;
        return (key, h.Unit, h.Window(cutoff));
    }

    /// Storage ids are long identifiers; keep metric keys compact & stable.
    public static string StorageKeySuffix(string hardwareId) => StorageIds.Key(hardwareId);

    /// Идентификатор железа → безопасный кусок ключа метрики/URL.
    public static string KeySuffix(string hardwareId)
    {
        var sb = new StringBuilder(hardwareId.Length);
        foreach (var ch in hardwareId.ToLowerInvariant())
            sb.Append(char.IsLetterOrDigit(ch) ? ch : '-');
        return sb.ToString();
    }
}
