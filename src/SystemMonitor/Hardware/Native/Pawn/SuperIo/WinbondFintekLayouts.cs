// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
namespace SystemMonitor.Hardware.Native.Pawn.SuperIo;

internal static partial class WinbondFintekLayouts
{
    public static SuperIoLayout For(WinbondChip chip, BoardIdentity board)
    {
        var x = new SuperIoLayout();
        if (chip.Id == "w83627hf")
        {
            x.Voltages.AddRange([new("Vcore", 0), new("Voltage #2", 1, Hidden: true),
                new("Voltage #3", 2, Hidden: true), new("AVCC", 3, 34, 51),
                new("Voltage #5", 4, Hidden: true), new("+5VSB", 5, 34, 51),
                new("CMOS Battery", 6)]);
            x.Temperatures.Add(new("CPU", 0));
            return x;
        }
        if (chip.Id is "w83627thf" or "w83687thf") return Default(chip.Voltages, chip.Temperatures, chip.Fans, chip.Controls);
        string maker = board.Manufacturer;
        string product = board.Product;
        bool asrock = maker.Equals("ASRock", StringComparison.OrdinalIgnoreCase);
        bool asus = maker.StartsWith("ASUSTeK", StringComparison.OrdinalIgnoreCase) || maker.StartsWith("ASUS", StringComparison.OrdinalIgnoreCase);
        if (chip.Id == "w83627ehf" && asrock && product.Equals("ASRock AOD790GX/128M", StringComparison.OrdinalIgnoreCase))
        {
            x.Voltages.AddRange([new("Vcore", 0), new("AVCC", 2, 34, 34), new("+3.3V", 4, 10, 10),
                new("+5V", 5, 20, 10), new("+12V", 6, 28, 5), new("+3V Standby", 7, 34, 34),
                new("CMOS Battery", 8, 34, 34)]);
            x.Temperatures.AddRange([new("CPU", 0), new("Motherboard", 2)]);
            x.Fans.AddRange([new("CPU Fan", 0), new("Chassis Fan", 1)]);
        }
        else if (chip.Id != "w83627ehf" && asrock && product.Equals("880GMH/USB3", StringComparison.OrdinalIgnoreCase))
        {
            x.Voltages.AddRange([new("Vcore", 0), new("+3.3V", 3, 34, 34),
                new("+5V", 5, 15, 7.5), new("+12V", 6, 56, 10),
                new("+3V Standby", 7, 34, 34), new("CMOS Battery", 8, 34, 34)]);
            x.Temperatures.AddRange([new("CPU", 0), new("Motherboard", 2)]);
            x.Fans.AddRange([new("Chassis Fan", 0), new("CPU Fan", 1), new("Power Fan", 2)]);
        }
        else if (chip.Id != "w83627ehf" && asus && (product.Equals("P6T", StringComparison.OrdinalIgnoreCase) ||
            product.Equals("P6X58D-E", StringComparison.OrdinalIgnoreCase) ||
            product.Equals("Rampage II GENE", StringComparison.OrdinalIgnoreCase) ||
            product.Equals("Rampage Extreme", StringComparison.OrdinalIgnoreCase)))
        {
            bool extreme = product.Equals("Rampage Extreme", StringComparison.OrdinalIgnoreCase);
            x.Voltages.AddRange([new("Vcore", 0), new("+12V", 1, extreme ? 12 : 11.5, extreme ? 2 : 1.91),
                new("AVCC", 2, 34, 34), new("+3.3V", 3, 34, 34), new("+5V", 4, 15, 7.5),
                new("+3V Standby", 7, 34, 34), new("CMOS Battery", 8, 34, 34)]);
            x.Temperatures.AddRange([new("CPU", 0), new("Motherboard", 2)]);
            x.Fans.AddRange([new("Chassis Fan #1", 0), new("CPU Fan", 1), new("Power Fan", 2),
                new("Chassis Fan #2", 3), new("Chassis Fan #3", 4)]);
        }
        else
        {
            x.Voltages.AddRange([new("Vcore", 0), new("Voltage #2", 1, Hidden: true),
                new("AVCC", 2, 34, 34), new("+3.3V", 3, 34, 34),
                new("Voltage #5", 4, Hidden: true), new("Voltage #6", 5, Hidden: true),
                new("Voltage #7", 6, Hidden: true), new("+3V Standby", 7, 34, 34),
                new("CMOS Battery", 8, 34, 34)]);
            if (chip.Id == "w83627ehf") x.Voltages.Add(new("Voltage #10", 9, Hidden: true));
            x.Temperatures.AddRange([new("CPU", 0), new("Auxiliary", 1), new("System", 2)]);
            x.Fans.AddRange([new("System Fan", 0), new("CPU Fan", 1), new("Auxiliary Fan", 2),
                new("CPU Fan #2", 3), new("Auxiliary Fan #2", 4)]);
        }
        x.Controls.AddRange([new("System Fan", 0), new("CPU Fan", 1), new("Auxiliary Fan", 2)]);
        return x;
    }

    public static SuperIoLayout Default(int voltages, int temperatures, int fans, int controls)
    {
        var x = new SuperIoLayout();
        for (int i = 0; i < voltages; i++) x.Voltages.Add(new($"Voltage #{i + 1}", i, Hidden: true));
        for (int i = 0; i < temperatures; i++) x.Temperatures.Add(new($"Temperature #{i + 1}", i));
        for (int i = 0; i < fans; i++) x.Fans.Add(new($"Fan #{i + 1}", i));
        for (int i = 0; i < controls; i++) x.Controls.Add(new($"Fan #{i + 1}", i));
        return x;
    }
}
