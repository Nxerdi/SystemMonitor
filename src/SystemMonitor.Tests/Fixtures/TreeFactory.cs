using SystemMonitor.Hardware;

namespace SystemMonitor.Tests.Fixtures;

public static class TreeFactory
{
    public static HardwareDto Cpu(
        string name = "Test CPU",
        (string name, double? value)[]? loads = null,
        (string name, double? value)[]? temps = null,
        (string name, double? value)[]? clocks = null,
        (string name, double? value)[]? voltages = null,
        (string name, double? value)[]? powers = null)
    {
        var hw = new HardwareDto { Identifier = "/cpu/0", Name = name, Type = "cpu" };
        int i = 0;
        foreach (var (n, v) in loads ?? Array.Empty<(string, double?)>()) hw.Sensors.Add(S($"{hw.Identifier}/load/{i++}", n, "Load", v));
        i = 0;
        foreach (var (n, v) in temps ?? Array.Empty<(string, double?)>()) hw.Sensors.Add(S($"{hw.Identifier}/temperature/{i++}", n, "Temperature", v));
        i = 0;
        foreach (var (n, v) in clocks ?? Array.Empty<(string, double?)>()) hw.Sensors.Add(S($"{hw.Identifier}/clock/{i++}", n, "Clock", v));
        i = 0;
        foreach (var (n, v) in voltages ?? Array.Empty<(string, double?)>()) hw.Sensors.Add(S($"{hw.Identifier}/voltage/{i++}", n, "Voltage", v));
        i = 0;
        foreach (var (n, v) in powers ?? Array.Empty<(string, double?)>()) hw.Sensors.Add(S($"{hw.Identifier}/power/{i++}", n, "Power", v));
        return hw;
    }

    public static HardwareDto GpuNvidia(string id = "/gpu/0", string name = "RTX Test", string type = "gpu-nvidia", params SensorDto[] sensors)
    {
        var hw = new HardwareDto { Identifier = id, Name = name, Type = type };
        hw.Sensors.AddRange(sensors);
        return hw;
    }

    public static HardwareDto MotherboardWithSuperIo(
        (string name, double? value)[]? temps = null,
        (string name, double? value)[]? fans = null)
    {
        var sioId = "/lpc/0";
        var sio = new HardwareDto { Identifier = sioId, Parent = "/mainboard/0", Name = "Nuvoton NCT6798D", Type = "superio" };
        int i = 0;
        foreach (var (n, v) in temps ?? Array.Empty<(string, double?)>())
            sio.Sensors.Add(S($"{sioId}/temperature/{i++}", n, "Temperature", v));
        i = 0;
        foreach (var (n, v) in fans ?? Array.Empty<(string, double?)>()) sio.Sensors.Add(S($"{sioId}/fan/{i++}", n, "Fan", v));

        return new HardwareDto
        {
            Identifier = "/mainboard/0",
            Name = "Test Board X570",
            Type = "motherboard",
            SubHardware = { sio }
        };
    }

    public static HardwareDto Memory((string name, double? value) load, (string name, double? value) used, (string name, double? value) available)
    {
        var hw = new HardwareDto { Identifier = "/memory/0", Name = "Test RAM", Type = "memory" };
        hw.Sensors.Add(S("/memory/0/load/0", load.name, "Load", load.value));
        hw.Sensors.Add(S("/memory/0/data/0", used.name, "Data", used.value));
        hw.Sensors.Add(S("/memory/0/data/1", available.name, "Data", available.value));
        return hw;
    }

    public static HardwareDto Storage(
        string id,
        string model,
        (string type, string name, double? value)[] sensors)
    {
        var hw = new HardwareDto { Identifier = id, Name = model, Type = "storage" };
        int i = 0;
        foreach (var (t, n, v) in sensors)
            hw.Sensors.Add(S($"{id}/{t.ToLower()}/{i++}", n, t, v));
        return hw;
    }

    public static SensorDto S(string id, string name, string type, double? value) =>
        new() { Identifier = id, Parent = "", Name = name, Type = type, Value = value };
}
