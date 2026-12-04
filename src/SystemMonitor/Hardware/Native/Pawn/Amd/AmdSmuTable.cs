// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
namespace SystemMonitor.Hardware.Native.Pawn.Amd;

internal sealed class AmdSmuTable : IAmdPmTable
{
    private readonly PawnIoModule _pawn;
    private readonly int _byteSize;
    public uint Version { get; }
    public IReadOnlyList<AmdPmSensor> Sensors { get; }

    private AmdSmuTable(PawnIoModule pawn, uint version, int byteSize, IReadOnlyList<AmdPmSensor> sensors)
    {
        _pawn = pawn;
        Version = version;
        _byteSize = byteSize;
        Sensors = sensors;
    }

    internal static AmdSmuTable? TryCreate(PawnIoModule pawn)
    {
        try
        {
            var resolved = pawn.Execute("ioctl_resolve_pm_table", 2);
            uint version = (uint)resolved[0];
            if (!Layouts.TryGetValue(version, out var layout)) return null;
            return new AmdSmuTable(pawn, version, layout.Size, layout.Sensors);
        }
        catch (PawnIoException) { return null; }
    }

    public float[] Read()
    {
        for (int attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                // Это ровно последовательность LHM для чтения PM-таблицы: SMU обновляет её снимок.
                _pawn.Call("ioctl_update_pm_table");
                long[] raw = _pawn.Execute("ioctl_read_pm_table", (_byteSize + 7) / 8);
                float[] values = new float[_byteSize / 4];
                Buffer.BlockCopy(raw, 0, values, 0, _byteSize);
                if (values.Length > 0 && values[0] != 0) return values;
                if (attempt == 1) return values;
            }
            catch (PawnIoException) { }
        }
        return [];
    }

    private sealed record Layout(int Size, AmdPmSensor[] Sensors);

    private static readonly Dictionary<uint, Layout> Layouts = new()
    {
        [0x001E0004] = new(0x6AC,
        [
            new(7, "TDC", "Current"), new(11, "EDC", "Current"),
            new(66, "SoC", "Current"), new(67, "SoC", "Power"),
            new(108, "Core #1", "Temperature"), new(109, "Core #2", "Temperature"),
            new(110, "Core #3", "Temperature"), new(111, "Core #4", "Temperature"),
            new(150, "GFX", "Voltage"), new(151, "GFX", "Temperature"),
            new(154, "GFX", "Clock"), new(166, "Fabric", "Clock"),
            new(177, "Uncore", "Clock"), new(178, "Memory", "Clock"),
            new(342, "Displays", "Factor")
        ]),
        [0x00240903] = new(0x518,
        [
            new(15, "TDC", "Current"), new(21, "EDC", "Current"),
            new(48, "Fabric", "Clock"), new(50, "Uncore", "Clock"),
            new(51, "Memory", "Clock"), new(115, "SoC", "Temperature")
        ]),
        [0x00380805] = new(0x8F0,
        [
            new(3, "TDC", "Current"), new(48, "Fabric", "Clock"),
            new(50, "Uncore", "Clock"), new(51, "Memory", "Clock"),
            new(127, "SoC", "Temperature")
        ]),
        [0x00540004] = new(0x948,
        [
            new(3, "CPU PPT", "Power"), new(11, "Package", "Temperature"),
            new(20, "Core Power", "Power"), new(21, "SOC Power", "Power"),
            new(22, "Misc Power", "Power"), new(26, "Total Power", "Power"),
            new(47, "VDDCR", "Voltage"), new(48, "TDC", "Current"),
            new(49, "EDC", "Current"), new(52, "VDDCR SoC", "Voltage"),
            new(57, "VDD Misc", "Voltage"), new(70, "Fabric", "Clock"),
            new(74, "Uncore", "Clock"), new(78, "Memory", "Clock"),
            new(211, "IOD Hotspot", "Temperature"),
            new(539, "L3 (CCD1)", "Temperature"), new(540, "L3 (CCD2)", "Temperature"),
            new(268, "LDO VDD", "Voltage")
        ]),
        [0x00621202] = new(0x994,
        [
            new(0, "CPU PPT Limit", "Power"), new(1, "CPU PPT", "Power"),
            new(2, "PPT Fast Limit", "Power"), new(3, "PPT Slow", "Power"),
            new(26, "PPT Fast", "Power"), new(8, "TDC Limit", "Current"),
            new(63, "EDC Limit", "Current"), new(9, "TDC", "Current"),
            new(51, "EDC", "Current"), new(10, "CPU Temperature Limit", "Temperature"),
            new(11, "Package", "Temperature"), new(595, "L3 (CCD1)", "Temperature"),
            new(596, "L3 (CCD2)", "Temperature"), new(52, "VDDCR VDD", "Temperature"),
            new(57, "VDDCR SoC", "Temperature"), new(62, "VDD Misc", "Temperature"),
            new(21, "SoC Power", "Power"), new(54, "SoC Voltage", "Voltage"),
            new(55, "SoC Current", "Current"), new(71, "Fabric", "Clock"),
            new(75, "Uncore", "Clock"), new(79, "Memory", "Clock"),
            new(58, "VDD Misc", "Voltage"), new(83, "VDDCR SoC", "Voltage"),
            new(259, "CLDO VDDG IOD", "Voltage"), new(261, "CLDO VDDG CCD", "Voltage"),
            new(269, "CLDO VDDP", "Voltage")
        ])
    };
}
