// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
namespace SystemMonitor.Hardware.Native.Pawn.SuperIo;

internal static partial class IteLayouts
{
    private static bool MatchAASUS0(string model) => model == "CROSSHAIR_III_FORMULA";
    private static bool MatchAASUS1(string model) => model == "M2N_SLI_Deluxe";
    private static bool MatchAASUS2(string model) => model == "M4A79XTD_EVO";
    private static bool MatchAASUS3(string model) => model == "*";
    private static bool MatchBASUS0(string model) => model == "PRIME_X370_PRO";
    private static bool MatchBASUS1(string model) => model == "TUF_X470_PLUS_GAMING";
    private static bool MatchBASUS2(string model) => model == "ROG_ZENITH_EXTREME";
    private static bool MatchBASUS3(string model) => model == "ROG_STRIX_X470_I";
    private static bool MatchBASUS4(string model) => model == "TUF_GAMING_B450_PLUS_II";
    private static bool MatchBASUS5(string model) => model == "*";
    private static SuperIoLayout CreateAASUS0(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("CMOS Battery", 8));
        x.Temperatures.Add(new SuperIoChannel("CPU", 0));
        for (int i = 0; i < chip.Fans; i++)
        x.Fans.Add(new SuperIoChannel("Fan #" + (i + 1), i));
        return x;
    }
    private static SuperIoLayout CreateAASUS1(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("+3.3V", 1));
        x.Voltages.Add(V("+5V", 3, 6.8f, 10));
        x.Voltages.Add(V("+12V", 4, 30, 10));
        x.Voltages.Add(V("+5VSB", 7, 6.8f, 10));
        x.Voltages.Add(V("CMOS Battery", 8));
        x.Temperatures.Add(new SuperIoChannel("CPU", 0));
        x.Temperatures.Add(new SuperIoChannel("Motherboard", 1));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("Chassis Fan #1", 1));
        x.Fans.Add(new SuperIoChannel("Power Fan", 2));
        return x;
    }
    private static SuperIoLayout CreateAASUS2(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("+5V", 3, 6.8f, 10));
        x.Voltages.Add(V("CMOS Battery", 8));
        x.Temperatures.Add(new SuperIoChannel("CPU", 0));
        x.Temperatures.Add(new SuperIoChannel("Motherboard", 1));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("Chassis Fan #1", 1));
        x.Fans.Add(new SuperIoChannel("Chassis Fan #2", 2));
        return x;
    }
    private static SuperIoLayout CreateAASUS3(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("Voltage #2", 1, true));
        x.Voltages.Add(V("Voltage #3", 2, true));
        x.Voltages.Add(V("Voltage #4", 3, true));
        x.Voltages.Add(V("Voltage #5", 4, true));
        x.Voltages.Add(V("Voltage #6", 5, true));
        x.Voltages.Add(V("Voltage #7", 6, true));
        x.Voltages.Add(V("Voltage #8", 7, true));
        x.Voltages.Add(V("CMOS Battery", 8));
        for (int i = 0; i < chip.Temperatures; i++)
        x.Temperatures.Add(new SuperIoChannel("Temperature #" + (i + 1), i));
        for (int i = 0; i < chip.Fans; i++)
        x.Fans.Add(new SuperIoChannel("Fan #" + (i + 1), i));
        for (int i = 0; i < chip.Controls; i++)
        x.Controls.Add(new SuperIoChannel("Fan #" + (i + 1), i));
        return x;
    }
    private static SuperIoLayout CreateBASUS0(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("Southbridge 2.5V", 1));
        x.Voltages.Add(V("+12V", 2, 5, 1));
        x.Voltages.Add(V("+5V", 3, 1.5f, 1));
        x.Voltages.Add(V("Voltage #4", 4, true));
        x.Voltages.Add(V("Voltage #6", 5, true));
        x.Voltages.Add(V("Voltage #7", 6, true));
        x.Voltages.Add(V("+3.3V", 7, 10, 10));
        x.Voltages.Add(V("CMOS Battery", 8, 10, 10));
        x.Voltages.Add(V("Voltage #10", 9, true));
        x.Temperatures.Add(new SuperIoChannel("CPU", 0));
        x.Temperatures.Add(new SuperIoChannel("Motherboard", 1));
        x.Temperatures.Add(new SuperIoChannel("VRM", 2));
        for (int i = 3; i < chip.Temperatures; i++)
        x.Temperatures.Add(new SuperIoChannel("Temperature #" + (i + 1), i));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("Chassis Fan #1", 1));
        x.Fans.Add(new SuperIoChannel("Chassis Fan #2", 2));
        x.Fans.Add(new SuperIoChannel("AIO Pump", 3));
        x.Fans.Add(new SuperIoChannel("CPU Optional Fan", 4));
        x.Fans.Add(new SuperIoChannel("Water Pump", 5));
        for (int i = 6; i < chip.Fans; i++)
        x.Fans.Add(new SuperIoChannel("Fan #" + (i + 1), i));
        for (int i = 0; i < chip.Controls; i++)
        x.Controls.Add(new SuperIoChannel("Fan #" + (i + 1), i));
        return x;
    }
    private static SuperIoLayout CreateBASUS1(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("Southbridge 2.5V", 1));
        x.Voltages.Add(V("+12V", 2, 5, 1));
        x.Voltages.Add(V("+5V", 3, 1.5f, 1));
        x.Voltages.Add(V("Voltage #4", 4, true));
        x.Voltages.Add(V("Voltage #6", 5, true));
        x.Voltages.Add(V("Voltage #7", 6, true));
        x.Voltages.Add(V("+3.3V", 7, 10, 10));
        x.Voltages.Add(V("CMOS Battery", 8, 10, 10));
        x.Voltages.Add(V("Voltage #10", 9, true));
        x.Temperatures.Add(new SuperIoChannel("CPU", 0));
        x.Temperatures.Add(new SuperIoChannel("Motherboard", 1));
        x.Temperatures.Add(new SuperIoChannel("PCH", 2));
        for (int i = 3; i < chip.Temperatures; i++)
        x.Temperatures.Add(new SuperIoChannel("Temperature #" + (i + 1), i));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        for (int i = 1; i < chip.Fans; i++)
        x.Fans.Add(new SuperIoChannel("Fan #" + (i + 1), i));
        for (int i = 0; i < chip.Controls; i++)
        x.Controls.Add(new SuperIoChannel("Fan #" + (i + 1), i));
        return x;
    }
    private static SuperIoLayout CreateBASUS2(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0, 10, 10));
        x.Voltages.Add(V("DIMM A/B", 1, 10, 10));
        x.Voltages.Add(V("+12V", 2, 5, 1));
        x.Voltages.Add(V("+5V", 3, 1.5f, 1));
        x.Voltages.Add(V("Southbridge 1.05V", 4, 10, 10));
        x.Voltages.Add(V("DIMM C/D", 5, 10, 10));
        x.Voltages.Add(V("Phase Locked Loop", 6, 10, 10));
        x.Voltages.Add(V("+3.3V", 7, 10, 10));
        x.Voltages.Add(V("CMOS Battery", 8, 10, 10));
        x.Temperatures.Add(new SuperIoChannel("CPU", 0));
        x.Temperatures.Add(new SuperIoChannel("Motherboard", 1));
        x.Temperatures.Add(new SuperIoChannel("CPU Socket", 2));
        x.Temperatures.Add(new SuperIoChannel("Temperature #4", 3));
        x.Temperatures.Add(new SuperIoChannel("Temperature #5", 4));
        x.Temperatures.Add(new SuperIoChannel("VRM", 5));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("Chassis Fan #1", 1));
        x.Fans.Add(new SuperIoChannel("Chassis Fan #2", 2));
        x.Fans.Add(new SuperIoChannel("High Amp Fan", 3));
        x.Fans.Add(new SuperIoChannel("Fan 5", 4));
        x.Fans.Add(new SuperIoChannel("Fan 6", 5));
        for (int i = 0; i < chip.Controls; i++)
        x.Controls.Add(new SuperIoChannel("Fan #" + (i + 1), i));
        return x;
    }
    private static SuperIoLayout CreateBASUS3(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("Southbridge 2.5V", 1));
        x.Voltages.Add(V("+12V", 2, 5, 1));
        x.Voltages.Add(V("+5V", 3, 1.5f, 1));
        x.Voltages.Add(V("+3.3V", 7, 10, 10));
        x.Voltages.Add(V("CMOS Battery", 8, 10, 10));
        x.Temperatures.Add(new SuperIoChannel("CPU", 0));
        x.Temperatures.Add(new SuperIoChannel("Motherboard", 1));
        x.Temperatures.Add(new SuperIoChannel("Thermistor Sensor", 2));
        x.Temperatures.Add(new SuperIoChannel("PCIe x16", 3));
        x.Temperatures.Add(new SuperIoChannel("VRM", 4));
        x.Temperatures.Add(new SuperIoChannel("Temperature #6", 5));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("Chassis Fan #1", 1));
        x.Fans.Add(new SuperIoChannel("Chassis Fan #2", 2));
        for (int i = 0; i < chip.Controls; i++)
        x.Controls.Add(new SuperIoChannel("Fan #" + i, i));
        return x;
    }
    private static SuperIoLayout CreateBASUS4(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("Vccp2", 1));
        x.Voltages.Add(V("+12V", 2, 5, 1));
        x.Voltages.Add(V("+5V", 3, 1.5f, 1));
        x.Voltages.Add(V("Voltage #5", 4, true));
        x.Voltages.Add(V("Voltage #6", 5, true));
        x.Voltages.Add(V("Voltage #7", 6, true));
        x.Voltages.Add(V("3VSB", 7, 10, 10));
        x.Voltages.Add(V("VBat", 8, 10, 10));
        x.Temperatures.Add(new SuperIoChannel("CPU", 0));
        x.Temperatures.Add(new SuperIoChannel("Motherboard", 1));
        x.Temperatures.Add(new SuperIoChannel("Temperature #3", 2));
        x.Temperatures.Add(new SuperIoChannel("Temperature #4", 3));
        x.Temperatures.Add(new SuperIoChannel("Temperature #5", 4));
        x.Temperatures.Add(new SuperIoChannel("Temperature #6", 5));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("Chassis Fan #1", 1));
        x.Fans.Add(new SuperIoChannel("Chassis Fan #2", 2));
        x.Fans.Add(new SuperIoChannel("Chassis Fan #3", 3));
        x.Fans.Add(new SuperIoChannel("AIO Pump", 5));
        x.Controls.Add(new SuperIoChannel("CPU Fan Control", 0));
        x.Controls.Add(new SuperIoChannel("Chassis Fan #1 Control", 1));
        x.Controls.Add(new SuperIoChannel("Chassis Fan #2 Control", 2));
        x.Controls.Add(new SuperIoChannel("Chassis Fan #3 Control", 3));
        x.Controls.Add(new SuperIoChannel("AIO Pump Control", 5));
        return x;
    }
    private static SuperIoLayout CreateBASUS5(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("Voltage #2", 1, true));
        x.Voltages.Add(V("Voltage #3", 2, true));
        x.Voltages.Add(V("Voltage #4", 3, true));
        x.Voltages.Add(V("Voltage #5", 4, true));
        x.Voltages.Add(V("Voltage #6", 5, true));
        x.Voltages.Add(V("Voltage #7", 6, true));
        x.Voltages.Add(V("Voltage #8", 7, true));
        x.Voltages.Add(V("CMOS Battery", 8));
        for (int i = 0; i < chip.Temperatures; i++)
        x.Temperatures.Add(new SuperIoChannel("Temperature #" + (i + 1), i));
        for (int i = 0; i < chip.Fans; i++)
        x.Fans.Add(new SuperIoChannel("Fan #" + (i + 1), i));
        for (int i = 0; i < chip.Controls; i++)
        x.Controls.Add(new SuperIoChannel("Fan #" + (i + 1), i));
        return x;
    }
}
