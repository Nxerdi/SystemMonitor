// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
using System.Globalization;
namespace SystemMonitor.Hardware.Native.Pawn.Intel;

internal interface IMsrReader
{
    bool TryRead(uint msr, int logicalCpu, out ulong value);
}

internal interface IIntelTiming
{
    double Seconds { get; }
    double TscMHz { get; }
}

internal enum IntelArchitecture
{
    Unknown, Core, Atom, Nehalem, SandyBridge, IvyBridge, Haswell, Broadwell,
    Silvermont, Skylake, Airmont, KabyLake, Goldmont, GoldmontPlus, CannonLake,
    IceLake, CometLake, Tremont, TigerLake, AlderLake, RaptorLake, MeteorLake,
    JasperLake, RocketLake, ArrowLake, LunarLake, SapphireRapids, ElkhartLake,
    PantherLake
}

internal sealed class IntelCpuReader
{
    internal const uint PerfStatus = 0x198, TemperatureTarget = 0x1A2, ThermStatus = 0x19C;
    internal const uint PackageThermStatus = 0x1B1, PlatformInfo = 0xCE, RaplPowerUnit = 0x606;
    internal static readonly uint[] EnergyRegisters = [0x611, 0x639, 0x641, 0x619, 0x64D];
    private static readonly string[] PowerNames = ["CPU Package", "CPU Cores", "CPU Graphics", "CPU Memory", "CPU Platform"];
    private const string Root = "/intelcpu/0";

    private sealed class Reading(string name, string type, int index)
    {
        public string Name { get; } = name;
        public string Type { get; } = type;
        public int Index { get; } = index;
        public double? Value { get; set; }
        public bool Active { get; set; } = true;
    }

    private readonly IMsrReader _msr;
    private readonly IIntelTiming _timing;
    private readonly IntelTopology _topology;
    private readonly IntelArchitecture _architecture;
    private readonly string[] _coreNames;
    private readonly double[] _tjMax;
    private readonly List<Reading> _sensors = [];
    private readonly Reading?[] _temperature;
    private readonly Reading?[] _distance;
    private readonly Reading[] _clocks;
    private readonly Reading[] _vids;
    private readonly Reading?[] _power = new Reading?[5];
    private readonly uint[] _lastEnergy = new uint[5];
    private readonly double[] _lastEnergyTime = new double[5];
    private readonly Reading? _max, _average, _package, _coreVoltage;
    private readonly Reading _bus;
    private readonly double _energyMultiplier;
    private readonly double _tscMultiplier;
    private readonly double _brandTscMHz;
    private readonly string _name;

