using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

namespace SystemMonitor.Hardware.Linux;

public sealed class LinuxHardwareSource : IHardwareSource
{
    private readonly LinuxFs _fs;
    private readonly ILinuxGpuProvider[] _gpus;
    private readonly Func<DateTimeOffset> _clock;
    private readonly object _gate = new();
    private readonly Dictionary<string, (ulong Busy, ulong Total)> _cpuPrev = new();
    private readonly Dictionary<string, (ulong Read, ulong Write, ulong Io)> _diskPrev = new();
    private readonly Dictionary<string, (ulong Rx, ulong Tx)> _netPrev = new();
    private readonly Dictionary<string, (ulong Energy, ulong Max)> _energyPrev = new();
    private List<HardwareDto> _tree = [];
    private List<LinuxModuleStatus> _modules = [];
    private long? _lastTick;
    private DateTimeOffset? _lastClock;
    private readonly bool _injectedClock;

    public LinuxHardwareSource(string sysroot = "/", ILinuxGpuProvider[]? gpuProviders = null, Func<DateTimeOffset>? clock = null)
    {
        _fs = new LinuxFs(sysroot);
        // NVML — библиотека настоящей системы: у искусственного sysroot (тесты, разбор чужого снимка) настоящая видеокарта не при чём
        _gpus = gpuProviders ?? (Path.GetFullPath(sysroot) == Path.GetFullPath("/")
            ? [new NvmlGpuProvider(), new AmdgpuSysfsProvider(sysroot), new IntelGpuSysfsProvider(sysroot)]
            : [new AmdgpuSysfsProvider(sysroot), new IntelGpuSysfsProvider(sysroot)]);
        _injectedClock = clock != null;
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    /// Ключ Meta узла накопителя: имя блочного устройства («sda», «nvme0n1»).
    public const string MetaBlockDevice = "block_device";

    public string Kind => "linux";
    public bool ElevatedRecommended => false;
    public bool IncludeVirtualInterfaces { get; set; }
    public IReadOnlyList<LinuxModuleStatus> Modules { get { lock (_gate) return _modules.ToArray(); } }

    public void Update()
    {
        lock (_gate)
        {
            var now = _clock();
            var tick = Stopwatch.GetTimestamp();
            double? seconds = _injectedClock && _lastClock.HasValue ? (now - _lastClock.Value).TotalSeconds :
                _lastTick.HasValue ? (double)(tick - _lastTick.Value) / Stopwatch.Frequency : null;
            if (seconds is <= 0) seconds = null;
            _lastClock = now;
            _lastTick = tick;

            var tree = new List<HardwareDto>();
            var statuses = new List<LinuxModuleStatus>();
            Run("cpu", () => Cpu(seconds), tree, statuses);
            Run("memory", Memory, tree, statuses);
            Run("storage", () => Storage(seconds), tree, statuses);
            Run("network", () => Network(seconds), tree, statuses);
            Run("fans", Fans, tree, statuses);
            foreach (var provider in _gpus)
                Run(provider.Id, () => provider.Read(now), tree, statuses);
            _tree = tree;
            _modules = statuses;
        }
    }

    private static void Run(string id, Func<IReadOnlyList<HardwareDto>> read, List<HardwareDto> tree, List<LinuxModuleStatus> statuses)
    {
        try
        {
            var nodes = read();
            tree.AddRange(nodes);
            int count = nodes.Sum(n => n.Sensors.Count + n.SubHardware.Sum(x => x.Sensors.Count));
            statuses.Add(new LinuxModuleStatus(id, count > 0 ? "active" : "not_applicable", count > 0 ? "" : "данных нет", count));
        }
        catch (Exception ex)
        {
            statuses.Add(new LinuxModuleStatus(id, "failed", ex.Message, 0));
        }
    }

    public IReadOnlyList<HardwareDto> EnumerateTree()
    {
        lock (_gate) return _tree.Select(Clone).ToArray();
    }

    private static HardwareDto Clone(HardwareDto h) => new()
    {
        Identifier = h.Identifier, Parent = h.Parent, Name = h.Name, Type = h.Type,
        Meta = h.Meta == null ? null : new Dictionary<string, string>(h.Meta),
        Sensors = h.Sensors.Select(s => new SensorDto { Identifier = s.Identifier, Parent = s.Parent, Name = s.Name, Type = s.Type, Value = s.Value }).ToList(),
        SubHardware = h.SubHardware.Select(Clone).ToList()
    };

    private IReadOnlyList<HardwareDto> Cpu(double? seconds)
    {
        string? vendor = null, model = null;
        var mhz = new Dictionary<int, double>();
        int mhzIndex = 0;
        foreach (var line in (_fs.Read("/proc/cpuinfo") ?? "").Split('\n'))
        {
            var p = line.Split(':', 2);
            if (p.Length != 2) continue;
            switch (p[0].Trim())
            {
                case "vendor_id": vendor ??= p[1].Trim(); break;
                case "model name": model ??= p[1].Trim(); break;
                case "cpu MHz":
                    if (double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var m) && double.IsFinite(m)) mhz[mhzIndex] = m;
                    mhzIndex++;
                    break;
            }
        }
        string id = vendor?.Contains("AMD", StringComparison.OrdinalIgnoreCase) == true ? "/amdcpu/0" :
            vendor?.Contains("Intel", StringComparison.OrdinalIgnoreCase) == true ? "/intelcpu/0" : "/cpu/0";
        var hw = LinuxDto.Node(id, model ?? "CPU", "cpu");
        var pCpus = ParseCpuList(_fs.Read("/sys/devices/cpu_core/cpus"));
        var eCpus = ParseCpuList(_fs.Read("/sys/devices/cpu_atom/cpus"));
        var stat = new Dictionary<string, (ulong Busy, ulong Total)>();
        foreach (var line in (_fs.Read("/proc/stat") ?? "").Split('\n'))
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 5 || !Regex.IsMatch(parts[0], @"^cpu\d*$")) continue;
            var vals = new List<ulong>();
            foreach (var part in parts.Skip(1))
                if (ulong.TryParse(part, out var n)) vals.Add(n); else break;
            if (vals.Count < 4) continue;
            ulong total = 0;
            foreach (var n in vals) total += n;
            ulong idle = vals[3] + (vals.Count > 4 ? vals[4] : 0);
            stat[parts[0]] = (total - idle, total);
        }
        int li = 0, ci = 0, ti = 0;
        var topology = ReadTopology(stat.Keys);
        // частота одна на ядро (максимум по его потокам), а нагрузка — по каждому потоку, как у остальных источников:
        // «P-Core #3 Thread #2». Так SnapshotBuilder считает физические ядра (8 P + 16 E), а не логические процессоры.
        var coreClocks = new SortedDictionary<int, (string Name, double Freq)>();
        foreach (var (key, sample) in stat.OrderBy(x => x.Key == "cpu" ? -1 : int.TryParse(x.Key[3..], out var n) ? n : int.MaxValue))
        {
            int cpu = key == "cpu" ? -1 : int.Parse(key[3..], CultureInfo.InvariantCulture);
            var core = cpu >= 0 && topology.TryGetValue(cpu, out var found) ? found : (Core: cpu + 1, Thread: 1, Threads: 1);
            string prefix = pCpus.Contains(cpu) ? "P-Core" : eCpus.Contains(cpu) ? "E-Core" : "CPU Core";
            string coreName = $"{prefix} #{core.Core}";
            string name = cpu < 0 ? "CPU Total" : core.Threads > 1 ? $"{coreName} Thread #{core.Thread}" : coreName;
            if (_cpuPrev.TryGetValue(key, out var prev) && sample.Total > prev.Total && sample.Busy >= prev.Busy)
                LinuxDto.Add(hw, "Load", li++, name, Math.Clamp((double)(sample.Busy - prev.Busy) / (sample.Total - prev.Total) * 100, 0, 100));
            if (cpu >= 0)
            {
                double? freq = _fs.Number($"/sys/devices/system/cpu/cpu{cpu}/cpufreq/scaling_cur_freq") / 1000 ?? mhz.GetValueOrDefault(cpu);
                if (freq > 0 && (!coreClocks.TryGetValue(core.Core, out var best) || freq > best.Freq))
                    coreClocks[core.Core] = (coreName, freq.Value);
            }
        }
        foreach (var (_, clock) in coreClocks) LinuxDto.Add(hw, "Clock", ci++, clock.Name, clock.Freq);
        _cpuPrev.Clear(); foreach (var (k, v) in stat) _cpuPrev[k] = v;
        foreach (var chip in Chips())
        {
            if (chip.Name is not ("coretemp" or "k10temp" or "zenpower" or "cpu_thermal" or "acpitz")) continue;
            foreach (var file in _fs.Entries(chip.Path).Where(x => Regex.IsMatch(x, @"^temp\d+_input$")))
            {
                var value = _fs.Number($"{chip.Path}/{file}") / 1000;
                var label = LinuxDto.Label(_fs, chip.Path, file);
                string name = label.Contains("Package", StringComparison.OrdinalIgnoreCase) || label.Equals("Tctl", StringComparison.OrdinalIgnoreCase) || label.Equals("Tdie", StringComparison.OrdinalIgnoreCase) || chip.Name is "cpu_thermal" or "acpitz" ? "CPU Package" :
                    Regex.Match(label, @"(?i)^core\s+(\d+)$") is { Success: true } match ? $"Core #{int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) + 1}" : label;
                LinuxDto.Add(hw, "Temperature", ti++, name, value);
            }
            if (chip.Name is "k10temp" or "zenpower") LinuxDto.Add(hw, "Voltage", 0, "CPU Core", _fs.Number($"{chip.Path}/in0_input") / 1000);
        }
        int pi = 0;
        foreach (var rapl in _fs.Entries("/sys/class/powercap").Where(x => Regex.IsMatch(x, @"^intel-rapl\d*:\d+$")))
        {
            var path = $"/sys/class/powercap/{rapl}";
            var energy = _fs.Unsigned(path + "/energy_uj");
            var max = _fs.Unsigned(path + "/max_energy_range_uj");
            if (energy.HasValue && max is > 0)
            {
                if (seconds is > 0 && _energyPrev.TryGetValue(path, out var old) && energy.Value < max.Value && old.Energy < max.Value)
                {
                    ulong delta = energy.Value >= old.Energy ? energy.Value - old.Energy : max.Value - old.Energy + energy.Value;
                    LinuxDto.Add(hw, "Power", pi++, "CPU Package", delta / 1_000_000.0 / seconds.Value);
                }
                _energyPrev[path] = (energy.Value, max.Value);
            }
        }
        return hw.Sensors.Count > 0 ? [hw] : [];
    }

    /// <summary>
    /// Логический процессор → (номер ядра, номер потока в ядре, потоков в ядре) по topology/core_id и physical_package_id.
    /// Ядра нумеруются сквозно по первому встреченному потоку (у гибридных Intel это P-ядра, затем E-ядра).
    /// Нет сведений о топологии (контейнер, нестандартное ядро) — каждый процессор считается отдельным ядром.
    /// </summary>
    private Dictionary<int, (int Core, int Thread, int Threads)> ReadTopology(IEnumerable<string> statKeys)
    {
        var cpus = statKeys.Where(k => k != "cpu").Select(k => int.Parse(k[3..], CultureInfo.InvariantCulture)).OrderBy(x => x).ToList();
        var groups = new Dictionary<(long Package, long Core), List<int>>();
        var order = new List<(long Package, long Core)>();
        foreach (var cpu in cpus)
        {
            var coreId = _fs.Integer($"/sys/devices/system/cpu/cpu{cpu}/topology/core_id");
            if (coreId == null) return new();
            var key = (_fs.Integer($"/sys/devices/system/cpu/cpu{cpu}/topology/physical_package_id") ?? 0, coreId.Value);
            if (!groups.TryGetValue(key, out var list)) { groups[key] = list = new(); order.Add(key); }
            list.Add(cpu);
        }
        var result = new Dictionary<int, (int, int, int)>();
        for (int core = 0; core < order.Count; core++)
        {
            var members = groups[order[core]];
            for (int t = 0; t < members.Count; t++) result[members[t]] = (core + 1, t + 1, members.Count);
        }
        return result;
    }

    private static HashSet<int> ParseCpuList(string? input)
    {
        var result = new HashSet<int>();
        foreach (var part in (input ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var ends = part.Trim().Split('-', 2);
            if (!int.TryParse(ends[0], out var start)) continue;
            int end = ends.Length == 2 && int.TryParse(ends[1], out var parsed) ? parsed : start;
            for (int i = start; i <= Math.Min(end, start + 1024); i++) result.Add(i);
        }
        return result;
    }

    private IReadOnlyList<HardwareDto> Memory()
    {
        var values = new Dictionary<string, double>();
        foreach (var line in (_fs.Read("/proc/meminfo") ?? "").Split('\n'))
        {
            var p = line.Split(':', 2);
            if (p.Length == 2 && double.TryParse(p[1].Trim().Split(' ')[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var n)) values[p[0]] = n;
        }
        if (!values.TryGetValue("MemTotal", out var total) || total <= 0 || !values.TryGetValue("MemAvailable", out var available)) return [];
        var hw = LinuxDto.Node("/ram", "Total Memory", "memory");
        LinuxDto.Add(hw, "Load", 0, "Memory", (total - available) / total * 100);
        LinuxDto.Add(hw, "Data", 0, "Memory Used", (total - available) / 1048576);
        LinuxDto.Add(hw, "Data", 1, "Memory Available", available / 1048576);
        return [hw];
    }

    private IReadOnlyList<HardwareDto> Storage(double? seconds)
    {
        var devices = _fs.Entries("/sys/block").Where(n => !Regex.IsMatch(n, @"^(loop|ram|zram|dm-|sr|md)")).ToArray();
        var stats = new Dictionary<string, (ulong Read, ulong Write, ulong Io)>();
        foreach (var line in (_fs.Read("/proc/diskstats") ?? "").Split('\n'))
        {
            var p = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (p.Length < 13 || !devices.Contains(p[2])) continue;
            if (ulong.TryParse(p[5], out var r) && ulong.TryParse(p[9], out var w) && ulong.TryParse(p[12], out var io)) stats[p[2]] = (r * 512, w * 512, io);
        }
        var result = new List<HardwareDto>();
        var usedSpace = MountedUsage(devices);
        int index = 0;
        foreach (var name in devices)
        {
            string kind = name.StartsWith("nvme", StringComparison.Ordinal) ? "nvme" : _fs.Integer($"/sys/block/{name}/queue/rotational") == 0 ? "ssd" : "hdd";
            var hw = LinuxDto.Node($"/{kind}/{index++}", _fs.Read($"/sys/block/{name}/device/model") ?? name, "storage");
            // имя блочного устройства нужно SMART-запросу (smartctl /dev/<имя>), а в идентификаторе узла его нет
            hw.Meta = new Dictionary<string, string> { [MetaBlockDevice] = name };
            int li = 0;
            LinuxDto.Add(hw, "Temperature", 0, "Temperature", DiskTemperature(name));
            if (usedSpace.TryGetValue(name, out var used)) LinuxDto.Add(hw, "Load", li++, "Used Space", used);
            if (stats.TryGetValue(name, out var s))
            {
                LinuxDto.Add(hw, "Data", 0, "Data Read", s.Read / 1_000_000_000.0);
                LinuxDto.Add(hw, "Data", 1, "Data Written", s.Write / 1_000_000_000.0);
                if (seconds is > 0 && _diskPrev.TryGetValue(name, out var prev) && s.Read >= prev.Read && s.Write >= prev.Write && s.Io >= prev.Io)
                {
                    LinuxDto.Add(hw, "Load", li++, "Total Activity", Math.Clamp((s.Io - prev.Io) / (seconds.Value * 10), 0, 100));
                    LinuxDto.Add(hw, "Throughput", 0, "Read Rate", (s.Read - prev.Read) / seconds.Value);
                    LinuxDto.Add(hw, "Throughput", 1, "Write Rate", (s.Write - prev.Write) / seconds.Value);
                }
            }
            if (hw.Sensors.Count > 0) result.Add(hw);
        }
        _diskPrev.Clear(); foreach (var (k, v) in stats) _diskPrev[k] = v;
        return result;
    }

    private Dictionary<string, double> MountedUsage(string[] devices)
    {
        var result = new Dictionary<string, double>(StringComparer.Ordinal);
        // На живом Linux mount point сообщает занятое пространство файловой системы.
        // В искусственном sysroot размеры каталога-хоста не имеют отношения к фикстуре.
        if (!OperatingSystem.IsLinux()) return result;
        foreach (var line in (_fs.Read("/proc/mounts") ?? "").Split('\n'))
        {
            var p = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (p.Length < 2 || !p[0].StartsWith("/dev/", StringComparison.Ordinal)) continue;
            var partition = Path.GetFileName(p[0]);
            string? device = devices.OrderByDescending(x => x.Length).FirstOrDefault(partition.StartsWith);
            if (device == null) continue;
            try
            {
                var drive = new DriveInfo(p[1].Replace("\\040", " ", StringComparison.Ordinal));
                if (drive.TotalSize > 0)
                {
                    double used = Math.Clamp((double)(drive.TotalSize - drive.AvailableFreeSpace) / drive.TotalSize * 100, 0, 100);
                    result[device] = Math.Max(result.GetValueOrDefault(device), used);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
        }
        return result;
    }

    private double? DiskTemperature(string device)
    {
        foreach (var chip in Chips())
        {
            if (chip.Name is not ("nvme" or "drivetemp")) continue;
            var dir = chip.Path + "/device";
            if (!_fs.Entries(dir).Contains(device) && !_fs.Entries(dir + "/block").Contains(device) &&
                !_fs.PathOf(dir).Contains(device, StringComparison.Ordinal)) continue;
            var value = _fs.Number(chip.Path + "/temp1_input") / 1000;
            if (value != null) return value;
        }
        return null;
    }

    private IReadOnlyList<HardwareDto> Network(double? seconds)
    {
        var stats = new Dictionary<string, (ulong Rx, ulong Tx)>();
        foreach (var line in (_fs.Read("/proc/net/dev") ?? "").Split('\n'))
        {
            var p = line.Split(':', 2);
            if (p.Length != 2) continue;
            var name = p[0].Trim();
            if (name == "lo" || !IncludeVirtualInterfaces && Regex.IsMatch(name, @"^(docker|veth|br-|virbr|tun|tap)")) continue;
            var fields = p[1].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length >= 9 && ulong.TryParse(fields[0], out var rx) && ulong.TryParse(fields[8], out var tx)) stats[name] = (rx, tx);
        }
        var result = new List<HardwareDto>();
        foreach (var (name, s) in stats.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            var hw = LinuxDto.Node($"/nic/{name}", name, "network");
            long speed = (_fs.Integer($"/sys/class/net/{name}/speed") ?? 0) * 1_000_000;
            hw.Meta = new Dictionary<string, string>
            {
                [NetworkMetaKeys.Kind] = _fs.Exists($"/sys/class/net/{name}/wireless") ? "Wi-Fi" : "Ethernet",
                [NetworkMetaKeys.Status] = _fs.Read($"/sys/class/net/{name}/operstate") == "up" ? "up" : "down",
                [NetworkMetaKeys.SpeedBps] = speed.ToString(CultureInfo.InvariantCulture)
            };
            LinuxDto.Add(hw, "Data", 0, "Data Downloaded", s.Rx / 1073741824.0);
            LinuxDto.Add(hw, "Data", 1, "Data Uploaded", s.Tx / 1073741824.0);
            if (seconds is > 0 && _netPrev.TryGetValue(name, out var prev) && s.Rx >= prev.Rx && s.Tx >= prev.Tx)
            {
                double down = (s.Rx - prev.Rx) / seconds.Value, up = (s.Tx - prev.Tx) / seconds.Value;
                LinuxDto.Add(hw, "Throughput", 0, "Download Speed", down);
                LinuxDto.Add(hw, "Throughput", 1, "Upload Speed", up);
                if (speed > 0) LinuxDto.Add(hw, "Load", 0, "Network Utilization", Math.Clamp(Math.Max(down, up) * 8 / speed * 100, 0, 100));
            }
            result.Add(hw);
        }
        _netPrev.Clear(); foreach (var (k, v) in stats) _netPrev[k] = v;
        return result;
    }

    private IReadOnlyList<HardwareDto> Fans()
    {
        var result = new List<HardwareDto>();
        int index = 0;
        foreach (var chip in Chips())
        {
            if (chip.Name is "coretemp" or "k10temp" or "zenpower" or "cpu_thermal" or "acpitz" or "nvme" or "drivetemp" or "amdgpu" or "i915" or "xe") continue;
            var hw = LinuxDto.Node($"/lpc/{chip.Name}/{index++}", chip.Name, "superio");
            foreach (var (prefix, type, divisor) in new[] { ("fan", "Fan", 1.0), ("temp", "Temperature", 1000.0), ("in", "Voltage", 1000.0) })
                foreach (var file in _fs.Entries(chip.Path).Where(x => Regex.IsMatch(x, $"^{prefix}\\d+_input$")))
                    LinuxDto.Add(hw, type, LinuxDto.Channel(file, prefix), LinuxDto.Label(_fs, chip.Path, file), _fs.Number($"{chip.Path}/{file}") / divisor);
            if (hw.Sensors.Count > 0) result.Add(hw);
        }
        return result;
    }

    private IEnumerable<(string Name, string Path)> Chips() => _fs.Entries("/sys/class/hwmon")
        .Select(entry => (Name: _fs.Read($"/sys/class/hwmon/{entry}/name") ?? entry, Path: $"/sys/class/hwmon/{entry}"));

    public void Dispose() { foreach (var gpu in _gpus.OfType<IDisposable>()) gpu.Dispose(); }
}
