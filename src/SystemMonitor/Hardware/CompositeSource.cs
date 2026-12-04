using SystemMonitor.Hardware.Native;
using SystemMonitor.Services;

namespace SystemMonitor.Hardware;

/// Merges several hardware sources into one tree.
/// Native (always available, no admin) fills the gaps of LibreHardwareMonitor:
///   - CPU total/per-core load + clocks when LHM cannot read them
///   - GPU load/temp/clocks/VRAM/fan for NVIDIA via driver
///   - RAM via GlobalMemoryStatusEx
///   - disk activity/rates via PDH
public sealed class CompositeSource : IHardwareSource
{
    private readonly IHardwareSource _primary;
    private readonly IHardwareSource _enricher;

    /// Основной источник датчиков (LHM или набор модулей pawn) — для диагностики в настройках.
    public IHardwareSource Primary => _primary;

    public string Kind => $"{_enricher.Kind}+{_primary.Kind}";
    public bool ElevatedRecommended => _primary.ElevatedRecommended || _enricher.ElevatedRecommended;

    public CompositeSource(IHardwareSource primary, IHardwareSource enricher)
    {
        _primary = primary;
        _enricher = enricher;
    }

    public void Update()
    {
        Try(_primary.Update, "primary");
        Try(_enricher.Update, "enricher");
    }

    private static void Try(Action a, string who)
    {
        try { a(); }
        catch (Exception ex) { AppLog.Error($"composite[{who}] update failed", ex); }
    }

    public IReadOnlyList<HardwareDto> EnumerateTree()
    {
        // копия: дальше Merge* правят узлы, а они принадлежат источнику (он мог отдать их из своего кэша)
        var tree = _primary.EnumerateTree().Select(CloneTree).ToList();
        var native = _enricher.EnumerateTree();
        var cpuSample = (_enricher as WindowsNativeSource)?.LastCpu;

        MergeCpu(tree, native, cpuSample);
        MergeGpu(tree, native);
        MergeMemory(tree, native);
        MergeStorage(tree, native);

        foreach (var n in native)
            if (n.Type != "cpu" && n.Type != "memory" && !n.Type.StartsWith("gpu-") && n.Type != "storage")
                tree.Add(n);

        return tree;
    }

    private static HardwareDto? Find(IReadOnlyList<HardwareDto> tree, string type) =>
        tree.FirstOrDefault(h => h.Type == type);

    /// Глубокая копия узла: Merge* дописывают сенсоры и переименовывают их, а источник вправе отдавать
    /// одни и те же узлы каждый тик — без копии подмешанные значения застывали бы в его кэше.
    internal static HardwareDto CloneTree(HardwareDto h) => new()
    {
        Identifier = h.Identifier,
        Parent = h.Parent,
        Name = h.Name,
        Type = h.Type,
        SubHardware = h.SubHardware.Select(CloneTree).ToList(),
        Sensors = h.Sensors.Select(s => new SensorDto
        {
            Identifier = s.Identifier,
            Parent = s.Parent,
            Name = s.Name,
            Type = s.Type,
            Value = s.Value
        }).ToList(),
        Meta = h.Meta != null ? new Dictionary<string, string>(h.Meta) : null
    };

