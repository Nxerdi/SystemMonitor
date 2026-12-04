using SystemMonitor.Services;

namespace SystemMonitor.Hardware;

/// Deterministic synthetic hardware tree: hybrid CPU (P+E cores), dGPU+iGPU,
/// motherboard/SuperIO, memory, two storage devices with cumulative counters.
public sealed class MockHardwareSource : IHardwareSource
{
    private readonly Random _rng = new(42);
    private readonly object _gate = new();
    private int _tick;
    private double _dataRead = 1200;   // GB cumulative
    private double _dataWritten = 640; // GB cumulative
    private double _hddDataRead = 8200;

    public string Kind => "mock";
    public bool ElevatedRecommended => false;

    private double Wave(double baseV, double amp, double periodSec, double phase = 0)
    {
        var t = _tick / 1000.0;
        return Math.Max(0, baseV + amp * Math.Sin(2 * Math.PI * t / periodSec + phase) + _rng.NextDouble() * amp * 0.06);
    }

    public void Update()
    {
        lock (_gate)
        {
            _tick++;
            if (_tick % 2 == 0)
            {
                _dataRead += 0.9 + _rng.NextDouble() * 0.5;
                _dataWritten += 0.25 + _rng.NextDouble() * 0.3;
                _hddDataRead += 0.08 + _rng.NextDouble() * 0.05;
            }
        }
    }

