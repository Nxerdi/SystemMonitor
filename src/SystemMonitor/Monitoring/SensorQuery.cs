using System.Text.RegularExpressions;

namespace SystemMonitor.Monitoring;

/// Name+type aware sensor matching helpers.
/// Never match by name alone: identical names exist across sensor types
/// ("GPU Core" as Temperature / Load / Clock).
public static partial class SensorQuery
{
    [GeneratedRegex(@"package", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    internal static partial Regex RxPackage();

    [GeneratedRegex(@"^cpu\s*total$|^total$|^cpu$", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    internal static partial Regex RxTotalLoad();

    [GeneratedRegex(@"hot\s*spot|junction", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    internal static partial Regex RxHotspot();

    [GeneratedRegex(@"^(gpu\s*)?core$|^gpu\s*core\b|d3d|^core\s*\d*$", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    internal static partial Regex RxGpuCoreUsage();

    [GeneratedRegex(@"memory", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    internal static partial Regex RxMemory();

    [GeneratedRegex(@"vcore|^cpu\s*v|^cpu\s*core\b|vid", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    internal static partial Regex RxVcore();

    [GeneratedRegex(@"remaining\s*life|life|health|wear", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    internal static partial Regex RxLife();

    [GeneratedRegex(@"read\s*activity", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    internal static partial Regex RxReadActivity();

    [GeneratedRegex(@"write\s*activity", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    internal static partial Regex RxWriteActivity();

    [GeneratedRegex(@"data\s*read|^read$", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    internal static partial Regex RxDataRead();

    [GeneratedRegex(@"data\s*written|^written$", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    internal static partial Regex RxDataWritten();

    [GeneratedRegex(@"^bus\s*speed$|^bclk$", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    internal static partial Regex RxBus();

    [GeneratedRegex(@"^core\s*#?\s*\d+$|^cpu\s*core\s*#?\s*\d+$|^[pe][\s._-]?cores?\s*#?\s*\d+$", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    internal static partial Regex RxCoreClock();

    [GeneratedRegex(@"\bp[\s._-]?cores?\b", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    internal static partial Regex RxPCore();

    [GeneratedRegex(@"\be[\s._-]?cores?\b", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    internal static partial Regex RxECore();

    [GeneratedRegex(@"average|avg|max|min|total", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    internal static partial Regex RxAggregate();

    [GeneratedRegex(@"^cpu(\s|$)|cpu\s*(temp|package)|peci", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    internal static partial Regex RxSuperIoCpuTemp();

    // \bwds\d — SSD-серии WD (например WDC WDS120G2G0A) не пишут "ssd" в модели,
    // а без этого паттерна проваливались в общую эвристику \bwd[c]?\b и уходили в HDD:
    // и у SSD-, и у HDD-серии WD имя начинается с "WD", отличает буква S сразу после WD.
    [GeneratedRegex(@"nvme|ssd|\bwds\d", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    internal static partial Regex RxSsdName();

    public static bool Is(this FlatSensor s, string sensorType, Regex rx) =>
        s.Type.Equals(sensorType, StringComparison.OrdinalIgnoreCase) && rx.IsMatch(s.Name);

    public static bool IsType(this FlatSensor s, string sensorType) =>
        s.Type.Equals(sensorType, StringComparison.OrdinalIgnoreCase);

    public static bool OnCpuHardware(this FlatSensor s) => s.Root.Type == "cpu";
    public static bool OnMotherboard(this FlatSensor s) => s.Root.Type is "motherboard" or "superio";
}
