// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
namespace SystemMonitor.Hardware.Native.Pawn.Amd;

internal interface IAmdRegisters
{
    bool TryReadMsr(uint address, int logicalCpu, out ulong value);
    bool TryReadSmn(uint address, out uint value);
}

internal interface IAmdTiming
{
    double Seconds { get; }
    double TscMHz { get; }
}

internal interface IAmdPmTable
{
    uint Version { get; }
    IReadOnlyList<AmdPmSensor> Sensors { get; }
    float[] Read();
}

internal sealed record AmdPmSensor(int Offset, string Name, string Type, float Scale = 1);

internal sealed class AmdZenCpuReader
{
    internal const uint PowerUnit = 0xC0010299, PackageEnergy = 0xC001029B;
    internal const uint CoreEnergy = 0xC001029A, HardwarePstate = 0xC0010293;
    internal const uint Pstate0 = 0xC0010064, Mperf = 0xC00000E7, Aperf = 0xC00000E8;
    internal const uint Tctl = 0x59800, CcdZen2 = 0x59954, CcdZen4 = 0x59B08;
    internal const uint Svi = 0x5A000;
    private const string Root = "/amdcpu/0";

    private sealed class Reading(string name, string type, int index, bool active = false)
    {
        public string Name { get; } = name;
        public string Type { get; } = type;
        public int Index { get; } = index;
        public bool Active { get; set; } = active;
        public double? Value { get; set; }
    }

    private sealed class ThreadState(int logicalCpu)
    {
        public int LogicalCpu { get; } = logicalCpu;
        public ulong LastMperf, LastAperf;
        public double LastTime, EffectiveClock;
        public bool HasPrevious;
    }

    private sealed class CoreState(AmdCore topology, Reading clock, Reading effective, Reading multiplier,
        Reading power, Reading voltage, Reading temperature)
    {
        public AmdCore Topology { get; } = topology;
        public Reading Clock { get; } = clock;
        public Reading Effective { get; } = effective;
        public Reading Multiplier { get; } = multiplier;
        public Reading Power { get; } = power;
        public Reading Voltage { get; } = voltage;
        public Reading Temperature { get; } = temperature;
        public ThreadState[] Threads { get; } = topology.Threads.Select(x => new ThreadState(x)).ToArray();
        public uint LastEnergy;
        public double LastEnergyTime;
        public bool HasEnergy;
        public double CoreClock, EffectiveClock, PmVoltage;
    }

    private readonly CpuIdentity _cpu;
    private readonly IAmdRegisters _registers;
    private readonly IAmdTiming _timing;
    private readonly IAmdPmTable? _pm;
    private readonly List<Reading> _all = [];
    private readonly Dictionary<string, int> _next = [];
    private readonly Reading _packagePower, _tctl, _tdie, _tctlTdie;
    private readonly Reading _coreSvi, _socSvi, _bus, _average, _averageEffective, _coreVids;
    private readonly Reading?[] _ccd = new Reading?[8];
    private Reading? _ccdMax, _ccdAverage;
    private readonly CoreState[] _cores;
    private readonly (AmdPmSensor Definition, Reading Reading)[] _pmReadings;
    private uint _lastPackageEnergy;
    private double _lastPackageTime;
    private bool _hasPackageEnergy;
    private readonly string _name;

    internal AmdZenCpuReader(CpuIdentity cpu, AmdTopology topology, IAmdRegisters registers,
        IAmdTiming timing, IAmdPmTable? pm = null)
    {
        if (topology.Cores.Count == 0) throw new ArgumentException("No AMD cores", nameof(topology));
        _cpu = cpu;
        _registers = registers;
        _timing = timing;
        _pm = pm;
        _name = NormalizeName(cpu.Brand);

        // Порядок конструирования задаёт идентификаторы LHM даже для неактивных датчиков.
        _packagePower = Add("Package", "Power", true);
        _tctl = Add("Core (Tctl)", "Temperature");
        _tdie = Add("Core (Tdie)", "Temperature");
        _tctlTdie = Add("Core (Tctl/Tdie)", "Temperature");
        _coreSvi = Add("Core (SVI2 TFN)", "Voltage");
        _socSvi = Add("SoC (SVI2 TFN)", "Voltage");
        _bus = Add("Bus Speed", "Clock");
        _average = Add("Cores (Average)", "Clock", true);
        _averageEffective = Add("Cores (Average Effective)", "Clock", true);
        _coreVids = Add("Core VIDs", "Voltage");

        _pmReadings = pm?.Sensors.Where(x => x.Type != "Load")
            .Select(x => (x, Add(x.Name, x.Type))).ToArray() ?? [];

        _cores = topology.Cores.Select(c => new CoreState(c,
            Add($"Core #{c.Number}", "Clock", true),
            Add($"Core #{c.Number} (Effective)", "Clock", true),
            Add($"Core #{c.Number}", "Factor", true),
            Add($"Core #{c.Number} (SMU)", "Power", true),
            Add($"Core #{c.Number} VID", "Voltage", true),
            Add($"Core #{c.Number}", "Temperature"))).ToArray();
    }