    public IReadOnlyList<HardwareDto> EnumerateTree()
    {
        lock (_gate)
        {
            var cpuId = "/cpu/0";
            var mbId = "/mainboard/0";
            var sioId = "/lpc/0";

            var cpu = new HardwareDto { Identifier = cpuId, Name = "Intel Core Ultra 7 Mock", Type = "cpu" };
            cpu.Sensors.Add(new SensorDto { Identifier = $"{cpuId}/load/0", Parent = cpuId, Name = "CPU Total", Type = "Load", Value = R(Wave(45, 30, 17)) });
            int i = 1;
            for (; i <= 6; i++)
                cpu.Sensors.Add(new SensorDto { Identifier = $"{cpuId}/load/{i}", Parent = cpuId, Name = $"P-Core #{i}", Type = "Load", Value = R(Wave(55, 35, 13, i)) });
            for (int e = 1; e <= 8; e++)
                cpu.Sensors.Add(new SensorDto { Identifier = $"{cpuId}/load/{i + e - 1}", Parent = cpuId, Name = $"E-Core #{e}", Type = "Load", Value = R(Wave(40, 30, 9, e)) });
            cpu.Sensors.Add(new SensorDto { Identifier = $"{cpuId}/temperature/0", Parent = cpuId, Name = "CPU Package", Type = "Temperature", Value = R(52 + 22 * Math.Sin(_tick / 40.0)) });
            cpu.Sensors.Add(new SensorDto { Identifier = $"{cpuId}/temperature/1", Parent = cpuId, Name = "Core Max", Type = "Temperature", Value = R(58 + 20 * Math.Sin(_tick / 38.0)) });
            cpu.Sensors.Add(new SensorDto { Identifier = $"{cpuId}/voltage/0", Parent = cpuId, Name = "CPU VCore", Type = "Voltage", Value = R(1.18 + 0.12 * Math.Sin(_tick / 11.0), 3) });
            cpu.Sensors.Add(new SensorDto { Identifier = $"{cpuId}/clock/0", Parent = cpuId, Name = "Bus Speed", Type = "Clock", Value = 100 });
            int c = 1;
            for (; c <= 14; c++)
                cpu.Sensors.Add(new SensorDto { Identifier = $"{cpuId}/clock/{c}", Parent = cpuId, Name = $"Core #{c}", Type = "Clock", Value = R(3900 + 900 * Math.Abs(Math.Sin(_tick / 23.0 + c)), 0) });
            cpu.Sensors.Add(new SensorDto { Identifier = $"{cpuId}/power/0", Parent = cpuId, Name = "CPU Package", Type = "Power", Value = R(65 + 45 * Math.Abs(Math.Sin(_tick / 19.0)), 1) });

            var gpuId = "/gpu/0";
            var gpu = new HardwareDto { Identifier = gpuId, Name = "NVIDIA GeForce RTX Mock 4080", Type = "gpu-nvidia" };
            gpu.Sensors.Add(new SensorDto { Identifier = $"{gpuId}/temperature/0", Parent = gpuId, Name = "GPU Core", Type = "Temperature", Value = R(49 + 16 * Math.Sin(_tick / 31.0)) });
            gpu.Sensors.Add(new SensorDto { Identifier = $"{gpuId}/temperature/1", Parent = gpuId, Name = "GPU Hot Spot", Type = "Temperature", Value = R(63 + 15 * Math.Sin(_tick / 29.0)) });
            gpu.Sensors.Add(new SensorDto { Identifier = $"{gpuId}/load/0", Parent = gpuId, Name = "GPU Core", Type = "Load", Value = R(Wave(50, 48, 21)) });
            gpu.Sensors.Add(new SensorDto { Identifier = $"{gpuId}/load/1", Parent = gpuId, Name = "GPU Memory", Type = "Load", Value = R(Wave(62, 30, 33)) });
            gpu.Sensors.Add(new SensorDto { Identifier = $"{gpuId}/clock/0", Parent = gpuId, Name = "GPU Core", Type = "Clock", Value = R(2100 + 700 * Math.Abs(Math.Sin(_tick / 27.0))) });
            gpu.Sensors.Add(new SensorDto { Identifier = $"{gpuId}/clock/1", Parent = gpuId, Name = "GPU Memory", Type = "Clock", Value = 9501 });
            gpu.Sensors.Add(new SensorDto { Identifier = $"{gpuId}/smalldata/0", Parent = gpuId, Name = "GPU Memory Used", Type = "SmallData", Value = R(8.4 + 2.5 * Math.Abs(Math.Sin(_tick / 44.0)), 2) });
            gpu.Sensors.Add(new SensorDto { Identifier = $"{gpuId}/smalldata/1", Parent = gpuId, Name = "GPU Memory Total", Type = "SmallData", Value = 16.0 });
            gpu.Sensors.Add(new SensorDto { Identifier = $"{gpuId}/power/0", Parent = gpuId, Name = "Package", Type = "Power", Value = R(140 + 160 * Math.Abs(Math.Sin(_tick / 25.0)), 1) });
            gpu.Sensors.Add(new SensorDto { Identifier = $"{gpuId}/fan/0", Parent = gpuId, Name = "Fan #1", Type = "Fan", Value = R(1100 + 500 * Math.Abs(Math.Sin(_tick / 17.0))) });

            var igpuId = "/gpu/1";
            var igpu = new HardwareDto { Identifier = igpuId, Name = "Intel UHD Graphics Mock 770", Type = "gpu-intel" };
            igpu.Sensors.Add(new SensorDto { Identifier = $"{igpuId}/temperature/0", Parent = igpuId, Name = "GPU Core", Type = "Temperature", Value = R(41, 1) });
            igpu.Sensors.Add(new SensorDto { Identifier = $"{igpuId}/load/0", Parent = igpuId, Name = "GPU Core", Type = "Load", Value = R(Wave(3, 3, 12)) });

            var memId = "/memory/0";
            var mem = new HardwareDto { Identifier = memId, Name = "Generic Memory Mock", Type = "memory" };
            mem.Sensors.Add(new SensorDto { Identifier = $"{memId}/load/0", Parent = memId, Name = "Memory", Type = "Load", Value = R(61 + 12 * Math.Sin(_tick / 60.0)) });
            mem.Sensors.Add(new SensorDto { Identifier = $"{memId}/data/0", Parent = memId, Name = "Used", Type = "Data", Value = R(21.3 + 3.8 * Math.Sin(_tick / 60.0), 2) });
            mem.Sensors.Add(new SensorDto { Identifier = $"{memId}/data/1", Parent = memId, Name = "Available", Type = "Data", Value = R(10.9 - 3.8 * Math.Sin(_tick / 60.0), 2) });

            var ssdId = "/hdd/0";
            var ssd = new HardwareDto { Identifier = ssdId, Name = "Samsung SSD 980 PRO 1TB (Mock)", Type = "storage" };
            ssd.Sensors.Add(new SensorDto { Identifier = $"{ssdId}/temperature/0", Parent = ssdId, Name = "Temperature", Type = "Temperature", Value = R(46 + 9 * Math.Sin(_tick / 90.0)) });
            ssd.Sensors.Add(new SensorDto { Identifier = $"{ssdId}/load/0", Parent = ssdId, Name = "Remaining Life", Type = "Load", Value = 97 });
            ssd.Sensors.Add(new SensorDto { Identifier = $"{ssdId}/load/1", Parent = ssdId, Name = "Read Activity", Type = "Load", Value = R(Wave(24, 24, 8)) });
            ssd.Sensors.Add(new SensorDto { Identifier = $"{ssdId}/load/2", Parent = ssdId, Name = "Write Activity", Type = "Load", Value = R(Wave(11, 11, 6)) });
            ssd.Sensors.Add(new SensorDto { Identifier = $"{ssdId}/data/0", Parent = ssdId, Name = "Data Read", Type = "Data", Value = R(_dataRead, 3) });
            ssd.Sensors.Add(new SensorDto { Identifier = $"{ssdId}/data/1", Parent = ssdId, Name = "Data Written", Type = "Data", Value = R(_dataWritten, 3) });

            var hddId = "/hdd/1";
            var hdd = new HardwareDto { Identifier = hddId, Name = "WDC WD40EFRX Mock HDD", Type = "storage" };
            hdd.Sensors.Add(new SensorDto { Identifier = $"{hddId}/temperature/0", Parent = hddId, Name = "Temperature", Type = "Temperature", Value = R(37 + 3 * Math.Sin(_tick / 120.0)) });
            hdd.Sensors.Add(new SensorDto { Identifier = $"{hddId}/load/0", Parent = hddId, Name = "Remaining Life", Type = "Load", Value = 88 });
            hdd.Sensors.Add(new SensorDto { Identifier = $"{hddId}/data/0", Parent = hddId, Name = "Data Read", Type = "Data", Value = R(_hddDataRead, 3) });

            var sio = new HardwareDto { Identifier = sioId, Parent = mbId, Name = "Nuvoton NCT6798D-R (Mock)", Type = "superio" };
            sio.Sensors.Add(new SensorDto { Identifier = $"{sioId}/temperature/0", Parent = sioId, Name = "CPU", Type = "Temperature", Value = R(51 + 18 * Math.Sin(_tick / 42.0)) });
            sio.Sensors.Add(new SensorDto { Identifier = $"{sioId}/temperature/1", Parent = sioId, Name = "System", Type = "Temperature", Value = 34 });
            sio.Sensors.Add(new SensorDto { Identifier = $"{sioId}/fan/0", Parent = sioId, Name = "Fan #1", Type = "Fan", Value = R(820 + 60 * Math.Sin(_tick / 15.0)) });
            sio.Sensors.Add(new SensorDto { Identifier = $"{sioId}/fan/1", Parent = sioId, Name = "Fan #2", Type = "Fan", Value = 0 });
            sio.Sensors.Add(new SensorDto { Identifier = $"{sioId}/fan/2", Parent = sioId, Name = "Fan #3", Type = "Fan", Value = 1240 });

            var mb = new HardwareDto { Identifier = mbId, Name = "ASUS ROG MOCK Z790-E", Type = "motherboard", SubHardware = { sio } };
            mb.Sensors.Add(new SensorDto { Identifier = $"{mbId}/voltage/0", Parent = mbId, Name = "CPU VCore", Type = "Voltage", Value = 1.19 });

            // Аудит расширяемости: незнакомый тип железа и незнакомые типы сенсоров
            // не должны ломать сборку снапшота — они просто видны в debug-дереве.
            var exoticId = "/unknown/0";
            var exotic = new HardwareDto { Identifier = exoticId, Name = "Unknown Device Mock", Type = "flux-capacitor" };
            exotic.Sensors.Add(new SensorDto { Identifier = $"{exoticId}/flux/0", Parent = exoticId, Name = "Flux", Type = "Flux", Value = R(1.21, 2) });
            exotic.Sensors.Add(new SensorDto { Identifier = $"{exoticId}/temperature/0", Parent = exoticId, Name = "Sensor Offline", Type = "Temperature", Value = null });

            return new List<HardwareDto> { cpu, gpu, igpu, mem, ssd, hdd, mb, exotic };
        }
    }

    private static double R(double v, int digits = 1) => Math.Round(v, digits);

    public void Dispose() { }
}