    internal IntelCpuReader(CpuIdentity cpu, IntelTopology topology, IMsrReader msr, IIntelTiming timing)
    {
        _msr = msr;
        _timing = timing;
        _topology = topology;
        _architecture = Architecture(cpu.Model);
        _name = NormalizeName(cpu.Brand);
        _brandTscMHz = BrandClockMHz(cpu.Brand);
        _coreNames = CoreNames(topology.Cores);
        _temperature = new Reading?[topology.Cores.Count];
        _distance = new Reading?[topology.Cores.Count];
        _clocks = new Reading[topology.Cores.Count];
        _vids = new Reading[topology.Cores.Count];
        _tjMax = new double[topology.Cores.Count];
        for (int i = 0; i < _tjMax.Length; i++) _tjMax[i] = TjMax(cpu, i);

        _tscMultiplier = _architecture is IntelArchitecture.Core or IntelArchitecture.Atom
            ? ReadLegacyMultiplier() : ReadPlatformMultiplier();

        int tempId = 0;
        if (topology.PackageThermal && topology.Cores.Count > 1 && _architecture != IntelArchitecture.Unknown)
        {
            _max = Add("Core Max", "Temperature", tempId++);
            _average = Add("Core Average", "Temperature", tempId++);
        }
        if (topology.CoreThermal && _architecture != IntelArchitecture.Unknown)
            for (int i = 0; i < _temperature.Length; i++)
                _temperature[i] = Add(_coreNames[i], "Temperature", tempId++);
        if (topology.PackageThermal && _architecture != IntelArchitecture.Unknown)
            _package = Add("CPU Package", "Temperature", tempId++);
        if (topology.CoreThermal && _architecture != IntelArchitecture.Unknown)
            for (int i = 0; i < _distance.Length; i++)
                _distance[i] = Add(_coreNames[i] + " Distance to TjMax", "Temperature", tempId++);

        _bus = new Reading("Bus Speed", "Clock", 0) { Active = false };
        for (int i = 0; i < _clocks.Length; i++)
            _clocks[i] = Add(_coreNames[i], "Clock", i + 1, topology.HasTsc && _architecture != IntelArchitecture.Unknown);

        if (HasRapl(_architecture) && msr.TryRead(RaplPowerUnit, topology.Cores[0].LogicalCpu, out var units))
        {
            int exponent = (int)((units >> 8) & 0x1F);
            _energyMultiplier = _architecture is IntelArchitecture.Silvermont or IntelArchitecture.Airmont
                ? 1e-6 * (1u << exponent) : 1.0 / (1u << exponent);
            for (int i = 0; i < _power.Length; i++)
            {
                // На Windows LHM оставляет графическую мощность GPU-модулю.
                if (i == 2 || !msr.TryRead(EnergyRegisters[i], topology.Cores[0].LogicalCpu, out var energy)) continue;
                _lastEnergy[i] = (uint)energy;
                _lastEnergyTime[i] = timing.Seconds;
                _power[i] = Add(PowerNames[i], "Power", i);
            }
        }

        if (msr.TryRead(PerfStatus, topology.Cores[0].LogicalCpu, out var perf) && ((perf >> 32) & 0xFFFF) != 0)
            _coreVoltage = Add("CPU Core", "Voltage", 0);
        for (int i = 0; i < _vids.Length; i++)
            _vids[i] = Add(_coreNames[i], "Voltage", i + 1, false);
    }

    internal IntelArchitecture MicroArchitecture => _architecture;

    internal void Update()
    {
        double sum = 0, max = double.NegativeInfinity;
        for (int i = 0; i < _temperature.Length; i++)
        {
            var temp = _temperature[i];
            if (temp is null) continue;
            if (_msr.TryRead(ThermStatus, _topology.Cores[i].LogicalCpu, out var status) && DecodeTemperature(status, _tjMax[i], out var value, out var distance))
            {
                temp.Value = value;
                _distance[i]!.Value = distance;
                sum += value;
                max = Math.Max(max, value);
            }
            else
            {
                temp.Value = null;
                _distance[i]!.Value = null;
            }
        }
        if (_max is not null) _max.Value = double.IsNegativeInfinity(max) ? null : max;
        if (_average is not null) _average.Value = double.IsNegativeInfinity(max) ? null : sum / _temperature.Length;
        if (_package is not null)
        {
            _package.Value = _msr.TryRead(PackageThermStatus, _topology.Cores[0].LogicalCpu, out var packageStatus)
                && DecodeTemperature(packageStatus, _tjMax[0], out var value, out _) ? value : null;
        }

        // У старых CPU нет CPUID 0x15/0x16: берём номинальную частоту из brand string.
        double tscMHz = _timing.TscMHz > 0 ? _timing.TscMHz : _brandTscMHz;
        if (_topology.HasTsc && _tscMultiplier > 0 && tscMHz > 0)
        {
            double bus = tscMHz / _tscMultiplier;
            for (int i = 0; i < _clocks.Length; i++)
            {
                if (_msr.TryRead(PerfStatus, _topology.Cores[i].LogicalCpu, out var perf))
                    _clocks[i].Value = ClockRatio(perf, _architecture) * bus;
                else
                    _clocks[i].Value = tscMHz;
            }
            _bus.Value = bus;
            _bus.Active = true;
        }

        for (int i = 0; i < _power.Length; i++)
        {
            var sensor = _power[i];
            if (sensor is null || !_msr.TryRead(EnergyRegisters[i], _topology.Cores[0].LogicalCpu, out var energy)) continue;
            double now = _timing.Seconds, elapsed = now - _lastEnergyTime[i];
            if (elapsed < 0.01) continue;
            sensor.Value = PowerWatts(_lastEnergy[i], (uint)energy, _energyMultiplier, elapsed);
            _lastEnergy[i] = (uint)energy;
            _lastEnergyTime[i] = now;
        }

        if (_coreVoltage is not null)
            _coreVoltage.Value = _msr.TryRead(PerfStatus, _topology.Cores[0].LogicalCpu, out var perf)
                ? DecodeVid(perf) : null;
        for (int i = 0; i < _vids.Length; i++)
        {
            var sensor = _vids[i];
            sensor.Active = _msr.TryRead(PerfStatus, _topology.Cores[i].LogicalCpu, out var perf) && DecodeVid(perf) > 0;
            sensor.Value = sensor.Active ? DecodeVid(perf) : null;
        }
    }