    internal void Update()
    {
        int firstCpu = _cores[0].Topology.Threads[0];
        double now = _timing.Seconds;
        double unit = _registers.TryReadMsr(PowerUnit, firstCpu, out var units)
            ? Math.Pow(0.5, (int)((units >> 8) & 0x1F)) : 0;
        UpdatePackagePower(firstCpu, now, unit);
        UpdateProcessorSmn();

        double multiplier = _registers.TryReadMsr(Pstate0, firstCpu, out var pstate0)
            ? PstateMultiplier((uint)pstate0, _cpu.Family) : 0;
        double bus = multiplier > 0 ? _timing.TscMHz / multiplier : 0;
        _bus.Value = double.IsFinite(bus) && bus > 0 ? bus : null;
        _bus.Active = _bus.Value.HasValue;

        float[] table = _pm?.Read() ?? [];
        foreach (var (definition, sensor) in _pmReadings)
        {
            if (definition.Offset < table.Length)
            {
                double value = table[definition.Offset] * definition.Scale;
                sensor.Value = double.IsFinite(value) && value != 0 ? value : null;
                if (sensor.Value.HasValue) sensor.Active = true;
            }
            else sensor.Value = null;
        }

        foreach (var core in _cores) UpdateCore(core, now, unit, bus, table);
        _average.Value = Math.Round(_cores.Average(x => x.CoreClock), 0);
        _averageEffective.Value = Math.Round(_cores.Average(x => x.EffectiveClock), 0);
        double avgVid = _cores.Average(x => x.PmVoltage is > 0.1 and < 3 ? x.PmVoltage : 0);
        if (avgVid > 0)
        {
            _coreVids.Value = Math.Round(avgVid, 4);
            _coreVids.Active = true;
        }
    }

    private void UpdatePackagePower(int cpu, double now, double unit)
    {
        if (!_registers.TryReadMsr(PackageEnergy, cpu, out var raw) || unit <= 0)
        {
            _packagePower.Value = null;
            return;
        }
        uint current = (uint)raw;
        if (_hasPackageEnergy && now > _lastPackageTime)
            _packagePower.Value = EnergyWatts(_lastPackageEnergy, current, unit, now - _lastPackageTime);
        _lastPackageEnergy = current;
        _lastPackageTime = now;
        _hasPackageEnergy = true;
    }

