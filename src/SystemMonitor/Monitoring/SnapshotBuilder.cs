using System.Text.RegularExpressions;
using SystemMonitor.Hardware;
using SystemMonitor.Models;
using SystemMonitor.Services;

namespace SystemMonitor.Monitoring;

public sealed class SnapshotBuilder
{
    private static readonly Regex CoreNumberRx = new(@"(\d+)\s*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex CoreIndexRx = new(@"cores?\s*#?\s*(\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex CoreMaxRx = new(@"^core\s*max$|tctl|tdie", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex GpuCoreExactRx = new(@"^(gpu[\s_]*)?core$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex UsedRx = new(@"used", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex AvailableRx = new(@"available|free", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex GpuPowerRx = new(@"package|^gpu\s*power|^power$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex ReadRateRx = new(@"read\s*rate|^read$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex WriteRateRx = new(@"write\s*rate|^write$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex AnyRx = new(@"^", RegexOptions.Compiled);
    private static readonly Regex ActivityFallbackRx = new(@"activity", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex UploadRx = new(@"upload\s*speed|^upload$|^tx$|sent", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex DownloadRx = new(@"download\s*speed|^download$|^rx$|received", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex UploadedRx = new(@"data\s*upload|uploaded|bytes\s*sent", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex DownloadedRx = new(@"data\s*download|downloaded|bytes\s*received", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex UtilizationRx = new(@"utilization|^network$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly CumulativeRateTracker _rates = new();
    private readonly bool _local;

    /// <param name="local">true только для вкладки этой машины: разрешает запрос
    /// локальных системных источников (тип носителя через MSFT_PhysicalDisk).
    /// Для remote-вкладок такие данные относились бы к чужому железу.</param>
    public SnapshotBuilder(bool local = false) => _local = local;

    public SystemSnapshot Build(IReadOnlyList<HardwareDto> tree, string source, bool elevated, long timestampSec)
    {
        var flat = TreeScanner.Scan(tree);
        var snap = new SystemSnapshot { Timestamp = timestampSec, Source = source, Elevated = elevated };
        Try(() => snap.Cpu = BuildCpu(flat), "cpu");
        Try(() => BuildGpus(flat, tree, snap), "gpu");
        Try(() => snap.Memory = BuildMemory(flat), "memory");
        Try(() => snap.Storage = BuildStorage(flat, tree, timestampSec), "storage");
        Try(() => snap.Network = BuildNetwork(flat, tree), "network");
        Try(() => snap.Fans = BuildFans(flat), "fans");
        return snap;
    }

    private static IEnumerable<HardwareDto> AllHardware(IReadOnlyList<HardwareDto> tree)
    {
        foreach (var hw in tree)
        {
            yield return hw;
            foreach (var sub in SubTree(hw.SubHardware)) yield return sub;
        }
    }

    private static IEnumerable<HardwareDto> SubTree(IEnumerable<HardwareDto> list)
    {
        foreach (var hw in list)
        {
            yield return hw;
            foreach (var sub in SubTree(hw.SubHardware)) yield return sub;
        }
    }

    private static void Try(Action action, string section)
    {
        try { action(); }
        catch (Exception ex) { AppLog.Error($"snapshot section '{section}' failed (section skipped)", ex); }
    }

    // ---------------- CPU ----------------

    private CpuSnapshot BuildCpu(IReadOnlyList<FlatSensor> flat)
    {
        var cpu = new CpuSnapshot();
        var cpuSensors = flat.Where(s => s.OnCpuHardware()).ToList();
        var mbSensors = flat.Where(s => s.OnMotherboard()).ToList();

        cpu.Name = cpuSensors.FirstOrDefault()?.Root.Name ?? "";

        var buckets = HybridCpuClassifier.Classify(cpuSensors);

        double? Avg(IEnumerable<FlatSensor> xs)
        {
            var vals = xs.Select(x => x.Value).Where(v => v.HasValue).Select(v => v!.Value).ToList();
            return vals.Count == 0 ? null : vals.Average();
        }

        cpu.Load =
            cpuSensors.FirstOrDefault(s => s.Is("Load", SensorQuery.RxTotalLoad()))?.Value ??
            mbSensors.FirstOrDefault(s => s.Is("Load", new Regex(@"^cpu$", RegexOptions.IgnoreCase)))?.Value ??
            Avg(buckets.P.Concat(buckets.E).Concat(buckets.Generic));

        cpu.PCount = DistinctCoreCount(buckets.P);
        cpu.ECount = DistinctCoreCount(buckets.E);
        cpu.PCoreLoad = Avg(buckets.P);
        cpu.ECoreLoad = Avg(buckets.E);
        cpu.Threads = buckets.P.Count + buckets.E.Count + buckets.Generic.Count;

        cpu.Temperature =
            cpuSensors.FirstOrDefault(s => s.Is("Temperature", SensorQuery.RxPackage()))?.Value ??
            cpuSensors.FirstOrDefault(s => s.Is("Temperature", CoreMaxRx))?.Value ??
            mbSensors.FirstOrDefault(s => s.Is("Temperature", SensorQuery.RxSuperIoCpuTemp()))?.Value ??
            MaxCoreTemp(cpuSensors);

        cpu.Voltage =
            cpuSensors.FirstOrDefault(s => s.Is("Voltage", SensorQuery.RxVcore()))?.Value ??
            cpuSensors.FirstOrDefault(s => s.IsType("Voltage"))?.Value ??
            mbSensors.FirstOrDefault(s => s.Is("Voltage", SensorQuery.RxVcore()))?.Value;

        var coreClocks = cpuSensors.Where(s => s.Is("Clock", SensorQuery.RxCoreClock()) &&
                                               !SensorQuery.RxAggregate().IsMatch(s.Name)).ToList();
        var clockVals = coreClocks.Select(s => s.Value).Where(v => v.HasValue).Select(v => v!.Value).ToList();
        if (clockVals.Count > 0)
        {
            cpu.Clock = Math.Round(clockVals.Average(), 0);
            cpu.ClockMax = clockVals.Max();
        }

        cpu.Power =
            cpuSensors.FirstOrDefault(s => s.Is("Power", SensorQuery.RxPackage()))?.Value ??
            mbSensors.FirstOrDefault(s => s.Is("Power", SensorQuery.RxPackage()))?.Value ??
            cpuSensors.FirstOrDefault(s => s.IsType("Power"))?.Value ??
            mbSensors.FirstOrDefault(s => s.Is("Power", new Regex(@"^cpu\b.*(power|watt)", RegexOptions.IgnoreCase)))?.Value;

        cpu.PerCore = BuildPerCore(buckets, cpuSensors);
        return cpu;
    }

    /// <summary>
    /// Номер ЯДРА из имени сенсора. LHM на многопоточных CPU называет сенсоры
    /// «CPU Core #3 Thread #2», и последнее число в имени — номер потока, а не ядра.
    /// Брать его нельзя: все ядра схлопывались в номера потоков, и вместо шести
    /// ядер i5-12400F дашборд показывал два. Сначала ищем число после «Core»,
    /// и только если его нет — последнее число в имени («Thread #5», «Core 7»).
    /// </summary>
    private static int? CoreNumber(string name)
    {
        var m = CoreIndexRx.Match(name);
        if (m.Success && int.TryParse(m.Groups[1].Value, out var core)) return core;
        m = CoreNumberRx.Match(name);
        return m.Success && int.TryParse(m.Groups[1].Value, out var tail) ? tail : null;
    }

    private static int? DistinctCoreCount(List<FlatSensor> bucket)
    {
        if (bucket.Count == 0) return null;
        var nums = new HashSet<int>();
        foreach (var s in bucket)
            if (CoreNumber(s.Name) is { } n) nums.Add(n);
        return nums.Count > 0 ? nums.Count : null;
    }

    private static double? MaxCoreTemp(List<FlatSensor> cpuSensors)
    {
        var coreTemps = cpuSensors
            .Where(s => s.Is("Temperature", new Regex(@"^core(\s*#?\s*\d+)?$", RegexOptions.IgnoreCase)))
            .Where(s => s.Value.HasValue)
            .Select(s => s.Value!.Value)
            .ToList();
        return coreTemps.Count >= 3 ? coreTemps.Max() : null;
    }

    private static List<PerCoreInfo> BuildPerCore(CoreBuckets buckets, List<FlatSensor> cpuSensors)
    {
        var cores = new Dictionary<(string kind, int num), PerCoreInfo>();

        void Ensure(string kind, int num, string name)
        {
            var k = (kind, num);
            if (!cores.ContainsKey(k))
                cores[k] = new PerCoreInfo { Name = name, CoreType = kind };
        }

        foreach (var s in buckets.P.Concat<FlatSensor>(buckets.E).Concat(buckets.Generic))
        {
            if (CoreNumber(s.Name) is not { } num) continue;
            var kind = buckets.P.Contains(s) ? "p" : buckets.E.Contains(s) ? "e" : "generic";
            Ensure(kind, num, NormalizeCoreName(kind, num, s.Name));
            var info = cores[(kind, num)];
            // потоки одного ядра сливаются в него: показываем более нагруженный
            if (s.Value != null)
                info.Load = info.Load == null ? s.Value : Math.Max(info.Load.Value, s.Value.Value);
        }

        foreach (var c in cpuSensors.Where(s => s.Is("Clock", SensorQuery.RxCoreClock()) && !SensorQuery.RxAggregate().IsMatch(s.Name)))
        {
            if (CoreNumber(c.Name) is not { } num) continue;
            var kind = SensorQuery.RxPCore().IsMatch(c.Name) ? "p"
                     : SensorQuery.RxECore().IsMatch(c.Name) ? "e"
                     : "generic";
            if (cores.TryGetValue((kind, num), out var info))
            {
                info.Clock = c.Value;
            }
            else
            {
                var alt = cores.FirstOrDefault(kv => kv.Key.num == num && kv.Value.Clock == null).Value;
                if (alt != null) alt.Clock = c.Value;
            }
        }

        return cores.Values
            .OrderBy(c => Array.IndexOf(new[] { "p", "e", "generic" }, c.CoreType))
            .ThenBy(c => CoreNumber(c.Name) ?? 0)
            .ToList();
    }

    private static string NormalizeCoreName(string kind, int num, string raw) => kind switch
    {
        "p" => $"P-Core #{num}",
        "e" => $"E-Core #{num}",
        _ => $"Core #{num}"
    };

    // ---------------- GPU ----------------

    private static void BuildGpus(IReadOnlyList<FlatSensor> flat, IReadOnlyList<HardwareDto> tree, SystemSnapshot snap)
    {
        var gpuRoots = AllHardware(tree)
            .Where(r => r.Type.StartsWith("gpu-", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(r => !r.Type.EndsWith("-intel"))
            .ThenBy(r => r.Identifier, StringComparer.OrdinalIgnoreCase)
            .ToList();

        int idx = 0;
        foreach (var root in gpuRoots)
        {
            var sensors = flat.Where(s => ReferenceEquals(s.Root, root)).ToList();

            FlatSensor? F(string type, params Regex[] rxs)
            {
                foreach (var rx in rxs)
                {
                    var hit = sensors.FirstOrDefault(s => s.Is(type, rx));
                    if (hit != null) return hit;
                }
                return null;
            }

            var g = new GpuSnapshot
            {
                Index = idx++,
                Id = HistoryStore.StorageKeySuffix(root.Identifier),
                Name = root.Name,
                Vendor = root.Type switch
                {
                    "gpu-nvidia" => "NVIDIA",
                    "gpu-amd" => "AMD",
                    "gpu-intel" => "Intel",
                    _ => ""
                },
                Discrete = !root.Type.EndsWith("-intel"),
                Temperature = (F("Temperature", GpuCoreExactRx) ?? F("Temperature", AnyRx))?.Value,
                Hotspot = F("Temperature", SensorQuery.RxHotspot())?.Value,
                Load = (F("Load", GpuCoreExactRx) ?? F("Load", SensorQuery.RxGpuCoreUsage()))?.Value,
                MemoryLoad = F("Load", SensorQuery.RxMemory())?.Value,
                CoreClock = F("Clock", GpuCoreExactRx)?.Value,
                MemoryClock = F("Clock", SensorQuery.RxMemory())?.Value,
                Power = (F("Power", GpuPowerRx) ?? F("Power", AnyRx))?.Value,
                FanRpm = sensors.FirstOrDefault(s => s.IsType("Fan"))?.Value
            };

            var used = sensors.FirstOrDefault(s =>
                (s.IsType("Data") || s.IsType("SmallData")) && SensorQuery.RxMemory().IsMatch(s.Name) && UsedRx.IsMatch(s.Name));
            var total = sensors.FirstOrDefault(s =>
                (s.IsType("Data") || s.IsType("SmallData")) && SensorQuery.RxMemory().IsMatch(s.Name) && new Regex(@"total", RegexOptions.IgnoreCase).IsMatch(s.Name));

            if (used != null) g.MemoryUsedGb = ToGb(used);
            if (total != null) g.MemoryTotalGb = ToGb(total);

            snap.Gpus.Add(g);
        }
        snap.Gpu = snap.Gpus.OrderByDescending(g => g.Discrete).FirstOrDefault();
    }

    private static double? ToGb(FlatSensor s)
    {
        if (s.Value == null) return null;
        var v = s.Value.Value;
        if (s.Type == "SmallData") v /= 1024.0;
        return Math.Round(v, 2);
    }

    // ---------------- Memory ----------------

    private MemorySnapshot BuildMemory(IReadOnlyList<FlatSensor> flat)
    {
        // «Virtual Memory» у LHM (файл подкачки + RAM) идёт в дереве раньше «Total Memory» (физическая RAM):
        // без этого фильтра FirstOrDefault брал её цифры (24,9 из 47,8 ГБ вместо 19,5 из 31,8 ГБ физических).
        var memSensors = flat.Where(s => s.Root.Type == "memory" &&
                                         !s.Root.Name.Contains("Virtual", StringComparison.OrdinalIgnoreCase)).ToList();
        var mem = new MemorySnapshot();

        if (memSensors.Count > 0)
        {
            mem.Load = memSensors.FirstOrDefault(s => s.Is("Load", SensorQuery.RxMemory()))?.Value;
            var used = memSensors.FirstOrDefault(s => s.IsType("Data") && UsedRx.IsMatch(s.Name))?.Value;
            var avail = memSensors.FirstOrDefault(s => s.IsType("Data") && AvailableRx.IsMatch(s.Name))?.Value;
            mem.UsedGb = Round2(used);
            mem.AvailableGb = Round2(avail);
            if (used.HasValue && avail.HasValue) mem.TotalGb = Round2(used.Value + avail.Value);
            if (mem.Load == null && mem.TotalGb > 0 && mem.UsedGb != null)
                mem.Load = Math.Round(mem.UsedGb.Value / mem.TotalGb!.Value * 100, 1);
        }
        else if (_local)
        {
            // только для этой машины: у remote-вкладки нативный замер описывал бы чужой ПК
            var native = NativeMemory.Read();
            if (native != null)
            {
                var (load, totalB, availB) = native.Value;
                mem.Load = load;
                mem.TotalGb = Round2(totalB / 1073741824.0);
                mem.AvailableGb = Round2(availB / 1073741824.0);
                mem.UsedGb = Round2((totalB - availB) / 1073741824.0);
            }
        }
        return mem;
    }

    private static double? Round2(double? v) => v == null ? null : Math.Round(v.Value, 2);

    // ---------------- Storage ----------------

    private List<StorageSnapshot> BuildStorage(IReadOnlyList<FlatSensor> flat, IReadOnlyList<HardwareDto> tree, long ts)
    {
        var result = new List<StorageSnapshot>();
        var roots = AllHardware(tree).Where(r => r.Type == "storage").ToList();

        foreach (var root in roots)
        {
            var sensors = flat.Where(s => ReferenceEquals(s.Root, root)).ToList();
            var id = HistoryStore.StorageKeySuffix(root.Identifier);
            var st = new StorageSnapshot
            {
                Id = id,
                Model = root.Name,
                Media = ResolveMedia(root),
                Temperature = sensors.FirstOrDefault(s => s.IsType("Temperature"))?.Value,
                HealthPct = sensors.FirstOrDefault(s => (s.IsType("Load") || s.IsType("Factor") || s.IsType("Level")) && SensorQuery.RxLife().IsMatch(s.Name))?.Value,
                ReadActivityPct = sensors.FirstOrDefault(s => s.Is("Load", SensorQuery.RxReadActivity()))?.Value,
                WriteActivityPct = sensors.FirstOrDefault(s => s.Is("Load", SensorQuery.RxWriteActivity()))?.Value
            };
            st.ActivityPct = Max(st.ReadActivityPct, st.WriteActivityPct)
                             ?? sensors.FirstOrDefault(s => s.Is("Load", ActivityFallbackRx))?.Value;

            var readThroughput = sensors.FirstOrDefault(s => s.Is("Throughput", ReadRateRx));
            var writeThroughput = sensors.FirstOrDefault(s => s.Is("Throughput", WriteRateRx));
            st.ReadRateBytesSec = readThroughput?.Value;
            st.WriteRateBytesSec = writeThroughput?.Value;

            var dataRead = sensors.FirstOrDefault(s => s.Is("Data", SensorQuery.RxDataRead()));
            var dataWritten = sensors.FirstOrDefault(s => s.Is("Data", SensorQuery.RxDataWritten()));

            double now = ts;
            if (st.ReadRateBytesSec == null && dataRead != null && dataRead.Value != null)
                st.ReadRateBytesSec = _rates.Rate($"{id}:r", dataRead.Value.Value, now) * 1_000_000_000;
            if (st.WriteRateBytesSec == null && dataWritten != null && dataWritten.Value != null)
                st.WriteRateBytesSec = _rates.Rate($"{id}:w", dataWritten.Value.Value, now) * 1_000_000_000;

            result.Add(st);
        }
        return result;
    }

    /// <summary>
    /// Тип носителя: сначала системный источник (MSFT_PhysicalDisk — работает для любой
    /// модели), затем схема идентификатора источника, и лишь в конце — эвристика по имени
    /// (единственное, что доступно для remote-вкладок).
    /// </summary>
    private string ResolveMedia(HardwareDto root)
    {
#if !SM_LINUX
        if (_local && OperatingSystem.IsWindows() && StorageIds.DriveIndexOf(root.Identifier) is int index)
        {
            var media = Hardware.Native.StorageMedia.For(index);
            if (media != null) return media;
        }
#endif
        if (root.Identifier.Contains("/nvme/", StringComparison.OrdinalIgnoreCase)) return "NVMe";

        // сначала модель: «/hdd/N» у LHM исторически означает «не NVMe», под ним
        // живут и SATA-SSD, так что доверять идентификатору здесь нельзя
        var byName = ClassifyMedia(root.Name);
        if (!string.IsNullOrEmpty(byName)) return byName;

        // модель молчит («TEAM T2532TB») — берём тип из идентификатора: у remote-вкладки
        // локальных источников нет, и без этого носитель оставался без подписи
        if (root.Identifier.Contains("/ssd/", StringComparison.OrdinalIgnoreCase)) return "SSD";
        if (root.Identifier.Contains("/hdd/", StringComparison.OrdinalIgnoreCase)) return "HDD";
        return byName;
    }

    /// <summary>Последний рубеж: догадка по названию модели (для remote-вкладок).</summary>
    internal static string ClassifyMedia(string model)
    {
        if (SensorQuery.RxSsdName().IsMatch(model))
            return model.Contains("nvme", StringComparison.OrdinalIgnoreCase) ? "NVMe" : "SSD";
        if (Regex.IsMatch(model, @"hdd|hard\s*drive|\bwd[c]?\b|hgst|seagate|toshiba\s*(hdd|dt01|hdt)|st\d+dm", RegexOptions.IgnoreCase))
            return "HDD";
        return "";
    }

    private static double? Max(double? a, double? b)
    {
        if (a == null && b == null) return null;
        return Math.Max(a ?? 0, b ?? 0);
    }

    // ---------------- Network ----------------

    /// Одинаково разбирает нативные NIC-узлы и `/nic/*` от удалённого LHM:
    /// у них совпадают имена и типы сенсоров (см. NativeNetwork).
    private static List<NetworkSnapshot> BuildNetwork(IReadOnlyList<FlatSensor> flat, IReadOnlyList<HardwareDto> tree)
    {
        var result = new List<NetworkSnapshot>();
        foreach (var root in AllHardware(tree).Where(h => h.Type == "network"))
        {
            var sensors = flat.Where(s => ReferenceEquals(s.Root, root)).ToList();
            var nic = new NetworkSnapshot
            {
                Id = HistoryStore.KeySuffix(root.Identifier),
                Name = root.Name,
                Kind = root.Meta?.GetValueOrDefault(NetworkMetaKeys.Kind) ?? "",
                UploadBytesSec = sensors.FirstOrDefault(s => s.Is("Throughput", UploadRx))?.Value,
                DownloadBytesSec = sensors.FirstOrDefault(s => s.Is("Throughput", DownloadRx))?.Value,
                UploadedGb = Round2(sensors.FirstOrDefault(s => s.Is("Data", UploadedRx))?.Value),
                DownloadedGb = Round2(sensors.FirstOrDefault(s => s.Is("Data", DownloadedRx))?.Value),
                UtilizationPct = sensors.FirstOrDefault(s => s.Is("Load", UtilizationRx))?.Value
            };

            var status = root.Meta?.GetValueOrDefault(NetworkMetaKeys.Status);
            if (status != null) nic.Up = status.Equals("up", StringComparison.OrdinalIgnoreCase);
            if (long.TryParse(root.Meta?.GetValueOrDefault(NetworkMetaKeys.SpeedBps), out var speed) && speed > 0)
                nic.LinkSpeedBps = speed;

            result.Add(nic);
        }

        // сверху — живые и самые нагруженные, отключённые уходят вниз
        return result
            .OrderByDescending(n => n.Up != false)
            .ThenByDescending(n => Math.Max(n.UploadBytesSec ?? 0, n.DownloadBytesSec ?? 0))
            .ThenByDescending(n => (n.UploadedGb ?? 0) + (n.DownloadedGb ?? 0))
            .ThenBy(n => n.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    // ---------------- Fans ----------------

    private static List<FanSnapshot> BuildFans(IReadOnlyList<FlatSensor> flat)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var fans = new List<FanSnapshot>();
        foreach (var s in flat.Where(s => s.IsType("Fan")))
        {
            if (!seen.Add(s.Sensor.Identifier)) continue;
            fans.Add(new FanSnapshot
            {
                Id = s.Sensor.Identifier,
                Name = CleanFanName(s.Name),
                Context = s.ChainText,
                Rpm = s.Value
            });
        }
        return fans.OrderBy(f => f.Context, StringComparer.OrdinalIgnoreCase)
                   .ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
                   .ToList();
    }

    private static string CleanFanName(string raw)
    {
        var m = Regex.Match(raw, @"(?i)(cpu|gpu|system|chassis|front|top|rear|side|pump)\s*\w*\s*(fan|pump)?\s*#?\d*", RegexOptions.Compiled);
        if (m.Success && m.Value.Trim().Length >= 3) return Regex.Replace(m.Value.Trim(), @"\s+", " ");
        return Regex.Replace(raw.Trim(), @"\s+", " ");
    }
}
