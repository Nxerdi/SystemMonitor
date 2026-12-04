// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
namespace SystemMonitor.Hardware.Native.Pawn.SuperIo;

internal static partial class WinbondFintekLayouts
{
    public static SuperIoLayout For(FintekChip chip, BoardIdentity board)
    {
        var x = new SuperIoLayout();
        if (chip.Id == "f71858")
        {
            x.Voltages.AddRange([new("VCC3V", 0, 150, 150), new("VSB3V", 1, 150, 150),
                new("Battery", 2, 150, 150)]);
            AddGenericTemperaturesAndFans(x, chip);
            return x;
        }
        string maker = board.Manufacturer;
        string product = board.Product;
        bool evga = maker.StartsWith("EVGA", StringComparison.OrdinalIgnoreCase);
        bool msi = maker.Equals("MSI", StringComparison.OrdinalIgnoreCase) ||
            maker.StartsWith("Micro-Star International", StringComparison.OrdinalIgnoreCase);
        if (evga && chip.Id == "f71882" &&
            (product.Equals("X58 SLI Classified", StringComparison.OrdinalIgnoreCase) ||
             product.Equals("132-BL-E758", StringComparison.OrdinalIgnoreCase)))
        {
            x.Voltages.AddRange([new("VCC3V", 0, 150, 150), new("Vcore", 1, 47, 100),
                new("DIMM", 2, 47, 100), new("CPU Termination", 3, 24, 100),
                new("IOH Vcore", 4, 24, 100), new("+5V", 5, 51, 12),
                new("+12V", 6, 56, 6.8), new("+3V Standby", 7, 150, 150),
                new("CMOS Battery", 8, 150, 150)]);
            x.Temperatures.AddRange([new("CPU", 0), new("VREG", 1), new("System", 2)]);
            x.Fans.AddRange([new("CPU Fan", 0), new("Power Fan", 1), new("Chassis Fan", 2)]);
            if (product.Equals("132-BL-E758", StringComparison.OrdinalIgnoreCase))
            {
                x.Fans.Add(new("Chipset Fan", 3));
                x.Controls.AddRange([new("CPU Fan", 0), new("Power Fan", 1),
                    new("Chassis Fan", 2), new("Chipset Fan", 3)]);
            }
            return x;
        }
        if (msi && chip.Id == "f71889ad" &&
            (product.StartsWith("Z77A-GD55", StringComparison.OrdinalIgnoreCase) ||
             product.StartsWith("Z77A-GD80", StringComparison.OrdinalIgnoreCase) ||
             product.StartsWith("Z68A-GD80", StringComparison.OrdinalIgnoreCase) ||
             product.StartsWith("P67A-GD80", StringComparison.OrdinalIgnoreCase)))
        {
            x.Voltages.AddRange([new("VCC3V", 0, 150, 150), new("Vcore", 1), new("iGPU", 2),
                new("+5V", 3, 20, 4.7), new("+12V", 4, 68, 6.8),
                new("DIMM", 5, 150, 150), new("CPU I/O", 6),
                new("+3.3V", 7, 150, 150), new("CMOS Battery", 8, 150, 150)]);
            x.Temperatures.AddRange([new("CPU", 0), new("Probe", 1), new("System", 2)]);
            x.Fans.Add(new("CPU Fan", 0));
            x.Controls.Add(new("CPU Fan", 0));
            for (int i = 1; i < chip.Fans; i++) x.Fans.Add(new($"System Fan #{i}", i));
            for (int i = 1; i < chip.Controls; i++) x.Controls.Add(new($"System Fan #{i}", i));
            return x;
        }
        x.Voltages.AddRange([new("VCC3V", 0, 150, 150), new("Vcore", 1)]);
        for (int i = 2; i <= 5; i++) x.Voltages.Add(new($"Voltage #{i + 1}", i, Hidden: true));
        if (chip.Id != "f71808e") x.Voltages.Add(new("Voltage #7", 6, Hidden: true));
        x.Voltages.AddRange([new("VSB3V", 7, 150, 150), new("CMOS Battery", 8, 150, 150)]);
        AddGenericTemperaturesAndFans(x, chip);
        if (msi)
            for (int i = 0; i < chip.Controls; i++) x.Controls.Add(new($"Fan Control #{i + 1}", i));
        else
            for (int i = 0; i < chip.Controls; i++) x.Controls.Add(new($"Fan #{i + 1}", i));
        return x;
    }

    private static void AddGenericTemperaturesAndFans(SuperIoLayout x, FintekChip chip)
    {
        for (int i = 0; i < chip.Temperatures; i++) x.Temperatures.Add(new($"Temperature #{i + 1}", i));
        for (int i = 0; i < chip.Fans; i++) x.Fans.Add(new($"Fan #{i + 1}", i));
    }
}