    private void UpdateProcessorSmn()
    {
        if (_registers.TryReadSmn(Tctl, out var raw))
        {
            double t = DecodeTctl(raw);
            double offset = TemperatureOffset(_cpu.Brand);
            if (offset < 0)
            {
                _tctl.Value = t;
                _tdie.Value = t + offset;
                _tctl.Active = _tdie.Active = true;
            }
            else
            {
                _tctlTdie.Value = t;
                _tctlTdie.Active = true;
            }
        }
        else
        {
            _tctl.Value = _tdie.Value = _tctlTdie.Value = null;
        }

        if (SupportsCcd(_cpu.Model))
        {
            uint baseAddress = _cpu.Model is 0x61 or 0x44 ? CcdZen4 : CcdZen2;
            for (int i = 0; i < _ccd.Length; i++)
            {
                if (!_registers.TryReadSmn(baseAddress + (uint)(i * 4), out var ccdRaw))
                {
                    if (_ccd[i] is not null) _ccd[i]!.Value = null;
                    continue;
                }
                if (!TryDecodeCcd(ccdRaw, out var temperature)) continue;
                _ccd[i] ??= Add($"CCD{i + 1} (Tdie)", "Temperature", true);
                _ccd[i]!.Value = temperature;
            }
            var active = _ccd.Where(x => x is not null).Select(x => x!).ToArray();
            if (active.Length > 1)
            {
                _ccdMax ??= Add("CCDs Max (Tdie)", "Temperature", true);
                _ccdAverage ??= Add("CCDs Average (Tdie)", "Temperature", true);
                var values = active.Where(x => x.Value.HasValue).Select(x => x.Value!.Value).ToArray();
                _ccdMax.Value = values.Length == 0 ? null : values.Max();
                _ccdAverage.Value = values.Length == 0 ? null : values.Average();
            }
        }

        bool tfnOk = _registers.TryReadSmn(Svi + 8, out var tfn);
        uint plane0Address = _cpu.Model switch
        {
            0x31 => Svi + 0x14,
            0x71 or 0x21 or 0x61 or 0x44 => Svi + 0x10,
            _ => Svi + 0xC
        };
        uint plane1Address = _cpu.Model switch
        {
            0x31 => Svi + 0x10,
            0x71 or 0x21 or 0x61 or 0x44 => Svi + 0xC,
            _ => Svi + 0x10
        };
        bool coreOk = _registers.TryReadSmn(plane0Address, out var plane0);
        bool socOk = _registers.TryReadSmn(plane1Address, out var plane1);
        // На Zen 4/5 LHM принудительно отключает SVI2 TFN Core, но оставляет SoC.
        _coreSvi.Value = tfnOk && coreOk && _cpu.Model is not (0x61 or 0x44) && (tfn & 1) == 0
            ? DecodeVid((plane0 >> 16) & 0xFF) : null;
        _socSvi.Value = tfnOk && socOk && (_cpu.Model is 0x11 or 0x21 or 0x71 or 0x31 || (tfn & 2) == 0)
            ? DecodeVid((plane1 >> 16) & 0xFF) : null;
        if (_coreSvi.Value.HasValue) _coreSvi.Active = true;
        if (_socSvi.Value.HasValue) _socSvi.Active = true;
    }

    private void UpdateCore(CoreState core, double now, double unit, double bus, float[] table)
    {
        int cpu = core.Topology.Threads[0];
        bool pstateOk = _registers.TryReadMsr(HardwarePstate, cpu, out var pstate);
        if (pstateOk)
            core.Voltage.Value = DecodeVid((uint)(pstate >> 14) & 0xFF);
        else core.Voltage.Value = null;

        double firstAperf = 0, firstMperf = 0;
        foreach (var thread in core.Threads)
        {
            bool mOk = _registers.TryReadMsr(Mperf, thread.LogicalCpu, out var mperf);
            bool aOk = _registers.TryReadMsr(Aperf, thread.LogicalCpu, out var aperf);
            if (!mOk || !aOk || !thread.HasPrevious || mperf < thread.LastMperf || aperf < thread.LastAperf)
            {
                thread.EffectiveClock = 0;
            }
            else
            {
                double duration = now - thread.LastTime;
                ulong mDelta = mperf - thread.LastMperf, aDelta = aperf - thread.LastAperf;
                if (duration > 0 && mDelta is > 0 and <= 20_000_000_000 && aDelta is > 0 and <= 20_000_000_000)
                {
                    thread.EffectiveClock = Math.Round(aDelta / (duration * 1_000_000));
                    if (thread == core.Threads[0])
                    {
                        firstAperf = aDelta;
                        firstMperf = mDelta;
                    }
                }
            }
            if (mOk && aOk)
            {
                thread.LastMperf = mperf;
                thread.LastAperf = aperf;
                thread.LastTime = now;
                thread.HasPrevious = true;
            }
            else thread.HasPrevious = false;
        }
        core.EffectiveClock = core.Threads.Average(x => x.EffectiveClock);
        core.Effective.Value = core.EffectiveClock;
        if (pstateOk && firstMperf > 0)
        {
            double referenceBus = bus > 0 ? bus : 100;
            double clock = CoreClockMHz((uint)pstate, _cpu.Family, referenceBus);
            double factor = _cpu.Family == 0x1A ? clock / referenceBus : PstateMultiplier((uint)pstate, _cpu.Family);
            if (firstAperf < firstMperf) clock *= firstAperf / firstMperf;
            core.CoreClock = Math.Round(clock);
            core.Clock.Value = core.CoreClock;
            core.Multiplier.Value = factor;
        }
        else
        {
            core.Clock.Value = core.Multiplier.Value = null;
        }

        if (_registers.TryReadMsr(CoreEnergy, cpu, out var energy) && unit > 0)
        {
            uint current = (uint)energy;
            if (core.HasEnergy && now > core.LastEnergyTime)
                core.Power.Value = EnergyWatts(core.LastEnergy, current, unit, now - core.LastEnergyTime);
            core.LastEnergy = current;
            core.LastEnergyTime = now;
            core.HasEnergy = true;
        }
        else core.Power.Value = null;

        if (_pm?.Version == 0x00621202)
        {
            int index = core.Topology.Number - 1;
            if (317 + index < table.Length) core.PmVoltage = table[317 + index];
            if (333 + index < table.Length)
            {
                float temperature = table[333 + index];
                if (temperature is > 0 and < 125)
                {
                    core.Temperature.Value = temperature;
                    core.Temperature.Active = true;
                }
            }
        }
        if (core.PmVoltage is > 0.1 and < 3) core.Voltage.Value = core.PmVoltage;
    }