    private static void MergeCpu(List<HardwareDto> tree, IReadOnlyList<HardwareDto> native, Native.NativeCpu.Sample? cpuSample)
    {
        var lhmCpu = Find(tree, "cpu");
        var nativeCpu = native.FirstOrDefault(h => h.Type == "cpu");
        if (nativeCpu == null) return;

        if (lhmCpu == null)
        {
            tree.Add(nativeCpu);
            return;
        }

        // Re-classify LHM "CPU Core #N" loads into P/E using the native efficiency map.
        var coreMap = cpuSample?.CoreMap;
        if (coreMap is { Count: > 0 } && coreMap.Any(c => c.Eff > 0) && coreMap.Any(c => c.Eff == 0))
        {
            var rx = new System.Text.RegularExpressions.Regex(@"^cpu\s*core\s*#(\d+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            foreach (var s in lhmCpu.Sensors.Where(s => s.Type == "Load"))
            {
                var m = rx.Match(s.Name);
                if (!m.Success) continue;
                int n = int.Parse(m.Groups[1].Value);
                if (n < 1 || n > coreMap.Count) continue;
                var eff = coreMap[n - 1].Eff;
                s.Name = (eff > 0 ? "P-Core #" : "E-Core #") + n;
            }
        }

        // Inject native sensors only for categories where LHM has no live values.
        bool HasValue(string type, System.Text.RegularExpressions.Regex? rx = null) =>
            lhmCpu.Sensors.Any(s => s.Type == type && s.Value != null && (rx == null || rx.IsMatch(s.Name)));

        bool hasPerCore = HasValue("Load", new System.Text.RegularExpressions.Regex(@"core\s*#", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
        bool hasTotal = HasValue("Load", new System.Text.RegularExpressions.Regex(@"total", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
        bool hasClock = HasValue("Clock", new System.Text.RegularExpressions.Regex(@"core", System.Text.RegularExpressions.RegexOptions.IgnoreCase));

        int inject = 0;
        if (!hasPerCore && cpuSample is { CoreLoad.Length: > 0 } && CpuLoadSynthesis.PerCore(cpuSample.CoreMap, cpuSample.CoreLoad) is { Count: > 0 } perCore)
        {
            // Первичный источник (PawnIO-модули) нагрузку не отдаёт. Нативный слой считает её по логическим
            // потокам, а температуры и частоты первичного источника идут по физическим ядрам: собираем нагрузку
            // по ядрам с теми же именами, иначе дашборд сочтёт потоки P-ядер за отдельные ядра.
            foreach (var (name, value) in perCore)
                lhmCpu.Sensors.Add(new SensorDto
                {
                    Identifier = $"/native/inject/load/{inject++}",
                    Parent = lhmCpu.Identifier,
                    Name = name,
                    Type = "Load",
                    Value = value
                });
            hasPerCore = true;
        }
        if (!hasPerCore || !hasTotal)
        {
            foreach (var s in nativeCpu.Sensors.Where(s => s.Type == "Load"))
            {
                bool isTotal = s.Name.Equals("CPU Total", StringComparison.OrdinalIgnoreCase);
                if (isTotal && hasTotal) continue;
                if (!isTotal && hasPerCore) continue;
                lhmCpu.Sensors.Add(new SensorDto
                {
                    Identifier = $"/native/inject/load/{inject++}",
                    Parent = lhmCpu.Identifier,
                    Name = s.Name,
                    Type = s.Type,
                    Value = s.Value
                });
            }
        }
        if (!hasClock)
        {
            foreach (var s in nativeCpu.Sensors.Where(s => s.Type == "Clock"))
                lhmCpu.Sensors.Add(new SensorDto
                {
                    Identifier = $"/native/inject/clock/{inject++}",
                    Parent = lhmCpu.Identifier,
                    Name = s.Name,
                    Type = s.Type,
                    Value = s.Value
                });
        }
    }

    private static void MergeGpu(List<HardwareDto> tree, IReadOnlyList<HardwareDto> native)
    {
        var alreadyMatched = new HashSet<HardwareDto>();
        foreach (var ng in native.Where(h => h.Type.StartsWith("gpu-")))
        {
            var match = tree.FirstOrDefault(l => l.Type.StartsWith("gpu-") && !alreadyMatched.Contains(l) && NamesOverlap(l.Name, ng.Name))
                     ?? tree.FirstOrDefault(l => l.Type == ng.Type && !alreadyMatched.Contains(l));
            if (match == null)
            {
                tree.Add(ng);
                alreadyMatched.Add(ng);
                continue;
            }
            alreadyMatched.Add(match);
            int inj = 0;
            foreach (var s in ng.Sensors)
            {
                bool exists = match.Sensors.Any(e => e.Type == s.Type && NamesEqual(e.Name, s.Name));
                if (exists) continue;
                match.Sensors.Add(new SensorDto
                {
                    Identifier = $"/native/inject/gpu/{inj++}",
                    Parent = match.Identifier,
                    Name = s.Name,
                    Type = s.Type,
                    Value = s.Value
                });
            }
        }
    }

    private static void MergeMemory(List<HardwareDto> tree, IReadOnlyList<HardwareDto> native)
    {
        if (Find(tree, "memory") != null) return;
        var m = native.FirstOrDefault(h => h.Type == "memory");
        if (m != null) tree.Add(m);
    }

    private static void MergeStorage(List<HardwareDto> tree, IReadOnlyList<HardwareDto> native)
    {
        foreach (var ns in native.Where(h => h.Type == "storage"))
        {
            var idx = DiskIndexOf(ns.Identifier);
            var match = idx >= 0
                ? tree.FirstOrDefault(l => l.Type == "storage" && DiskIndexOf(l.Identifier) == idx)
                : null;

            if (match == null)
            {
                tree.Add(ns);
                continue;
            }

            int inj = 0;
            foreach (var s in ns.Sensors)
            {
                bool exists = match.Sensors.Any(e => e.Type == s.Type && e.Name == s.Name);
                if (exists) continue;
                match.Sensors.Add(new SensorDto
                {
                    Identifier = $"/native/inject/pd/{idx}/{inj++}",
                    Parent = match.Identifier,
                    Name = s.Name,
                    Type = s.Type,
                    Value = s.Value
                });
            }
        }
    }

    internal static int DiskIndexOf(string identifier)
    {
        var m = System.Text.RegularExpressions.Regex.Match(identifier, @"(?:hdd|nvme|pd)/(\d+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return m.Success && int.TryParse(m.Groups[1].Value, out var i) ? i : -1;
    }

    private static bool NamesOverlap(string a, string b)
    {
        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
        var ta = Tokenize(a);
        var tb = Tokenize(b);
        int hits = ta.Count(tb.Contains);
        return hits >= 2 || (hits >= 1 && (ta.Count == 1 || tb.Count == 1));
    }

    private static bool NamesEqual(string a, string b) =>
        string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    private static List<string> Tokenize(string s)
    {
        var parts = s.Split(new[] { ' ', '-', '_', '(', ')', '/' }, StringSplitOptions.RemoveEmptyEntries);
        var stop = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "nvidia", "geforce", "rtx", "gtx", "amd", "radeon", "intel", "arc", "gpu", "graphics", "corporation", "inc", "limited", "oc", "edition" };
        return parts.Where(p => p.Length > 2 && !stop.Contains(p) && !p.All(char.IsDigit))
                    .Select(p => p.ToLowerInvariant())
                    .ToList();
    }

    public void Dispose()
    {
        _primary.Dispose();
        _enricher.Dispose();
    }
}


/// <summary>Нагрузка по потокам, названная по физическим ядрам: из нагрузки логических процессоров и карты ядер ОС.</summary>
internal static class CpuLoadSynthesis
{
    /// <param name="coreMap">физические ядра в порядке обхода ОС: маска логических процессоров и класс эффективности</param>
    /// <param name="logicalLoad">нагрузка по логическим процессорам, %</param>
    /// <returns>по датчику на каждый поток ядра, как у LHM (у P-ядра с SMT — два с одним именем; число датчиков = число
    /// потоков, из него дашборд берёт «threads», а потоки одного ядра сворачивает в строку ядра). Имена: у гибридного CPU
    /// «P-Core #n»/«E-Core #n» с нумерацией внутри типа — как у температур и частот модуля Intel, иначе «CPU Core #n»</returns>
    internal static List<(string Name, double Value)> PerCore(IReadOnlyList<(ulong Mask, byte Eff)> coreMap, double[] logicalLoad)
    {
        var result = new List<(string, double)>();
        if (coreMap.Count == 0 || logicalLoad.Length == 0) return result;
        bool hybrid = coreMap.Select(c => c.Eff).Distinct().Count() > 1;
        int p = 0, e = 0, n = 0;
        foreach (var (mask, eff) in coreMap)
        {
            var threads = new List<double>();
            for (var m = mask; m != 0; m &= m - 1)
            {
                int cpu = System.Numerics.BitOperations.TrailingZeroCount(m);
                if (cpu < logicalLoad.Length) threads.Add(Math.Round(logicalLoad[cpu], 1));
            }
            if (threads.Count == 0) continue;
            string name = hybrid ? (eff > 0 ? $"P-Core #{++p}" : $"E-Core #{++e}") : $"CPU Core #{++n}";
            foreach (var load in threads) result.Add((name, load));
        }
        return result;
    }
}