    internal HardwareDto Snapshot() => new()
    {
        Identifier = Root,
        Name = _name,
        Type = "cpu",
        Sensors = _sensors.Where(s => s.Active).Concat(_bus.Active ? [_bus] : [])
            .Select(s => new SensorDto
            {
                Identifier = $"{Root}/{s.Type.ToLowerInvariant()}/{s.Index}",
                Parent = Root,
                Name = s.Name,
                Type = s.Type,
                Value = s.Value
            }).ToList()
    };

    private Reading Add(string name, string type, int index, bool active = true)
    {
        var reading = new Reading(name, type, index) { Active = active };
        _sensors.Add(reading);
        return reading;
    }

    private double TjMax(CpuIdentity cpu, int core)
    {
        if (_architecture == IntelArchitecture.Core)
            return cpu.Model == 0x17 ? 100 : cpu.Stepping switch
            {
                0x06 => _topology.Cores.Count switch { 2 => 90, 4 => 100, _ => 95 },
                0x0B => 100,
                _ => 95
            };
        if (cpu.Model == 0x1C)
            return cpu.Stepping == 0x0A ? 100 : 90;
        return _msr.TryRead(TemperatureTarget, _topology.Cores[core].LogicalCpu, out var target)
            ? (target >> 16) & 0xFF : 100;
    }

    private double ReadLegacyMultiplier() => _msr.TryRead(PerfStatus, _topology.Cores[0].LogicalCpu, out var perf)
        ? ((perf >> 40) & 0x1F) + 0.5 * ((perf >> 46) & 1) : 0;

    private double ReadPlatformMultiplier() => _msr.TryRead(PlatformInfo, _topology.Cores[0].LogicalCpu, out var platform)
        ? (platform >> 8) & 0xFF : 0;

    internal static bool DecodeTemperature(ulong status, double tjMax, out double temperature, out int distance)
    {
        distance = (int)((status >> 16) & 0x7F);
        temperature = tjMax - distance;
        return (status & 0x80000000) != 0;
    }

    internal static double PowerWatts(uint previous, uint current, double energyMultiplier, double seconds) =>
        seconds > 0 ? unchecked(current - previous) * energyMultiplier / seconds : 0;

    internal static double DecodeVid(ulong perf)
    {
        uint high = (uint)(perf >> 32) & 0xFFFF;
        uint low = (uint)perf & 0xFFFF;
        return (high != 0 ? high : low) / 8192.0;
    }

    internal static double ClockRatio(ulong perf, IntelArchitecture architecture) => architecture switch
    {
        IntelArchitecture.Nehalem => perf & 0xFF,
        IntelArchitecture.Core or IntelArchitecture.Atom => ((perf >> 8) & 0x1F) + 0.5 * ((perf >> 14) & 1),
        _ => (perf >> 8) & 0xFF
    };

