using System.Text.RegularExpressions;

namespace SystemMonitor.Monitoring;

public sealed class CoreBuckets
{
    public List<FlatSensor> P { get; } = new();
    public List<FlatSensor> E { get; } = new();
    public List<FlatSensor> Generic { get; } = new();
}

/// Universal per-core load classification for hybrid and classic CPUs.
/// Handles "P-Core #1", "P Core 1", "E-Core #2" as well as legacy
/// "CPU Core #1" / "Core #1". Aggregate sensors (averages/max) are ignored.
public static class HybridCpuClassifier
{
    private static readonly Regex CoreNumRx =
        new(@"(\d+)\s*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static bool IsHybrid(CoreBuckets b) => b.P.Count > 0 && b.E.Count > 0;

    public static CoreBuckets Classify(IEnumerable<FlatSensor> loadSensors)
    {
        var buckets = new CoreBuckets();
        foreach (var s in loadSensors)
        {
            if (!s.IsType("Load")) continue;
            if (!CoreNumRx.IsMatch(s.Name)) continue;
            if (SensorQuery.RxAggregate().IsMatch(s.Name)) continue;

            if (SensorQuery.RxPCore().IsMatch(s.Name))
            {
                buckets.P.Add(s);
                continue;
            }
            if (SensorQuery.RxECore().IsMatch(s.Name))
            {
                buckets.E.Add(s);
                continue;
            }

            if (Regex.IsMatch(s.Name, @"^(p|e)?\s*core\b|^cpu\s*core\b|^thread\s*#?\d+$", RegexOptions.IgnoreCase | RegexOptions.Compiled))
                buckets.Generic.Add(s);
        }
        return buckets;
    }

    public static int NaturalCompare(string a, string b)
    {
        if (int.TryParse(CoreNumRx.Match(a).Value, out var na) &&
            int.TryParse(CoreNumRx.Match(b).Value, out var nb))
            return na.CompareTo(nb);
        return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
    }
}
