// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
namespace SystemMonitor.Hardware.Native.Pawn.SuperIo;

internal static class MsiLayouts
{
    private static string Normalize(string value) => new(value.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
    private static readonly Dictionary<string, string> ModelAliases = BuildAliases();
    private static Dictionary<string, string> BuildAliases()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        map[Normalize("B360M_PRO_VDH")] = "B360M_PRO_VDH";
        map[Normalize("B360M PRO-VDH (MS-7B24)")] = "B360M_PRO_VDH";
        map[Normalize("B450A_PRO")] = "B450A_PRO";
        map[Normalize("B450-A PRO (MS-7B86)")] = "B450A_PRO";
        map[Normalize("B550A_PRO")] = "B550A_PRO";
        map[Normalize("B550-A PRO (MS-7C56)")] = "B550A_PRO";
        map[Normalize("PRO B550-VC (MS-7C56)")] = "B550A_PRO";
        map[Normalize("B650M_Gaming_Plus_Wifi")] = "B650M_Gaming_Plus_Wifi";
        map[Normalize("B650M GAMING PLUS WIFI (MS-7E24)")] = "B650M_Gaming_Plus_Wifi";
        map[Normalize("X570_Gaming_Plus")] = "X570_Gaming_Plus";
        map[Normalize("MPG X570 GAMING PLUS (MS-7C37)")] = "X570_Gaming_Plus";
        map[Normalize("X570_MS7C35")] = "X570_MS7C35";
        map[Normalize("MEG X570 UNIFY")] = "X570_MS7C35";
        map[Normalize("MEG X570 UNIFY (MS-7C35)")] = "X570_MS7C35";
        map[Normalize("MEG X570 ACE")] = "X570_MS7C35";
        map[Normalize("MEG X570 ACE (MS-7C35)")] = "X570_MS7C35";
        map[Normalize("Z270_PC_MATE")] = "Z270_PC_MATE";
        map[Normalize("Z270 PC MATE")] = "Z270_PC_MATE";
        map[Normalize("Z270 PC MATE (MS-7A72)")] = "Z270_PC_MATE";
        map[Normalize("Z390_GAMING_EDGE_AC")] = "Z390_GAMING_EDGE_AC";
        map[Normalize("MPG Z390 GAMING EDGE AC (MS-7B17)")] = "Z390_GAMING_EDGE_AC";
        map[Normalize("Z790_GODLIKE_MAX")] = "Z790_GODLIKE_MAX";
        map[Normalize("MEG Z790 GODLIKE MAX (MS-7D85)")] = "Z790_GODLIKE_MAX";
        return map;
    }
    public static bool TryGet(NuvotonChip chip, string product, out SuperIoLayout layout)
    {
        string key = Normalize(product);
        if (!ModelAliases.TryGetValue(key, out string? model)) model = key;
        string kind = chip.Id is "nct6771f" or "nct6776f" ? "F" : chip.Id is "nct6686d" or "nct6687d" ? "E" : "D";
        layout = (kind, model) switch
        {
            ("D", "B360M_PRO_VDH") => CreateD0(chip, model),
            ("D", "B450A_PRO") => CreateD1(chip, model),
            ("D", "X570_Gaming_Plus") => CreateD3(chip, model),
            ("D", "X570_MS7C35") => CreateD4(chip, model),
            ("D", "Z270_PC_MATE") => CreateD2(chip, model),
            ("D", "Z390_GAMING_EDGE_AC") => CreateD5(chip, model),
            ("E", "B550A_PRO") => CreateE6(chip, model),
            ("E", "B650M_Gaming_Plus_Wifi") => CreateE7(chip, model),
            ("E", "Z790_GODLIKE_MAX") => CreateE8(chip, model),
            _ => null!
        };
        return layout is not null;
    }
    private static SuperIoLayout CreateD0(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
    x.Voltages.Add(new SuperIoChannel("Vcore", 0));
    x.Voltages.Add(new SuperIoChannel("+5V", 1, 4, 1));
    x.Voltages.Add(new SuperIoChannel("AVCC", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+3.3V", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+12V", 4, 11, 1));
    x.Voltages.Add(new SuperIoChannel("CPU I/O", 6));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CPU Termination", 9));
    x.Voltages.Add(new SuperIoChannel("CPU System Agent", 10));
    x.Voltages.Add(new SuperIoChannel("Northbridge/SoC", 12));
    x.Voltages.Add(new SuperIoChannel("DIMM", 13, 1, 1));
    x.Temperatures.Add(new SuperIoChannel("CPU", 0));
    x.Temperatures.Add(new SuperIoChannel("Auxiliary", 1));
    x.Temperatures.Add(new SuperIoChannel("Motherboard", 2));
    x.Temperatures.Add(new SuperIoChannel("Temperature #1", 5));
    x.Fans.Add(new SuperIoChannel("CPU Fan", 1));
    x.Fans.Add(new SuperIoChannel("System Fan #1", 2));
    x.Fans.Add(new SuperIoChannel("System Fan #2", 3));
    x.Controls.Add(new SuperIoChannel("CPU Fan", 1));
    x.Controls.Add(new SuperIoChannel("System Fan #1", 2));
    x.Controls.Add(new SuperIoChannel("System Fan #2", 3));
        return x;
    }
    private static SuperIoLayout CreateD1(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
    x.Voltages.Add(new SuperIoChannel("Vcore", 0));
    x.Voltages.Add(new SuperIoChannel("+5V", 1, 4, 1));
    x.Voltages.Add(new SuperIoChannel("AVCC", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+3.3V", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+12V", 4, 11, 1));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CPU Termination", 9));
    x.Voltages.Add(new SuperIoChannel("CPU System Agent", 10));
    x.Voltages.Add(new SuperIoChannel("Northbridge/SoC", 12));
    x.Voltages.Add(new SuperIoChannel("DIMM", 13, 1, 1));
    x.Temperatures.Add(new SuperIoChannel("CPU", 1));
    x.Temperatures.Add(new SuperIoChannel("System", 2));
    x.Temperatures.Add(new SuperIoChannel("VRM MOS", 3));
    x.Temperatures.Add(new SuperIoChannel("PCH", 5));
    x.Temperatures.Add(new SuperIoChannel("SMBus 0", 8));
    x.Fans.Add(new SuperIoChannel("Pump Fan", 0));
    x.Fans.Add(new SuperIoChannel("CPU Fan", 1));
    x.Fans.Add(new SuperIoChannel("System Fan #1", 2));
    x.Fans.Add(new SuperIoChannel("System Fan #2", 3));
    x.Fans.Add(new SuperIoChannel("System Fan #3", 4));
    x.Fans.Add(new SuperIoChannel("System Fan #4", 5));
    x.Controls.Add(new SuperIoChannel("Pump Fan", 0));
    x.Controls.Add(new SuperIoChannel("CPU Fan", 1));
    x.Controls.Add(new SuperIoChannel("System Fan #1", 2));
    x.Controls.Add(new SuperIoChannel("System Fan #2", 3));
    x.Controls.Add(new SuperIoChannel("System Fan #3", 4));
    x.Controls.Add(new SuperIoChannel("System Fan #4", 5));
        return x;
    }
    private static SuperIoLayout CreateD2(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
    x.Voltages.Add(new SuperIoChannel("Vcore", 0));
    x.Voltages.Add(new SuperIoChannel("+5V", 1, 4, 1));
    x.Voltages.Add(new SuperIoChannel("AVCC", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+3.3V", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+12V", 4, 11, 1));
    x.Voltages.Add(new SuperIoChannel("Voltage #6", 5, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("CPU I/O", 6));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CPU Termination", 9));
    x.Voltages.Add(new SuperIoChannel("CPU System Agent", 10));
    x.Voltages.Add(new SuperIoChannel("Voltage #12", 11, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("PCH", 12));
    x.Voltages.Add(new SuperIoChannel("DIMM", 13, 1, 1));
    x.Voltages.Add(new SuperIoChannel("Voltage #15", 14, 0, 1, 0, true));
    x.Temperatures.Add(new SuperIoChannel("CPU", 0));
    x.Temperatures.Add(new SuperIoChannel("Auxiliary", 1));
    x.Temperatures.Add(new SuperIoChannel("Motherboard", 2));
    x.Fans.Add(new SuperIoChannel("Pump Fan", 0));
    x.Fans.Add(new SuperIoChannel("CPU Fan", 1));
    x.Fans.Add(new SuperIoChannel("System Fan #1", 2));
    x.Fans.Add(new SuperIoChannel("System Fan #2", 3));
    x.Fans.Add(new SuperIoChannel("System Fan #3", 4));
    x.Fans.Add(new SuperIoChannel("System Fan #4", 5));
    x.Controls.Add(new SuperIoChannel("Pump Fan", 0));
    x.Controls.Add(new SuperIoChannel("CPU Fan", 1));
    x.Controls.Add(new SuperIoChannel("System Fan #1", 2));
    x.Controls.Add(new SuperIoChannel("System Fan #2", 3));
    x.Controls.Add(new SuperIoChannel("System Fan #3", 4));
    x.Controls.Add(new SuperIoChannel("System Fan #4", 5));
        return x;
    }
    private static SuperIoLayout CreateD3(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
    x.Voltages.Add(new SuperIoChannel("Vcore", 0));
    x.Voltages.Add(new SuperIoChannel("+5V", 1, 4, 1));
    x.Voltages.Add(new SuperIoChannel("AVCC", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+3.3V", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+12V", 4, 11, 1));
    x.Voltages.Add(new SuperIoChannel("VIN4", 6));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 8, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CPU Termination", 9));
    x.Voltages.Add(new SuperIoChannel("Voltage #11", 11));
    x.Voltages.Add(new SuperIoChannel("CPU NB/SoC", 12));
    x.Voltages.Add(new SuperIoChannel("DIMM", 13, 1, 1));
    x.Voltages.Add(new SuperIoChannel("Voltage #14", 14));
    x.Temperatures.Add(new SuperIoChannel("System", 2));
    x.Temperatures.Add(new SuperIoChannel("MOS", 3));
    x.Temperatures.Add(new SuperIoChannel("Chipset", 5));
    x.Temperatures.Add(new SuperIoChannel("CPU", 9));
    x.Fans.Add(new SuperIoChannel("Pump Fan", 0));
    x.Fans.Add(new SuperIoChannel("CPU Fan", 1));
    x.Fans.Add(new SuperIoChannel("System Fan #1", 2));
    x.Fans.Add(new SuperIoChannel("System Fan #2", 3));
    x.Fans.Add(new SuperIoChannel("System Fan #3", 4));
    x.Fans.Add(new SuperIoChannel("System Fan #4", 5));
    x.Fans.Add(new SuperIoChannel("Chipset Fan", 6));
    x.Controls.Add(new SuperIoChannel("Pump Fan", 0));
    x.Controls.Add(new SuperIoChannel("CPU Fan", 1));
    x.Controls.Add(new SuperIoChannel("System Fan #1", 2));
    x.Controls.Add(new SuperIoChannel("System Fan #2", 3));
    x.Controls.Add(new SuperIoChannel("System Fan #3", 4));
    x.Controls.Add(new SuperIoChannel("System Fan #4", 5));
    x.Controls.Add(new SuperIoChannel("Chipset Fan", 6));
        return x;
    }
    private static SuperIoLayout CreateD4(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
    x.Voltages.Add(new SuperIoChannel("Vcore", 0));
    x.Voltages.Add(new SuperIoChannel("+5V", 1, 12, 3));
    x.Voltages.Add(new SuperIoChannel("AVCC", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+3.3V", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+12V", 4, 220, 20));
    x.Voltages.Add(new SuperIoChannel("VRM MOS", 6, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("+3.3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 8, 34, 34, 0));
    x.Voltages.Add(new SuperIoChannel("CPU 1.8V", 9));
    x.Voltages.Add(new SuperIoChannel("CPU VDDP", 10));
    x.Voltages.Add(new SuperIoChannel("Voltage #6", 11, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("CPU NB/SoC", 12));
    x.Voltages.Add(new SuperIoChannel("DIMM", 13, 1, 1));
    x.Voltages.Add(new SuperIoChannel("+5V Standby", 14, 768, 330));
    x.Temperatures.Add(new SuperIoChannel("CPU Socket", 1));
    x.Temperatures.Add(new SuperIoChannel("System", 2));
    x.Temperatures.Add(new SuperIoChannel("VRM MOS", 3));
    x.Temperatures.Add(new SuperIoChannel("Chipset", 5));
    x.Temperatures.Add(new SuperIoChannel("CPU", 23));
    x.Temperatures.Add(new SuperIoChannel("MOS CPU", 24));
    x.Temperatures.Add(new SuperIoChannel("PCH", 25));
    x.Fans.Add(new SuperIoChannel("Pump Fan", 0));
    x.Fans.Add(new SuperIoChannel("CPU Fan", 1));
    x.Fans.Add(new SuperIoChannel("System Fan #1", 2));
    x.Fans.Add(new SuperIoChannel("System Fan #2", 3));
    x.Fans.Add(new SuperIoChannel("System Fan #3", 4));
    x.Fans.Add(new SuperIoChannel("System Fan #4", 5));
    x.Fans.Add(new SuperIoChannel("Chipset Fan", 6));
    x.Controls.Add(new SuperIoChannel("Pump Fan", 0));
    x.Controls.Add(new SuperIoChannel("CPU Fan", 1));
    x.Controls.Add(new SuperIoChannel("System Fan #1", 2));
    x.Controls.Add(new SuperIoChannel("System Fan #2", 3));
    x.Controls.Add(new SuperIoChannel("System Fan #3", 4));
    x.Controls.Add(new SuperIoChannel("System Fan #4", 5));
    x.Controls.Add(new SuperIoChannel("Chipset Fan", 6));
        return x;
    }
    private static SuperIoLayout CreateD5(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
    x.Voltages.Add(new SuperIoChannel("Vcore", 0));
    x.Voltages.Add(new SuperIoChannel("AVCC", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+3.3V", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 8, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CPU Termination", 9));
    x.Voltages.Add(new SuperIoChannel("+5V", 1, Ri: 4, Rf: 1));
    x.Temperatures.Add(new SuperIoChannel("System", 2));
    x.Temperatures.Add(new SuperIoChannel("MOS", 1));
    x.Temperatures.Add(new SuperIoChannel("CPU Core", 0));
    x.Temperatures.Add(new SuperIoChannel("M.2", 3));
    x.Temperatures.Add(new SuperIoChannel("PCI-E", 4));
    x.Temperatures.Add(new SuperIoChannel("CPU Socket", 5));
    x.Controls.Add(new SuperIoChannel("Pump Fan", 0));
    x.Controls.Add(new SuperIoChannel("CPU Fan", 1));
    x.Controls.Add(new SuperIoChannel("System Fan #1", 5));
    x.Controls.Add(new SuperIoChannel("System Fan #2", 2));
    x.Controls.Add(new SuperIoChannel("System Fan #3", 4));
    x.Controls.Add(new SuperIoChannel("System Fan #4", 3));
    x.Controls.Add(new SuperIoChannel("System Fan #5", 6));
    x.Fans.Add(new SuperIoChannel("Pump Fan", 0));
    x.Fans.Add(new SuperIoChannel("CPU Fan", 1));
    x.Fans.Add(new SuperIoChannel("System Fan #1", 5));
    x.Fans.Add(new SuperIoChannel("System Fan #2", 2));
    x.Fans.Add(new SuperIoChannel("System Fan #3", 4));
    x.Fans.Add(new SuperIoChannel("System Fan #4", 3));
    x.Fans.Add(new SuperIoChannel("System Fan #5", 6));
        return x;
    }
    private static SuperIoLayout CreateE6(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
    x.Voltages.Add(new SuperIoChannel("+12V", 0));
    x.Voltages.Add(new SuperIoChannel("+5V", 1));
    x.Voltages.Add(new SuperIoChannel("CPU Northbridge/SoC", 2));
    x.Voltages.Add(new SuperIoChannel("DIMM", 3, 1, 1));
    x.Voltages.Add(new SuperIoChannel("Vcore", 4, -1, 2));
    x.Voltages.Add(new SuperIoChannel("Chipset", 5));
    x.Voltages.Add(new SuperIoChannel("CPU System Agent", 6));
    x.Voltages.Add(new SuperIoChannel("+3.3V", 8));
    x.Voltages.Add(new SuperIoChannel("+1.8V", 9));
    x.Voltages.Add(new SuperIoChannel("CPU VDDP", 10));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 11));
    x.Voltages.Add(new SuperIoChannel("AVSB", 12));
    x.Temperatures.Add(new SuperIoChannel("CPU Core", 0));
    x.Temperatures.Add(new SuperIoChannel("System", 1));
    x.Temperatures.Add(new SuperIoChannel("VRM MOS", 2));
    x.Temperatures.Add(new SuperIoChannel("Chipset", 3));
    x.Temperatures.Add(new SuperIoChannel("CPU Socket", 4));
    x.Temperatures.Add(new SuperIoChannel("PCIe x1", 5));
    x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
    x.Fans.Add(new SuperIoChannel("Pump Fan", 1));
    x.Fans.Add(new SuperIoChannel("System Fan #1", 2));
    x.Fans.Add(new SuperIoChannel("System Fan #2", 3));
    x.Fans.Add(new SuperIoChannel("System Fan #3", 4));
    x.Fans.Add(new SuperIoChannel("System Fan #4", 5));
    x.Fans.Add(new SuperIoChannel("System Fan #5", 6));
    x.Fans.Add(new SuperIoChannel("System Fan #6", 7));
    x.Controls.Add(new SuperIoChannel("CPU Fan", 0));
    x.Controls.Add(new SuperIoChannel("Pump Fan", 1));
    x.Controls.Add(new SuperIoChannel("System Fan #1", 2));
    x.Controls.Add(new SuperIoChannel("System Fan #2", 3));
    x.Controls.Add(new SuperIoChannel("System Fan #3", 4));
    x.Controls.Add(new SuperIoChannel("System Fan #4", 5));
    x.Controls.Add(new SuperIoChannel("System Fan #5", 6));
    x.Controls.Add(new SuperIoChannel("System Fan #6", 7));
        return x;
    }
    private static SuperIoLayout CreateE7(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
    x.Voltages.Add(new SuperIoChannel("+12V", 0));
    x.Voltages.Add(new SuperIoChannel("+5V", 1));
    x.Voltages.Add(new SuperIoChannel("CPU Northbridge/SoC", 2));
    x.Voltages.Add(new SuperIoChannel("CPU VDDIO", 3, 1, 1));
    x.Voltages.Add(new SuperIoChannel("Vcore", 4, -1, 2));
    x.Voltages.Add(new SuperIoChannel("+3.3V", 8));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 11));
    x.Voltages.Add(new SuperIoChannel("AVSB", 12));
    x.Voltages.Add(new SuperIoChannel("CPU Termination", 9));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 13));
    x.Temperatures.Add(new SuperIoChannel("CPU", 0));
    x.Temperatures.Add(new SuperIoChannel("System", 1));
    x.Temperatures.Add(new SuperIoChannel("VRM MOS", 2));
    x.Temperatures.Add(new SuperIoChannel("Chipset", 3));
    x.Temperatures.Add(new SuperIoChannel("CPU Socket", 4));
    x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
    x.Fans.Add(new SuperIoChannel("CPU Pump Fan", 1));
    x.Fans.Add(new SuperIoChannel("System Fan #1", 2));
    x.Fans.Add(new SuperIoChannel("System Fan #2", 3));
    x.Fans.Add(new SuperIoChannel("System Fan #3", 4));
    x.Controls.Add(new SuperIoChannel("CPU Fan", 0));
    x.Controls.Add(new SuperIoChannel("CPU Pump Fan", 1));
    x.Controls.Add(new SuperIoChannel("System Fan #1", 2));
    x.Controls.Add(new SuperIoChannel("System Fan #2", 3));
    x.Controls.Add(new SuperIoChannel("System Fan #3", 4));
        return x;
    }
    private static SuperIoLayout CreateE8(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
    x.Voltages.Add(new SuperIoChannel("+12V", 0));
    x.Voltages.Add(new SuperIoChannel("+5V", 1));
    x.Voltages.Add(new SuperIoChannel("Vcore", 2));
    x.Voltages.Add(new SuperIoChannel("Voltage #1", 3));
    x.Voltages.Add(new SuperIoChannel("DIMM", 4));
    x.Voltages.Add(new SuperIoChannel("CPU I/O", 5));
    x.Voltages.Add(new SuperIoChannel("CPU System Agent", 6));
    x.Voltages.Add(new SuperIoChannel("Voltage #2", 7));
    x.Voltages.Add(new SuperIoChannel("AVCC3", 8));
    x.Voltages.Add(new SuperIoChannel("CPU Termination", 9));
    x.Voltages.Add(new SuperIoChannel("VRef", 10));
    x.Voltages.Add(new SuperIoChannel("VSB", 11));
    x.Voltages.Add(new SuperIoChannel("AVSB", 12));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 13));
    x.Temperatures.Add(new SuperIoChannel("CPU", 0));
    x.Temperatures.Add(new SuperIoChannel("System", 1));
    x.Temperatures.Add(new SuperIoChannel("VRM MOS", 2));
    x.Temperatures.Add(new SuperIoChannel("PCH", 3));
    x.Temperatures.Add(new SuperIoChannel("CPU Socket", 4));
    x.Temperatures.Add(new SuperIoChannel("Thermistor Sensor 1", 5));
    x.Temperatures.Add(new SuperIoChannel("Thermistor Sensor 2", 6));
    x.Temperatures.Add(new SuperIoChannel("PCIe #1", 7));
    x.Temperatures.Add(new SuperIoChannel("PCIe #2", 8));
    x.Temperatures.Add(new SuperIoChannel("M2 #1", 9));
    x.Temperatures.Add(new SuperIoChannel("M2 #4", 10));
    x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
    x.Fans.Add(new SuperIoChannel("Pump Fan #1", 1));
    x.Fans.Add(new SuperIoChannel("Pump Fan #2", 8));
    x.Fans.Add(new SuperIoChannel("System Fan #1", 2));
    x.Fans.Add(new SuperIoChannel("System Fan #2", 3));
    x.Fans.Add(new SuperIoChannel("System Fan #3", 4));
    x.Fans.Add(new SuperIoChannel("System Fan #4", 5));
    x.Fans.Add(new SuperIoChannel("System Fan #5", 6));
    x.Fans.Add(new SuperIoChannel("System Fan #6", 7));
    x.Fans.Add(new SuperIoChannel("System Fan #7", 16));
    x.Fans.Add(new SuperIoChannel("EZ-Connect Fan", 9));
    x.Controls.Add(new SuperIoChannel("CPU Fan", 0));
    x.Controls.Add(new SuperIoChannel("Pump Fan #1", 1));
    x.Controls.Add(new SuperIoChannel("System Fan #1", 2));
    x.Controls.Add(new SuperIoChannel("System Fan #2", 3));
    x.Controls.Add(new SuperIoChannel("System Fan #3", 4));
    x.Controls.Add(new SuperIoChannel("System Fan #4", 5));
    x.Controls.Add(new SuperIoChannel("System Fan #5", 6));
    x.Controls.Add(new SuperIoChannel("System Fan #6", 7));
        return x;
    }
}