    internal static string[] CoreNames(IReadOnlyList<IntelCore> cores)
    {
        int p = 0, e = 0;
        var names = new string[cores.Count];
        for (int i = 0; i < names.Length; i++)
            names[i] = cores[i].Kind switch
            {
                IntelCoreKind.Performance => $"P-Core #{++p}",
                IntelCoreKind.Efficient => $"E-Core #{++e}",
                _ => cores.Count == 1 ? "CPU Core" : $"CPU Core #{i + 1}"
            };
        return names;
    }

    internal static string NormalizeName(string brand)
    {
        var name = brand.Replace("(R)", "").Replace("(TM)", "").Replace("(tm)", "").Replace("CPU", "");
        int at = name.LastIndexOf('@');
        if (at >= 0) name = name[..at];
        while (name.Contains("  ", StringComparison.Ordinal)) name = name.Replace("  ", " ");
        return name.Trim();
    }

    internal static double BrandClockMHz(string brand)
    {
        int at = brand.LastIndexOf('@');
        if (at < 0) return 0;
        string value = brand[(at + 1)..].Trim();
        int unit = value.IndexOf("GHz", StringComparison.OrdinalIgnoreCase);
        double multiplier = 1000;
        if (unit < 0)
        {
            unit = value.IndexOf("MHz", StringComparison.OrdinalIgnoreCase);
            multiplier = 1;
        }
        return unit >= 0 && double.TryParse(value[..unit].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double mhz)
            ? mhz * multiplier : 0;
    }

    internal static bool HasRapl(IntelArchitecture architecture) => architecture is not
        (IntelArchitecture.Unknown or IntelArchitecture.Core or IntelArchitecture.Atom or IntelArchitecture.Nehalem);

    internal static IntelArchitecture Architecture(int model) => model switch
    {
        0x0F or 0x17 => IntelArchitecture.Core,
        0x1C or 0x36 => IntelArchitecture.Atom,
        0x1A or 0x1E or 0x1F or 0x25 or 0x2C or 0x2E or 0x2F => IntelArchitecture.Nehalem,
        0x2A or 0x2D => IntelArchitecture.SandyBridge,
        0x3A or 0x3E => IntelArchitecture.IvyBridge,
        0x3C or 0x3F or 0x45 or 0x46 => IntelArchitecture.Haswell,
        0x3D or 0x47 or 0x4F or 0x56 => IntelArchitecture.Broadwell,
        0x37 or 0x4A or 0x4D or 0x5A or 0x5D => IntelArchitecture.Silvermont,
        0x4E or 0x5E or 0x55 => IntelArchitecture.Skylake,
        0x4C => IntelArchitecture.Airmont,
        0x8E or 0x9E => IntelArchitecture.KabyLake,
        0x5C or 0x5F => IntelArchitecture.Goldmont,
        0x7A => IntelArchitecture.GoldmontPlus,
        0x66 => IntelArchitecture.CannonLake,
        0x7D or 0x7E or 0x6A or 0x6C => IntelArchitecture.IceLake,
        0xA5 or 0xA6 => IntelArchitecture.CometLake,
        0x86 => IntelArchitecture.Tremont,
        0x8C or 0x8D => IntelArchitecture.TigerLake,
        0x97 or 0x9A or 0xBE => IntelArchitecture.AlderLake,
        0xB7 or 0xBA or 0xBF => IntelArchitecture.RaptorLake,
        0xAC or 0xAA => IntelArchitecture.MeteorLake,
        0x9C => IntelArchitecture.JasperLake,
        0xA7 => IntelArchitecture.RocketLake,
        0xB5 or 0xC5 or 0xC6 => IntelArchitecture.ArrowLake,
        0xBD => IntelArchitecture.LunarLake,
        0x8F => IntelArchitecture.SapphireRapids,
        0x96 => IntelArchitecture.ElkhartLake,
        0xCC => IntelArchitecture.PantherLake,
        _ => IntelArchitecture.Unknown
    };
}
