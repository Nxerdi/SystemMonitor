using SystemMonitor.Services;

namespace SystemMonitor.Hardware.Native;

/// <summary>
/// Значение, которое обновляется в фоне (stale-while-revalidate): медленный источник вроде WMI
/// никогда не блокирует вызывающего, а тот получает последнее известное значение.
/// Первый вызов ждёт загрузку не дольше <c>coldWait</c>, чтобы не показать пустые данные на старте.
/// </summary>
internal sealed class BackgroundCache<T>
{
    private readonly object _gate = new();
    private readonly Func<T> _load;
    private readonly TimeSpan _ttl;
    private readonly TimeSpan _coldWait;
    private T _value;
    private DateTime _at = DateTime.MinValue;
    private Task? _inflight;

    public BackgroundCache(T initial, Func<T> load, TimeSpan ttl, TimeSpan coldWait)
    {
        _value = initial;
        _load = load;
        _ttl = ttl;
        _coldWait = coldWait;
    }

    public T Get()
    {
        Task? firstLoad = null;
        lock (_gate)
        {
            if (DateTime.UtcNow - _at > _ttl && (_inflight == null || _inflight.IsCompleted))
            {
                _inflight = Task.Run(Refresh);
                if (_at == DateTime.MinValue) firstLoad = _inflight;
            }
        }
        if (firstLoad != null)
        {
            try { firstLoad.Wait(_coldWait); } catch { }
        }
        lock (_gate) return _value;
    }

    private void Refresh()
    {
        try
        {
            var v = _load();
            lock (_gate)
            {
                _value = v;
                _at = DateTime.UtcNow;
            }
        }
        catch (Exception ex)
        {
            // старое значение остаётся, повторная попытка — не раньше следующего ttl, чтобы не долбить WMI каждый тик
            AppLog.Debug($"background refresh failed: {ex.Message}");
            lock (_gate) _at = DateTime.UtcNow;
        }
    }
}
