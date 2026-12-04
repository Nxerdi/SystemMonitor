// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
namespace SystemMonitor.Hardware.Native.Pawn.SuperIo;

public sealed record SuperIoChannel(string Name, int Index, double Ri = 0, double Rf = 1, double Vf = 0, bool Hidden = false);

public sealed class SuperIoLayout
{
    public List<SuperIoChannel> Voltages { get; } = [];
    public List<SuperIoChannel> Temperatures { get; } = [];
    public List<SuperIoChannel> Fans { get; } = [];
    public List<SuperIoChannel> Controls { get; } = [];

    public static SuperIoLayout For(IteChip chip, BoardIdentity board, int chipIndex = 0) =>
        IteLayouts.For(chip, board);

    public static SuperIoLayout For(WinbondChip chip, BoardIdentity board, int chipIndex = 0) =>
        WinbondFintekLayouts.For(chip, board);

    public static SuperIoLayout For(FintekChip chip, BoardIdentity board, int chipIndex = 0) =>
        WinbondFintekLayouts.For(chip, board);

    public static SuperIoLayout For(NuvotonChip chip, BoardIdentity board, int chipIndex = 0)
    {
        string product = board.Product;
        bool asrock = board.Manufacturer.Equals("ASRock", StringComparison.OrdinalIgnoreCase);
        if (asrock && AsrockLayouts.TryGet(chip, product, chipIndex, out var special)) return special;
        bool asus = board.Manufacturer.StartsWith("ASUSTeK", StringComparison.OrdinalIgnoreCase) ||
            board.Manufacturer.Equals("ASUS", StringComparison.OrdinalIgnoreCase) ||
            board.Manufacturer.StartsWith("ASUS ", StringComparison.OrdinalIgnoreCase);
        if (asus && AsusLayouts.TryGet(chip, product, out special)) return special;
        bool msi = board.Manufacturer.Equals("MSI", StringComparison.OrdinalIgnoreCase) ||
            board.Manufacturer.StartsWith("Micro-Star International", StringComparison.OrdinalIgnoreCase);
        if (msi && MsiLayouts.TryGet(chip, product, out special)) return special;
        if (OtherLayouts.TryGet(chip, board, out special)) return special;
        return Generic(chip, asrock);
    }

    // Чипы, которые LHM ведёт через GetNuvotonConfigurationD: у плат ASRock без своей записи
    // там своя ветка по умолчанию, отличающаяся от общей множителем Vcore (10, 10) — то есть ×2.
    private static readonly HashSet<string> NuvotonD = new(StringComparer.Ordinal)
    {
        "nct6779d", "nct6791d", "nct6792d", "nct6792da", "nct6793d", "nct6795d", "nct6796d", "nct6796dr",
        "nct6796ds", "nct6797d", "nct6798d", "nct6799d", "nct6701d", "nct6683d"
    };

    private static SuperIoLayout Generic(NuvotonChip chip, bool asrock)
    {
        var x = new SuperIoLayout();
        if (chip.Id == "nct5585d") return x;
        if (chip.Id == "nct6687dr")
        {
            x.Temperatures.AddRange([new("CPU Core", 0), new("System", 1), new("VRM MOS", 2), new("Chipset", 3)]);
            x.Voltages.AddRange([new("+12V", 0), new("+5V", 1), new("CPU Northbridge/SoC", 2),
                new("DIMM", 3, 1, 1), new("Vcore", 4, -1, 2), new("Chipset", 5),
                new("CPU System Agent", 6), new("+3.3V", 8), new("VREF", 9), new("+1.8V", 10),
                new("+3V Standby", 11), new("AVSB", 12), new("CMOS Battery", 13)]);
            var fans = new[] { ("CPU Fan", 0), ("Pump Fan #1", 1), ("Chipset Fan", 2),
                ("System Fan #1", 10), ("System Fan #2", 11), ("System Fan #3", 12),
                ("System Fan #4", 13), ("System Fan #5", 14), ("System Fan #6", 15), ("EZ-Connect Fan", 3) };
            foreach (var (name, index) in fans)
            {
                x.Fans.Add(new(name, index));
                x.Controls.Add(new(name == "Pump Fan #1" ? "Pump Fan" : name, index));
            }
            return x;
        }
        if (chip.Ec && chip.Id != "nct6683d")
        {
            string[] voltages = ["+12V", "+5V", "Vcore", "Voltage #1", "DIMM", "CPU I/O", "CPU System Agent", "Voltage #2", "AVCC3", "CPU Termination", "VRef", "VSB", "AVSB", "CMOS Battery"];
            string[] temperatures = ["CPU", "System", "VRM MOS", "PCH", "CPU Socket", "PCIe x1", "M2 #1"];
            for (int i = 0; i < voltages.Length; i++) x.Voltages.Add(new(voltages[i], i));
            for (int i = 0; i < temperatures.Length; i++) x.Temperatures.Add(new(temperatures[i], i));
            x.Fans.Add(new("CPU Fan", 0)); x.Fans.Add(new("Pump Fan", 1));
            x.Controls.Add(new("CPU Fan", 0)); x.Controls.Add(new("Pump Fan", 1));
            for (int i = 2; i < 8; i++)
            {
                x.Fans.Add(new($"System Fan #{i - 1}", i));
                x.Controls.Add(new($"System Fan #{i - 1}", i));
            }
        }
        else
        {
            string[] voltages = chip.Id == "nct610xd" ?
                ["Vcore", "Voltage #0", "AVCC", "+3.3V", "Voltage #1", "Voltage #2", "Reserved", "+3V Standby", "CMOS Battery"] :
                chip.Id is "nct6771f" or "nct6776f" ?
                ["Vcore", "Voltage #2", "AVCC", "+3.3V", "Voltage #5", "Voltage #6", "Voltage #7", "+3V Standby", "CMOS Battery"] :
                ["Vcore", "Voltage #2", "AVCC", "+3.3V", "Voltage #5", "Voltage #6", "Voltage #7", "+3V Standby", "CMOS Battery", "CPU Termination", "Voltage #11", "Voltage #12", "Voltage #13", "Voltage #14", "Voltage #15"];
            bool asrockVcore = asrock && NuvotonD.Contains(chip.Id);
            for (int i = 0; i < voltages.Length; i++) x.Voltages.Add(new(voltages[i], i,
                i is 2 or 3 or 7 or 8 ? 34 : i == 0 && asrockVcore ? 10 : 0,
                i is 2 or 3 or 7 or 8 ? 34 : i == 0 && asrockVcore ? 10 : 1));
            if (chip.Id == "nct610xd")
            {
                string[] ts = ["CPU Core", "Auxiliary", "System0", "System1", "System2", "System3"];
                for (int i = 0; i < ts.Length; i++) x.Temperatures.Add(new(ts[i], i));
            }
            else if (chip.Id is "nct6771f" or "nct6776f")
            {
                x.Temperatures.Add(new("CPU Core", 0));
                for (int i = 1; i < 4; i++) x.Temperatures.Add(new($"Temperature #{i}", i));
            }
            else
            {
                x.Temperatures.Add(new("CPU Core", 0));
                for (int i = 1; i < 7; i++) x.Temperatures.Add(new($"Temperature #{i}", i));
            }
            for (int i = 0; i < chip.Fans; i++) x.Fans.Add(new($"Fan #{i + 1}", i));
            for (int i = 0; i < chip.Controls; i++) x.Controls.Add(new($"Fan #{i + 1}", i));
        }
        return x;
    }
}
