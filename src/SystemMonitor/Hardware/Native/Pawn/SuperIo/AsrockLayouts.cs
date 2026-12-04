// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
namespace SystemMonitor.Hardware.Native.Pawn.SuperIo;

internal static class AsrockLayouts
{
    private static readonly Dictionary<string, Func<NuvotonChip, SuperIoLayout>> F = BuildF();
    private static readonly Dictionary<string, Func<NuvotonChip, SuperIoLayout>> D = BuildD();
    private static string Normalize(string value) => new(value.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
    private static string ModelKey(string product) => Normalize(product) switch
    {
        "X570PHANTOMGAMINGITXTB3" => "X570PHANTOMGAMINGITX",
        "Z690STEELLEGENDWIFI6E" => "Z690STEELLEGEND",
        "Z690EXTREMEWIFI6E" => "Z690EXTREME",
        "Z790PRORSWIFI" => "Z790PRORS",
        "Z790TAICHICARRARA" => "Z790TAICHI",
        "B650MCW" or "B650MCX" or "B650MCWX" => "B650MC",
        "X870ETAICHILITE" => "X870ETAICHI",
        var key => key
    };
    private static void Add(Dictionary<string, Func<NuvotonChip, SuperIoLayout>> map, string[] models, Func<NuvotonChip, SuperIoLayout> create)
    {
        foreach (var model in models) map[Normalize(model)] = create;
    }
    public static bool TryGet(NuvotonChip chip, string product, int chipIndex, out SuperIoLayout layout)
    {
        if (chip.Id == "nct5585d" && ModelKey(product) == "X870ENOVAWIFI")
        {
            layout = new SuperIoLayout();
            layout.Voltages.AddRange([new("Vcore", 0), new("DRAM", 1), new("+3.3V (AVCC)", 2, 34, 34),
                new("+3.3V (3VCC)", 3, 34, 34), new("VDD Misc", 4), new("3VSB", 7, 34, 34),
                new("VBat", 8, 34, 34), new("Voltage #2", 12), new("Voltage #3", 13),
                new("Voltage #7", 14), new("Voltage #9", 15)]);
            layout.Temperatures.AddRange([new("MOS", 1), new("CPU (PECI)", 2), new("Auxiliary 3", 3)]);
            layout.Fans.Add(new("MOS Fan", 1)); layout.Controls.Add(new("MOS Fan", 1));
            return true;
        }
        if (chip.Id is "nct6686d" or "nct6687d" && TryEc(chip, product, out layout)) return true;
        if (ModelKey(product) == "Z790NOVAWIFI")
        {
            layout = Nova(chipIndex);
            return true;
        }
        var map = chip.Id is "nct6771f" or "nct6776f" ? F : D;
        if (map.TryGetValue(ModelKey(product), out var create))
        {
            layout = create(chip);
            return true;
        }
        layout = null!;
        return false;
    }
    private static Dictionary<string, Func<NuvotonChip, SuperIoLayout>> BuildF()
    {
        var map = new Dictionary<string, Func<NuvotonChip, SuperIoLayout>>();
        Add(map, new[] { "H61M_DGS" }, chip =>
        {
            var x = new SuperIoLayout();
            x.Voltages.Add(new("Vcore", 0));
            x.Voltages.Add(new("+12V", 1, 28, 5));
            x.Voltages.Add(new("AVCC", 2, 34, 34));
            x.Voltages.Add(new("+3.3V", 3, 34, 34));
            x.Voltages.Add(new("#Voltage #5", 4, 0, 1, 0));
            x.Voltages.Add(new("+5V", 5, 2, 1));
            x.Voltages.Add(new("#Voltage #7", 6, 0, 1, 0));
            x.Voltages.Add(new("+3V Standby", 7, 34, 34));
            x.Voltages.Add(new("CMOS Battery", 8, 34, 34));
            x.Temperatures.Add(new("CPU", 1));
            x.Temperatures.Add(new("Motherboard", 3));
            x.Fans.Add(new("Chassis Fan", 0));
            x.Fans.Add(new("CPU Fan", 1));
            x.Fans.Add(new("Power Fan", 2));
            x.Controls.Add(new("Chassis Fan", 0));
            x.Controls.Add(new("CPU Fan", 1));
            return x;
        });
        Add(map, new[] { "B85M_DGS" }, chip =>
        {
            var x = new SuperIoLayout();
            x.Voltages.Add(new("Vcore", 0, 1, 1));
            x.Voltages.Add(new("+12V", 1, 56, 10));
            x.Voltages.Add(new("AVCC", 2, 34, 34));
            x.Voltages.Add(new("+3.3V", 3, 34, 34));
            x.Voltages.Add(new("VIN1", 4));
            x.Voltages.Add(new("+5V", 5, 12, 3));
            x.Voltages.Add(new("VIN3", 6));
            x.Voltages.Add(new("+3V Standby", 7, 34, 34));
            x.Temperatures.Add(new("CPU", 0));
            x.Temperatures.Add(new("Auxiliary", 2));
            x.Temperatures.Add(new("Motherboard", 3));
            x.Fans.Add(new("Chassis Fan #1", 0));
            x.Fans.Add(new("CPU Fan", 1));
            x.Fans.Add(new("Power Fan", 2));
            x.Fans.Add(new("Chassis Fan #2", 3));
            x.Controls.Add(new("Chassis Fan #2", 0));
            x.Controls.Add(new("CPU Fan", 1));
            x.Controls.Add(new("Chassis Fan #1", 2));
            return x;
        });
        Add(map, new[] { "Z77Pro4M" }, chip =>
        {
            var x = new SuperIoLayout();
            x.Voltages.Add(new("Vcore", 0, 0, 1));
            x.Voltages.Add(new("+12V", 1, 56, 10));
            x.Voltages.Add(new("AVCC", 2, 10, 10));
            x.Voltages.Add(new("+3.3V", 3, 10, 10));
            x.Voltages.Add(new("+5V", 5, 20, 10));
            x.Voltages.Add(new("+3V Standby", 7, 10, 10));
            x.Voltages.Add(new("CMOS Battery", 8, 10, 10));
            x.Temperatures.Add(new("CPU Core", 0));
            x.Temperatures.Add(new("CPU", 1));
            x.Temperatures.Add(new("Auxiliary", 2));
            x.Temperatures.Add(new("Motherboard", 3));
            for (int i = 0; i < chip.Fans; i++) x.Fans.Add(new($"Fan #{i + 1}", i));
            for (int i = 0; i < chip.Controls; i++) x.Controls.Add(new($"Fan #{i + 1}", i));
            return x;
        });
        return map;
    }
    private static Dictionary<string, Func<NuvotonChip, SuperIoLayout>> BuildD()
    {
        var map = new Dictionary<string, Func<NuvotonChip, SuperIoLayout>>();
        Add(map, new[] { "A320M_HDV" }, chip =>
        {
            var x = new SuperIoLayout();
            x.Voltages.Add(new("Vcore", 0, 10, 10));
            x.Voltages.Add(new("Chipset 1.05V", 1, 0, 1));
            x.Voltages.Add(new("AVCC", 2, 10, 10));
            x.Voltages.Add(new("+3.3V", 3, 10, 10));
            x.Voltages.Add(new("+12V", 4, 56, 10));
            x.Voltages.Add(new("VcoreRef", 5, 0, 1));
            x.Voltages.Add(new("DIMM", 6, 0, 1));
            x.Voltages.Add(new("+3V Standby", 7, 10, 10));
            x.Voltages.Add(new("CMOS Battery", 8, 10, 10));
            x.Voltages.Add(new("+5V", 12, 20, 10));
            x.Temperatures.Add(new("Motherboard", 2));
            x.Temperatures.Add(new("Auxiliary", 5));
            for (int i = 0; i < chip.Fans; i++) x.Fans.Add(new($"Fan #{i + 1}", i));
            for (int i = 0; i < chip.Controls; i++) x.Controls.Add(new($"Fan #{i + 1}", i));
            return x;
        });
        Add(map, new[] { "AB350_Pro4", "AB350M_Pro4", "AB350M", "Fatal1ty_AB350_Gaming_K4", "AB350M_HDV", "B450_Steel_Legend", "B450M_Steel_Legend", "B450_Pro4", "B450M_Pro4" }, chip =>
        {
            var x = new SuperIoLayout();
            x.Voltages.Add(new("Vcore", 0, 10, 10));
            x.Voltages.Add(new("AVCC", 2, 10, 10));
            x.Voltages.Add(new("+3.3V", 3, 10, 10));
            x.Voltages.Add(new("+12V", 4, 28, 5));
            x.Voltages.Add(new("Vcore Refin", 5, 0, 1));
            x.Voltages.Add(new("+3V Standby", 7, 10, 10));
            x.Voltages.Add(new("CMOS Battery", 8, 34, 34));
            x.Voltages.Add(new("Chipset 1.05V", 11, 0, 1));
            x.Voltages.Add(new("+5V", 12, 20, 10));
            x.Voltages.Add(new("+1.8V", 14, 0, 1));
            x.Temperatures.Add(new("CPU Core", 0));
            x.Temperatures.Add(new("CPU", 1));
            x.Temperatures.Add(new("Motherboard", 2));
            x.Temperatures.Add(new("Auxiliary", 3));
            x.Temperatures.Add(new("VRM", 4));
            x.Temperatures.Add(new("Auxiliary Index #2", 5));
            x.Fans.Add(new("CPU Fan", 1));
            x.Controls.Add(new("CPU Fan", 1));
            x.Fans.Add(new("CPU Pump", 2));
            x.Controls.Add(new("CPU Pump", 2));
            x.Fans.Add(new("Chassis #1", 0));
            x.Controls.Add(new("Chassis #1", 0));
            x.Fans.Add(new("Chassis #2", 3));
            x.Controls.Add(new("Chassis #2", 3));
            x.Fans.Add(new("Chassis #3", 4));
            x.Controls.Add(new("Chassis #3", 4));
            return x;
        });
        Add(map, new[] { "B450M_Pro4_R2_0" }, chip =>
        {
            var x = new SuperIoLayout();
            x.Voltages.Add(new("Vcore", 0, 10, 10));
            x.Voltages.Add(new("AVCC", 2, 10, 10));
            x.Voltages.Add(new("+3.3V", 3, 10, 10));
            x.Voltages.Add(new("+12V", 4, 28, 5));
            x.Voltages.Add(new("Vcore Refin", 5, 0, 1));
            x.Voltages.Add(new("+3V Standby", 7, 10, 10));
            x.Voltages.Add(new("CMOS Battery", 8, 34, 34));
            x.Voltages.Add(new("Chipset 1.05V", 11, 0, 1));
            x.Voltages.Add(new("+5V", 12, 20, 10));
            x.Voltages.Add(new("+1.8V", 14, 0, 1));
            x.Temperatures.Add(new("Motherboard", 2));
            x.Fans.Add(new("Chassis #1", 0));
            x.Fans.Add(new("CPU Fan", 1));
            x.Fans.Add(new("Chassis #2", 2));
            x.Fans.Add(new("CPU Pump", 3));
            x.Fans.Add(new("Chassis #3", 4));
            x.Controls.Add(new("Chassis #1", 0));
            x.Controls.Add(new("CPU Fan", 1));
            x.Controls.Add(new("Chassis #2", 2));
            x.Controls.Add(new("CPU Pump", 3));
            x.Controls.Add(new("Chassis #3", 4));
            return x;
        });
        Add(map, new[] { "B550M_Pro4" }, chip =>
        {
            var x = new SuperIoLayout();
            x.Voltages.Add(new("Vcore", 0, 10, 10));
            x.Voltages.Add(new("+5V", 1, 2, 1));
            x.Voltages.Add(new("AVCC", 2, 10, 10));
            x.Voltages.Add(new("+3.3V", 3, 10, 10));
            x.Voltages.Add(new("+12V", 4, 56, 10));
            x.Voltages.Add(new("SoC", 5, 0, 1));
            x.Voltages.Add(new("DIMM", 6, 0, 1, 0));
            x.Voltages.Add(new("+3V Standby", 7, 10, 10));
            x.Voltages.Add(new("CMOS Battery", 8, 34, 34));
            x.Voltages.Add(new("VPPM", 11, 3, 1));
            x.Voltages.Add(new("+1.8V", 14, 1, 1));
            x.Temperatures.Add(new("Motherboard", 2));
            x.Temperatures.Add(new("CPU", 8));
            x.Fans.Add(new("Chassis #3", 0));
            x.Controls.Add(new("Chassis #3", 0));
            x.Fans.Add(new("CPU1", 1));
            x.Controls.Add(new("CPU1", 1));
            x.Fans.Add(new("CPU Pump", 2));
            x.Controls.Add(new("CPU Pump", 2));
            x.Fans.Add(new("Chassis #1", 3));
            x.Controls.Add(new("Chassis #1", 3));
            x.Fans.Add(new("Chassis #2", 4));
            x.Controls.Add(new("Chassis #2", 4));
            x.Fans.Add(new("Chassis #4", 6));
            x.Controls.Add(new("Chassis #4", 6));
            return x;
        });
        Add(map, new[] { "X399_Phantom_Gaming_6" }, chip =>
        {
            var x = new SuperIoLayout();
            x.Voltages.Add(new("Vcore", 0, 10, 10));
            x.Voltages.Add(new("Chipset 1.05V", 1, 0, 1));
            x.Voltages.Add(new("AVCC", 2, 10, 10));
            x.Voltages.Add(new("+3.3V", 3, 10, 10));
            x.Voltages.Add(new("+12V", 4, 56, 10));
            x.Voltages.Add(new("VDDCR_SOC", 5, 0, 1));
            x.Voltages.Add(new("DIMM", 6, 0, 1));
            x.Voltages.Add(new("+3V Standby", 7, 10, 10));
            x.Voltages.Add(new("CMOS Battery", 8, 10, 10));
            x.Voltages.Add(new("+5V", 12, 20, 10));
            x.Voltages.Add(new("+1.8V", 13, 10, 10));
            x.Temperatures.Add(new("CPU Core", 0));
            x.Temperatures.Add(new("Motherboard", 1));
            x.Temperatures.Add(new("Auxiliary", 2));
            x.Temperatures.Add(new("Chipset", 3));
            x.Temperatures.Add(new("Core VRM", 4));
            x.Temperatures.Add(new("Core SoC", 5));
            for (int i = 0; i < chip.Fans; i++) x.Fans.Add(new($"Fan #{i + 1}", i));
            for (int i = 0; i < chip.Controls; i++) x.Controls.Add(new($"Fan #{i + 1}", i));
            return x;
        });
        Add(map, new[] { "X570_Taichi" }, chip =>
        {
            var x = new SuperIoLayout();
            x.Voltages.Add(new("Vcore", 0, 10, 10));
            x.Voltages.Add(new("Voltage #2", 1));
            x.Voltages.Add(new("AVCC", 2, 34, 34));
            x.Voltages.Add(new("+3.3V", 3, 34, 34));
            x.Voltages.Add(new("Voltage #5", 4));
            x.Voltages.Add(new("Voltage #6", 5));
            x.Voltages.Add(new("Voltage #7", 6));
            x.Voltages.Add(new("+3V Standby", 7, 34, 34));
            x.Voltages.Add(new("CMOS Battery", 8, 34, 34));
            x.Voltages.Add(new("CPU Termination", 9));
            x.Voltages.Add(new("Voltage #11", 10));
            x.Voltages.Add(new("Voltage #12", 11));
            x.Voltages.Add(new("Voltage #13", 12));
            x.Voltages.Add(new("Voltage #14", 13));
            x.Voltages.Add(new("Voltage #15", 14));
            x.Temperatures.Add(new("Motherboard", 2));
            x.Temperatures.Add(new("CPU", 8));
            x.Temperatures.Add(new("Southbridge", 9));
            x.Fans.Add(new("Chassis #3", 0));
            x.Fans.Add(new("CPU #1", 1));
            x.Fans.Add(new("CPU #2", 2));
            x.Fans.Add(new("Chassis #1", 3));
            x.Fans.Add(new("Chassis #2", 4));
            x.Fans.Add(new("Southbridge Fan", 5));
            x.Fans.Add(new("Chassis #4", 6));
            x.Controls.Add(new("Chassis #3", 0));
            x.Controls.Add(new("CPU #1", 1));
            x.Controls.Add(new("CPU #2", 2));
            x.Controls.Add(new("Chassis #1", 3));
            x.Controls.Add(new("Chassis #2", 4));
            x.Controls.Add(new("Southbridge Fan", 5));
            x.Controls.Add(new("Chassis #4", 6));
            return x;
        });
        Add(map, new[] { "X570_Phantom_Gaming_ITX" }, chip =>
        {
            var x = new SuperIoLayout();
            x.Voltages.Add(new("+12V", 0));
            x.Voltages.Add(new("+5V", 1));
            x.Voltages.Add(new("Vcore", 2));
            x.Voltages.Add(new("Voltage #1", 3));
            x.Voltages.Add(new("DIMM", 4));
            x.Voltages.Add(new("CPU I/O", 5));
            x.Voltages.Add(new("CPU System Agent", 6));
            x.Voltages.Add(new("Voltage #2", 7));
            x.Voltages.Add(new("AVCC3", 8));
            x.Voltages.Add(new("CPU Termination", 9));
            x.Voltages.Add(new("VRef", 10));
            x.Voltages.Add(new("VSB", 11));
            x.Voltages.Add(new("AVSB", 12));
            x.Voltages.Add(new("CMOS Battery", 13));
            x.Temperatures.Add(new("Motherboard", 0));
            x.Temperatures.Add(new("CPU", 2));
            x.Temperatures.Add(new("Southbridge", 3));
            x.Fans.Add(new("CPU Fan #1", 0));
            x.Fans.Add(new("Chassis Fan #1", 1));
            x.Fans.Add(new("CPU Fan #2", 2));
            x.Fans.Add(new("Chipset Fan", 3));
            x.Controls.Add(new("CPU Fan #1", 0));
            x.Controls.Add(new("Chassis Fan", 1));
            x.Controls.Add(new("CPU Fan #2", 2));
            x.Controls.Add(new("Chipset Fan", 3));
            return x;
        });
        Add(map, new[] { "Z690_Extreme" }, chip =>
        {
            var x = new SuperIoLayout();
            x.Voltages.Add(new("Vcore", 0));
            x.Voltages.Add(new("+5V", 1, 20, 10));
            x.Voltages.Add(new("AVCC", 2, 34, 34));
            x.Voltages.Add(new("+3.3V", 3, 34, 34));
            x.Voltages.Add(new("+12V", 4, 110, 10));
            x.Voltages.Add(new("CPU Input Auxiliary", 5, 1, 1));
            x.Voltages.Add(new("DIMM", 6));
            x.Voltages.Add(new("+3.3V Standby", 7, 34, 34));
            x.Voltages.Add(new("CMOS Battery", 8, 34, 34));
            x.Voltages.Add(new("CPU Termination", 9, 1, 1));
            x.Voltages.Add(new("CPU 1.05V", 10, 1, 1));
            x.Voltages.Add(new("Chipset 0.82V", 11, 1, 1));
            x.Voltages.Add(new("Chipset 1.0V", 12));
            x.Voltages.Add(new("CPU System Agent", 13, 1, 1));
            x.Voltages.Add(new("+5V Standby", 14, 2.35, 1));
            x.Fans.Add(new("CPU Fan #1", 1));
            x.Fans.Add(new("CPU Fan #2", 2));
            x.Fans.Add(new("Chassis Fan #1", 3));
            x.Fans.Add(new("Chassis Fan #2", 4));
            x.Fans.Add(new("Chassis Fan #3", 0));
            x.Fans.Add(new("Chassis Fan #4", 5));
            x.Fans.Add(new("Chassis Fan #5", 6));
            x.Controls.Add(new("CPU Fan #1", 1));
            x.Controls.Add(new("CPU Fan #2", 2));
            x.Controls.Add(new("Chassis Fan #1", 3));
            x.Controls.Add(new("Chassis Fan #2", 4));
            x.Controls.Add(new("Chassis Fan #3", 0));
            x.Controls.Add(new("Chassis Fan #4", 5));
            x.Controls.Add(new("Chassis Fan #5", 6));
            x.Temperatures.Add(new("CPU Core", 0));
            x.Temperatures.Add(new("Motherboard", 2));
            return x;
        });
        Add(map, new[] { "Z690_Steel_Legend" }, chip =>
        {
            var x = new SuperIoLayout();
            x.Voltages.Add(new("Vcore", 0));
            x.Voltages.Add(new("+5V", 1, 20, 10));
            x.Voltages.Add(new("AVCC", 2, 34, 34));
            x.Voltages.Add(new("+3.3V", 3, 34, 34));
            x.Voltages.Add(new("+12V", 4, 110, 10));
            x.Voltages.Add(new("CPU Input Auxiliary", 5, 1, 1));
            x.Voltages.Add(new("DRAM", 6));
            x.Voltages.Add(new("+3.3V Standby", 7, 34, 34));
            x.Voltages.Add(new("CMOS Battery", 8, 34, 34));
            x.Voltages.Add(new("CPU Termination", 9, 1, 1));
            x.Voltages.Add(new("CPU 1.05V", 10, 1, 1));
            x.Voltages.Add(new("Chipset 0.82V", 11, 1, 1));
            x.Voltages.Add(new("Chipset 1.0V", 12));
            x.Voltages.Add(new("CPU System Agent", 13, 1, 1));
            x.Voltages.Add(new("+5V Standby", 14, 2.35, 1));
            x.Fans.Add(new("CPU Fan #1", 1));
            x.Fans.Add(new("CPU Fan #2", 2));
            x.Fans.Add(new("Chassis Fan #1", 3));
            x.Fans.Add(new("Chassis Fan #2", 4));
            x.Fans.Add(new("Chassis Fan #3", 0));
            x.Fans.Add(new("Chassis Fan #4", 5));
            x.Fans.Add(new("Chassis Fan #5", 6));
            x.Controls.Add(new("CPU Fan #1", 1));
            x.Controls.Add(new("CPU Fan #2", 2));
            x.Controls.Add(new("Chassis Fan #1", 3));
            x.Controls.Add(new("Chassis Fan #2", 4));
            x.Controls.Add(new("Chassis Fan #3", 0));
            x.Controls.Add(new("Chassis Fan #4", 5));
            x.Controls.Add(new("Chassis Fan #5", 6));
            x.Temperatures.Add(new("CPU Core", 0));
            x.Temperatures.Add(new("VRM", 1));
            x.Temperatures.Add(new("Motherboard", 2));
            return x;
        });
        Add(map, new[] { "Z790_Pro_RS" }, chip =>
        {
            var x = new SuperIoLayout();
            x.Voltages.Add(new("Vcore", 0));
            x.Voltages.Add(new("+5V", 1, 20, 10));
            x.Voltages.Add(new("AVCC", 2, 34, 34));
            x.Voltages.Add(new("+3.3V", 3, 34, 34));
            x.Voltages.Add(new("+12V", 4, 110, 10));
            x.Voltages.Add(new("CPU Input Auxiliary", 5, 1, 1));
            x.Voltages.Add(new("Integrated Memory Controller", 6));
            x.Voltages.Add(new("+3.3V Standby", 7, 34, 34));
            x.Voltages.Add(new("CMOS Battery", 8, 34, 34));
            x.Voltages.Add(new("CPU Termination", 9, 1, 1));
            x.Voltages.Add(new("CPU 1.05V", 10, 1, 1));
            x.Voltages.Add(new("Chipset 0.82V", 11, 1, 1));
            x.Voltages.Add(new("Chipset 1.0V", 12));
            x.Voltages.Add(new("CPU System Agent", 13, 1, 1));
            x.Voltages.Add(new("+5V Standby", 14, 2.35, 1));
            x.Fans.Add(new("CPU Fan #1", 1));
            x.Fans.Add(new("CPU Fan #2", 2));
            x.Fans.Add(new("Chassis Fan #1", 3));
            x.Fans.Add(new("Chassis Fan #2", 4));
            x.Fans.Add(new("Chassis Fan #3", 0));
            x.Fans.Add(new("Chassis Fan #4", 5));
            x.Fans.Add(new("Chassis Fan #5", 6));
            x.Controls.Add(new("CPU Fan #1", 1));
            x.Controls.Add(new("CPU Fan #2", 2));
            x.Controls.Add(new("Chassis Fan #1", 3));
            x.Controls.Add(new("Chassis Fan #2", 4));
            x.Controls.Add(new("Chassis Fan #3", 0));
            x.Controls.Add(new("Chassis Fan #4", 5));
            x.Controls.Add(new("Chassis Fan #5", 6));
            x.Temperatures.Add(new("CPU Core", 0));
            x.Temperatures.Add(new("Motherboard", 2));
            return x;
        });
        Add(map, new[] { "X570_Phantom_Gaming_4" }, chip =>
        {
            var x = new SuperIoLayout();
            x.Voltages.Add(new("Vcore", 0, 1, 1));
            x.Voltages.Add(new("+5V", 1, 2, 1));
            x.Voltages.Add(new("AVCC", 2, 1, 1));
            x.Voltages.Add(new("+3.3V", 3, 1, 1));
            x.Voltages.Add(new("+12V", 4, 56, 10));
            x.Voltages.Add(new("CPU SoC", 5));
            x.Voltages.Add(new("DIMM", 6));
            x.Voltages.Add(new("+3V Standby", 7, 1, 1));
            x.Voltages.Add(new("CMOS Battery", 8, 1, 1));
            x.Voltages.Add(new("DIMM Termination", 9));
            x.Voltages.Add(new("VPPM", 11, 3, 1));
            x.Voltages.Add(new("PREM CPU SoC", 12));
            x.Voltages.Add(new("DIMM Write", 13));
            x.Voltages.Add(new("+1.8V", 14, 1, 1));
            x.Temperatures.Add(new("CPU", 8));
            x.Temperatures.Add(new("Chipset", 9));
            x.Temperatures.Add(new("Motherboard", 2));
            x.Fans.Add(new("Chassis Fan #3", 0));
            x.Controls.Add(new("Chassis Fan #3", 0));
            x.Fans.Add(new("CPU Fan #1", 1));
            x.Controls.Add(new("CPU Fan #1", 1));
            x.Fans.Add(new("CPU Fan #2", 2));
            x.Controls.Add(new("CPU Fan #2", 2));
            x.Fans.Add(new("Chassis Fan #1", 3));
            x.Controls.Add(new("Chassis Fan #1", 3));
            x.Fans.Add(new("Chassis Fan #2", 4));
            x.Controls.Add(new("Chassis Fan #2", 4));
            x.Fans.Add(new("Chipset Fan", 5));
            x.Controls.Add(new("Chipset Fan", 5));
            return x;
        });
        Add(map, new[] { "Z790_Taichi" }, chip =>
        {
            var x = new SuperIoLayout();
            x.Voltages.Add(new("+1.8V", 0));
            x.Voltages.Add(new("Chipset 0.82V", 1));
            x.Voltages.Add(new("+3.3V", 3, 34, 34));
            x.Voltages.Add(new("CPU 1.05V", 4));
            x.Voltages.Add(new("Chipset 1.05V", 12, 5, 100));
            x.Fans.Add(new("Chassis Fan #5", 0));
            x.Fans.Add(new("Chassis Fan #6", 1));
            x.Fans.Add(new("Chassis Fan #3", 6));
            x.Controls.Add(new("Chassis Fan #5", 0));
            x.Controls.Add(new("Chassis Fan #6", 1));
            x.Controls.Add(new("Chassis Fan #3", 6));
            return x;
        });
        Add(map, new[] { "B650M_C" }, chip =>
        {
            var x = new SuperIoLayout();
            x.Voltages.Add(new("Vcore", 0));
            x.Voltages.Add(new("+12V", 1, 56, 10));
            x.Voltages.Add(new("AVCC", 2, 34, 34));
            x.Voltages.Add(new("+3.3V", 3, 34, 34));
            x.Voltages.Add(new("+5V", 4, 20, 10));
            x.Voltages.Add(new("+1.05V ALW", 5));
            x.Voltages.Add(new("+3.3V Standby", 7, 34, 34));
            x.Voltages.Add(new("CMOS Battery", 8, 34, 34));
            x.Voltages.Add(new("CPU Termination", 9, 1, 1));
            x.Voltages.Add(new("Vcore SoC", 10, 1, 1));
            x.Voltages.Add(new("Vcore Misc", 11, 1, 1));
            x.Voltages.Add(new("+1.8V", 13, 1, 1));
            x.Voltages.Add(new("DIMM", 14));
            x.Temperatures.Add(new("CPU Core", 9));
            x.Temperatures.Add(new("Motherboard", 2));
            x.Fans.Add(new("CPU Fan #1", 1));
            x.Fans.Add(new("CPU Fan #2", 0));
            x.Fans.Add(new("Chassis Fan #1", 3));
            x.Fans.Add(new("Chassis Fan #2", 4));
            x.Fans.Add(new("Chassis Fan #3", 6));
            x.Controls.Add(new("CPU Fan #1", 1));
            x.Controls.Add(new("CPU Fan #2", 0));
            x.Controls.Add(new("Chassis Fan #1", 3));
            x.Controls.Add(new("Chassis Fan #2", 4));
            x.Controls.Add(new("Chassis Fan #3", 6));
            return x;
        });
        Add(map, new[] { "B850M_STEEL_LEGEND_WIFI" }, chip =>
        {
            var x = new SuperIoLayout();
            x.Voltages.Add(new("Vcore", 0, 10, 10));
            x.Voltages.Add(new("AVCC", 2, 34, 34));
            x.Voltages.Add(new("+3.3V", 3, 34, 34));
            x.Voltages.Add(new("+3V Standby", 7, 34, 34));
            x.Voltages.Add(new("CMOS Battery", 8, 34, 34));
            x.Voltages.Add(new("CPU Termination", 9));
            x.Temperatures.Add(new("CPU Core", 0));
            x.Temperatures.Add(new("CPU", 1));
            x.Temperatures.Add(new("Motherboard", 2));
            x.Temperatures.Add(new("PCH TS10", 9));
            x.Temperatures.Add(new("Thermistor Sensor", 24));
            x.Fans.Add(new("CPU Fan #1", 1));
            x.Fans.Add(new("CPU Fan #2 / Pump", 0));
            x.Fans.Add(new("Chassis Fan #1", 3));
            x.Fans.Add(new("Chassis Fan #2", 4));
            x.Fans.Add(new("Chassis Fan #3", 6));
            x.Controls.Add(new("CPU Fan #1", 1));
            x.Controls.Add(new("CPU Fan #2 / Pump", 0));
            x.Controls.Add(new("Chassis Fan #1", 3));
            x.Controls.Add(new("Chassis Fan #2", 4));
            x.Controls.Add(new("Chassis Fan #3", 6));
            return x;
        });
        Add(map, new[] { "X870E_TAICHI" }, chip =>
        {
            var x = new SuperIoLayout();
            x.Voltages.Add(new("Vcore", 0));
            x.Voltages.Add(new("+12V", 1, 56, 10));
            x.Voltages.Add(new("+3.3V", 3, 34, 34));
            x.Voltages.Add(new("+5V", 4, 20, 10));
            x.Voltages.Add(new("+1.05V Always-on", 5));
            x.Voltages.Add(new("+3.3V Standby", 7, 34, 34));
            x.Voltages.Add(new("CMOS Battery", 8, 34, 34));
            x.Voltages.Add(new("Vcore SoC", 10, 1, 1));
            x.Voltages.Add(new("Vcore Misc", 11, 1, 1));
            x.Voltages.Add(new("+1.8V", 13, 1, 1));
            x.Temperatures.Add(new("Motherboard", 2));
            x.Temperatures.Add(new("Thermistor Sensor #1", 5));
            x.Temperatures.Add(new("Thermistor Sensor #2", 6));
            x.Temperatures.Add(new("Thermistor Sensor #3", 8));
            x.Fans.Add(new("CPU Fan #1", 1));
            x.Fans.Add(new("CPU Fan #2", 2));
            x.Fans.Add(new("AIO Pump", 3));
            x.Fans.Add(new("Chassis Fan #1", 0));
            x.Fans.Add(new("Chassis Fan #2", 4));
            x.Controls.Add(new("CPU Fan #1", 1));
            x.Controls.Add(new("CPU Fan #2", 2));
            x.Controls.Add(new("AIO Pump", 3));
            x.Controls.Add(new("Chassis Fan #1", 0));
            x.Controls.Add(new("Chassis Fan #2", 4));
            return x;
        });
        Add(map, new[] { "X870E_NOVA_WIFI" }, chip =>
        {
            var x = new SuperIoLayout();
            x.Voltages.Add(new("Vcore", 0));
            x.Voltages.Add(new("+12V", 1, 56, 10));
            x.Voltages.Add(new("Analog VCC", 2, 34, 34));
            x.Voltages.Add(new("+3.3V", 3, 34, 34));
            x.Voltages.Add(new("+5V", 4, 20, 10));
            x.Voltages.Add(new("+1.05 Standby", 5, 0, 1));
            x.Voltages.Add(new("Voltage #4", 6, 0, 1));
            x.Voltages.Add(new("+3V Standby", 7, 34, 34));
            x.Voltages.Add(new("CMOS Battery", 8, 34, 34));
            x.Voltages.Add(new("CPU Termination", 9, 1, 1));
            x.Voltages.Add(new("SoC", 10, 1, 1));
            x.Voltages.Add(new("Voltage #6", 11, 34, 34, 0));
            x.Voltages.Add(new("Voltage #2", 12));
            x.Voltages.Add(new("+1.8V", 13, 10, 10, 0));
            x.Voltages.Add(new("Voltage #7", 14, 0, 1, 0));
            x.Voltages.Add(new("Voltage #9", 15));
            x.Temperatures.Add(new("CPU Socket", 0));
            x.Temperatures.Add(new("Motherboard", 1));
            x.Temperatures.Add(new("Auxiliary #0", 2));
            x.Temperatures.Add(new("Auxiliary #1", 3));
            x.Temperatures.Add(new("Thermistor Sensor #1", 4));
            x.Temperatures.Add(new("Thermistor Sensor #2", 5));
            x.Temperatures.Add(new("Auxiliary #4", 6));
            x.Temperatures.Add(new("Thermistor Sensor #3", 7));
            x.Temperatures.Add(new("CPU Core", 8));
            x.Temperatures.Add(new("CPU (PECI)", 9));
            x.Temperatures.Add(new("Virtual", 10));
            x.Fans.Add(new("Chassis Fan #1", 0));
            x.Fans.Add(new("CPU Fan #1", 1));
            x.Fans.Add(new("CPU Fan #2", 2));
            x.Fans.Add(new("AIO Pump", 3));
            x.Fans.Add(new("Water Pump", 4));
            x.Fans.Add(new("Chassis Fan #2", 5));
            x.Fans.Add(new("Chassis Fan #3", 6));
            x.Controls.Add(new("Chassis Fan #1", 0));
            x.Controls.Add(new("CPU Fan #1", 1));
            x.Controls.Add(new("CPU Fan #2", 2));
            x.Controls.Add(new("AIO Pump", 3));
            x.Controls.Add(new("Water Pump", 4));
            x.Controls.Add(new("Chassis Fan #2", 5));
            x.Controls.Add(new("Chassis Fan #3", 6));
            return x;
        });
        Add(map, new[] { "B650M_HDV_M_2" }, chip =>
        {
            var x = new SuperIoLayout();
            x.Voltages.AddRange([new("Vcore", 0), new("+12V", 1, 56, 10), new("Analog VCC", 2, 34, 34),
                new("+3.3V", 3, 34, 34), new("+5V", 4, 20, 10), new("+1.05V Standby", 5),
                new("Voltage #7", 6), new("+3V Standby", 7, 34, 34), new("CMOS Battery", 8, 34, 34),
                new("CPU Termination", 9, 1, 1), new("CPU NB/SoC", 10, 1, 1), new("CPU Misc", 11, 34, 34),
                new("Voltage #13", 12), new("+1.8V", 13, 10, 10), new("CPU VDDIO", 14), new("VIN9", 15)]);
            x.Temperatures.AddRange([new("CPU Socket", 0), new("Motherboard", 1), new("Auxiliary #0", 2),
                new("Auxiliary #1", 3), new("T Sensor #1", 4), new("T Sensor #2", 5), new("Auxiliary #4", 6),
                new("T Sensor #3", 7), new("CPU Core", 8), new("CPU (PECI)", 9), new("Virtual", 10)]);
            AddChannels(x.Fans, "Chassis Fan #1|CPU Fan #1|CPU Fan #2|AIO Pump|Chassis Fan #2|Fan #6|Chassis Fan #3");
            AddChannels(x.Controls, "Chassis Fan #1|CPU Fan #1|CPU Fan #2|AIO Pump|Chassis Fan #2|Fan #6|Chassis Fan #3");
            return x;
        });
        return map;
    }
    private static bool TryEc(NuvotonChip chip, string product, out SuperIoLayout layout)
    {
        string model = ModelKey(product);
        if (model == "Z790TAICHI")
        {
            layout = new SuperIoLayout();
            AddChannels(layout.Temperatures, "CPU|Motherboard|MOS");
            AddChannels(layout.Fans, "CPU Fan #1|Chassis Fan #4|CPU Fan #2|Chassis Fan #2|Chassis Fan #1|MOS Fan #1");
            AddChannels(layout.Controls, "CPU Fan #1|Chassis Fan #4|CPU Fan #2|Chassis Fan #2|Chassis Fan #1|MOS Fan #1");
            return true;
        }
        if (model == "X870ETAICHI")
        {
            layout = new SuperIoLayout();
            layout.Temperatures.Add(new("CPU", 0)); layout.Temperatures.Add(new("VRM MOS", 2));
            AddChannels(layout.Fans, "Water Pump|Chassis Fan #3|Chassis Fan #4");
            AddChannels(layout.Controls, "Water Pump|Chassis Fan #3|Chassis Fan #4");
            return true;
        }
        if (model == "B850ILIGHTNINGWIFI")
        {
            layout = new SuperIoLayout();
            layout.Voltages.AddRange([new("+12V", 0), new("+5V", 1), new("VCore", 2), new("Super I/O", 3),
                new("DRAM", 4), new("+3.3V", 8), new("VTT", 9), new("+3.3V Standby", 11), new("Battery", 13)]);
            layout.Temperatures.AddRange([new("Motherboard", 1), new("T_Sensor", 2), new("CPU", 3)]);
            layout.Fans.AddRange([new("CPU Fan", 0), new("Pump Fan", 1), new("Chassis Fan", 3)]);
            layout.Controls.AddRange([new("CPU Fan", 0), new("AIO Pump", 1), new("Chassis Fan", 3)]);
            return true;
        }
        layout = null!; return false;
    }

    private static void AddChannels(List<SuperIoChannel> target, string names)
    {
        string[] parts = names.Split('|');
        for (int i = 0; i < parts.Length; i++) target.Add(new(parts[i], i));
    }

    private static SuperIoLayout Nova(int index)
    {
        var x = new SuperIoLayout();
        if (index != 0)
        {
            x.Voltages.AddRange([new("1.05V CPU", 0), new("CPU I/O", 1), new("0.82V Chipset", 4), new("1.05V Chipset", 12, 5, 100)]);
            AddChannels(x.Fans, "VRM|MOS"); AddChannels(x.Controls, "VRM|MOS");
        }
        else
        {
            x.Voltages.AddRange([new("Vcore", 0), new("+5V", 1, 20, 10), new("+3.3V", 3, 34, 34),
                new("+12V", 4, 110, 10), new("CPU Input Auxiliary", 5, 1, 1),
                new("CPU System Agent", 13, 1, 1), new("+5V Standby", 14, 235, 100)]);
            AddChannels(x.Fans, "Chassis #3|CPU #1|CPU #2|Chassis #1|Chassis #2|Chassis #4|Chassis #5");
            AddChannels(x.Controls, "Chassis #3|CPU #1|CPU #2|Chassis #1|Chassis #2|Chassis #4|Chassis #5");
            x.Temperatures.AddRange([new("CPU Core", 0), new("Motherboard", 2), new("External #1", 3),
                new("External #2", 4), new("External #3", 5)]);
        }
        return x;
    }
}
