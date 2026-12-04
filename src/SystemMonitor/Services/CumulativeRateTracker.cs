using System.Collections.Concurrent;

namespace SystemMonitor.Services;

/// Derives per-second rates from monotonically increasing cumulative counters.
public sealed class CumulativeRateTracker
{
    private sealed class State
    {
        public double LastValue;
        public double LastTs;
        public bool HasPrev;
    }

    private readonly ConcurrentDictionary<string, State> _states = new();
    private readonly object _gate = new();

    /// Returns bytes-per-second style rate or null when not yet computable.
    public double? Rate(string key, double cumulativeValue, double nowSeconds, double minIntervalSec = 0.2)
    {
        if (double.IsNaN(cumulativeValue) || double.IsInfinity(cumulativeValue)) return null;
        var st = _states.GetOrAdd(key, _ => new State());
        lock (st)
        {
            if (!st.HasPrev)
            {
                st.LastValue = cumulativeValue;
                st.LastTs = nowSeconds;
                st.HasPrev = true;
                return null;
            }
            var dt = nowSeconds - st.LastTs;
            if (dt < minIntervalSec) return null;
            double delta;
            if (cumulativeValue < st.LastValue)
            {
                delta = 0;
            }
            else
            {
                delta = cumulativeValue - st.LastValue;
            }
            st.LastValue = cumulativeValue;
            st.LastTs = nowSeconds;
            return delta / dt;
        }
    }

    public void Reset(string key)
    {
        var st = _states.GetOrAdd(key, _ => new State());
        lock (st) st.HasPrev = false;
    }
}