    internal HardwareDto Snapshot() => new()
    {
        Identifier = Root,
        Name = _name,
        Type = "cpu",
        Sensors = _all.Where(x => x.Active).Select(x => new SensorDto
        {
            Identifier = $"{Root}/{x.Type.ToLowerInvariant()}/{x.Index}",
            Parent = Root,
            Name = x.Name,
            Type = x.Type,
            Value = x.Value
        }).ToList()
    };

    private Reading Add(string name, string type, bool active = false)
    {
        _next.TryGetValue(type, out int index);
        _next[type] = index + 1;
        var sensor = new Reading(name, type, index, active);
        _all.Add(sensor);
        return sensor;
    }

    internal static double DecodeTctl(uint raw) => ((raw >> 21) * 125) * 0.001
        - (((raw & 0x80000) != 0 || (raw & 0x30000) == 0x30000) ? 49 : 0);

    internal static bool TryDecodeCcd(uint raw, out double temperature)
    {
        uint sample = raw & 0xFFF;
        temperature = ((sample * 125) - 305000) * 0.001;
        return sample > 0 && temperature < 125;
    }

    internal static double TemperatureOffset(string brand) => brand switch
    {
        _ when brand.Contains("1600X") || brand.Contains("1700X") || brand.Contains("1800X") => -20,
        _ when brand.Contains("Threadripper 19") || brand.Contains("Threadripper 29") => -27,
        _ when brand.Contains("2700X") => -10,
        _ => 0
    };

    internal static double DecodeVid(uint vid) => 1.550 - 0.00625 * vid;

    internal static double PstateMultiplier(uint pstate, int family) => family == 0x1A
        ? (pstate & 0xFFF) * 5 / 100.0
        : ((pstate >> 8) & 0x3F) is var divisor && divisor != 0
            ? 2.0 * (pstate & 0xFF) / divisor : 0;

    internal static double CoreClockMHz(uint pstate, int family, double bus) => family == 0x1A
        ? (pstate & 0xFFF) * 5 : PstateMultiplier(pstate, family) * bus;

    internal static double EnergyWatts(uint previous, uint current, double unit, double seconds)
    {
        // LHM использует 0xffffffff при переполнении, без добавления единицы.
        long delta = previous <= current ? current - previous : (0xFFFFFFFFL - previous) + current;
        return seconds > 0 ? unit * delta / seconds : 0;
    }

    internal static bool SupportsCcd(int model) => model is 0x31 or 0x71 or 0x21 or 0x61 or 0x44;

    internal static string NormalizeName(string brand)
    {
        string name = brand.Replace("(R)", "").Replace("(TM)", "").Replace("(tm)", "")
            .Replace("CPU", "");
        foreach (string part in new[] { "Dual-Core Processor", "Triple-Core Processor", "Quad-Core Processor",
            "Six-Core Processor", "Eight-Core Processor", "64-Core Processor", "32-Core Processor",
            "24-Core Processor", "16-Core Processor", "12-Core Processor", "8-Core Processor", "6-Core Processor" })
            name = name.Replace(part, "");
        while (name.Contains("  ", StringComparison.Ordinal)) name = name.Replace("  ", " ");
        int at = name.LastIndexOf('@');
        return (at >= 0 ? name[..at] : name).Trim();
    }
}
