// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
namespace SystemMonitor.Hardware.Native.Pawn.SuperIo;

internal static class OtherLayouts
{
    public static bool TryGet(NuvotonChip chip, BoardIdentity board, out SuperIoLayout layout)
    {
        if (chip.Id == "nct610xd" && board.Manufacturer.StartsWith("Supermicro", StringComparison.OrdinalIgnoreCase) &&
            board.Product.Equals("X11SWN-E", StringComparison.OrdinalIgnoreCase))
        {
            layout = new SuperIoLayout();
            layout.Voltages.AddRange([new("Vcore", 0), new("+12V", 1, 94, 10.25),
                new("AVSB", 2, 34, 34), new("3VCC", 3, 34, 34), new("+5V", 4, 14, 8.2),
                new("VDIMM", 5), new("3VSB", 6, 34, 34), new("VBat", 7, 34, 34)]);
            layout.Temperatures.AddRange([new("System", 1), new("Peripheral", 2), new("CPU Core", 4)]);
            layout.Fans.Add(new("Fan #1", 1));
            layout.Controls.Add(new("Fan #1", 1));
            return true;
        }
        layout = null!;
        return false;
    }
}
