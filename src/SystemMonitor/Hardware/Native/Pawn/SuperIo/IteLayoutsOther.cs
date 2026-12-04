// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
namespace SystemMonitor.Hardware.Native.Pawn.SuperIo;

internal static partial class IteLayouts
{
    private static bool MatchAASRock5(string model) => model == "*";
    private static bool MatchADFI6(string model) => model == "LP_BI_P45_T2RS_Elite";
    private static bool MatchADFI7(string model) => model == "LP_DK_P55_T3EH9";
    private static bool MatchADFI8(string model) => model == "*";
    private static bool MatchBECS6(string model) => model == "A890GXM_A";
    private static bool MatchBECS7(string model) => model == "*";
    private static bool MatchBBiostar50(string model) => model == "B660GTN";
    private static bool MatchBBiostar51(string model) => model == "X670E_Valkyrie";
    private static bool MatchBBiostar52(string model) => model == "*";
    private static bool MatchBShuttle53(string model) => model == "FH67";
    private static bool MatchBShuttle54(string model) => model == "*";
    private static SuperIoLayout CreateAASRock5(IteChip chip, string model)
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
        return x;
    }
    private static SuperIoLayout CreateADFI6(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("CPU Termination", 1));
        x.Voltages.Add(V("+3.3V", 2));
        x.Voltages.Add(V("+5V", 3, 6.8f, 10));
        x.Voltages.Add(V("+12V", 4, 30, 10));
        x.Voltages.Add(V("Northbridge Core", 5));
        x.Voltages.Add(V("DIMM", 6));
        x.Voltages.Add(V("+5VSB", 7, 6.8f, 10));
        x.Voltages.Add(V("CMOS Battery", 8));
        x.Temperatures.Add(new SuperIoChannel("CPU", 0));
        x.Temperatures.Add(new SuperIoChannel("System", 1));
        x.Temperatures.Add(new SuperIoChannel("Chipset", 2));
        x.Fans.Add(new SuperIoChannel("Fan #1", 0));
        x.Fans.Add(new SuperIoChannel("Fan #2", 1));
        x.Fans.Add(new SuperIoChannel("Fan #3", 2));
        return x;
    }
    private static SuperIoLayout CreateADFI7(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("CPU Termination", 1));
        x.Voltages.Add(V("+3.3V", 2));
        x.Voltages.Add(V("+5V", 3, 6.8f, 10));
        x.Voltages.Add(V("+12V", 4, 30, 10));
        x.Voltages.Add(V("Phase Locked Loop", 5));
        x.Voltages.Add(V("DIMM", 6));
        x.Voltages.Add(V("+5VSB", 7, 6.8f, 10));
        x.Voltages.Add(V("CMOS Battery", 8));
        x.Temperatures.Add(new SuperIoChannel("Chipset", 0));
        x.Temperatures.Add(new SuperIoChannel("CPU PWM", 1));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Fans.Add(new SuperIoChannel("Fan #1", 0));
        x.Fans.Add(new SuperIoChannel("Fan #2", 1));
        x.Fans.Add(new SuperIoChannel("Fan #3", 2));
        return x;
    }
    private static SuperIoLayout CreateADFI8(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("CPU Termination", 1, true));
        x.Voltages.Add(V("+3.3V", 2, true));
        x.Voltages.Add(V("+5V", 3, 6.8f, 10, 0, true));
        x.Voltages.Add(V("+12V", 4, 30, 10, 0, true));
        x.Voltages.Add(V("Voltage #6", 5, true));
        x.Voltages.Add(V("DIMM", 6, true));
        x.Voltages.Add(V("+5VSB", 7, 6.8f, 10, 0, true));
        x.Voltages.Add(V("CMOS Battery", 8));
        for (int i = 0; i < chip.Temperatures; i++)
        x.Temperatures.Add(new SuperIoChannel("Temperature #" + (i + 1), i));
        for (int i = 0; i < chip.Fans; i++)
        x.Fans.Add(new SuperIoChannel("Fan #" + (i + 1), i));
        for (int i = 0; i < chip.Controls; i++)
        x.Controls.Add(new SuperIoChannel("Fan #" + (i + 1), i));
        return x;
    }
    private static SuperIoLayout CreateBECS6(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("DIMM", 1));
        x.Voltages.Add(V("Northbridge", 2));
        x.Voltages.Add(V("AVCC", 3, 10, 10));
        x.Voltages.Add(V("+3V Standby", 7, 10, 10));
        x.Voltages.Add(V("CMOS Battery", 8, 10, 10));
        x.Temperatures.Add(new SuperIoChannel("CPU", 0));
        x.Temperatures.Add(new SuperIoChannel("System", 1));
        x.Temperatures.Add(new SuperIoChannel("Northbridge", 2));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan", 1));
        x.Fans.Add(new SuperIoChannel("Power Fan", 2));
        return x;
    }
    private static SuperIoLayout CreateBECS7(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Voltage #1", 0, true));
        x.Voltages.Add(V("Voltage #2", 1, true));
        x.Voltages.Add(V("Voltage #3", 2, true));
        x.Voltages.Add(V("AVCC", 3, 10, 10, 0, true));
        x.Voltages.Add(V("Voltage #5", 4, true));
        x.Voltages.Add(V("Voltage #6", 5, true));
        x.Voltages.Add(V("Voltage #7", 6, true));
        x.Voltages.Add(V("+3V Standby", 7, 10, 10, 0, true));
        x.Voltages.Add(V("CMOS Battery", 8, 10, 10));
        for (int i = 0; i < chip.Temperatures; i++)
        x.Temperatures.Add(new SuperIoChannel("Temperature #" + (i + 1), i));
        for (int i = 0; i < chip.Fans; i++)
        x.Fans.Add(new SuperIoChannel("Fan #" + (i + 1), i));
        for (int i = 0; i < chip.Controls; i++)
        x.Controls.Add(new SuperIoChannel("Fan #" + (i + 1), i));
        return x;
    }
    private static SuperIoLayout CreateBBiostar50(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0, 0, 1));
        x.Voltages.Add(V("DIMM", 1, 0, 1));
        x.Voltages.Add(V("+12V", 2, 5, 1));
        x.Voltages.Add(V("+5V", 3, 147, 100));
        x.Voltages.Add(V("CMOS Battery", 8, 10, 10));
        x.Temperatures.Add(new SuperIoChannel("System 1", 0));
        x.Temperatures.Add(new SuperIoChannel("System 2", 1));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 1));
        x.Fans.Add(new SuperIoChannel("CPU Optional fan", 2));
        x.Fans.Add(new SuperIoChannel("System Fan", 4));
        x.Controls.Add(new SuperIoChannel("CPU Fan", 1));
        x.Controls.Add(new SuperIoChannel("CPU Optional Fan", 2));
        x.Controls.Add(new SuperIoChannel("System Fan", 4));
        return x;
    }
    private static SuperIoLayout CreateBBiostar51(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("DIMM", 1));
        x.Voltages.Add(V("+12V", 2, 10, 2));
        x.Voltages.Add(V("Voltage #4", 3, true));
        x.Voltages.Add(V("Voltage #5", 4));
        x.Voltages.Add(V("VDDP", 5));
        x.Voltages.Add(V("VSOC", 6));
        x.Temperatures.Add(new SuperIoChannel("CPU", 0));
        x.Temperatures.Add(new SuperIoChannel("VRM", 1));
        x.Temperatures.Add(new SuperIoChannel("System", 2));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("CPU Optional Fan", 1));
        for (int i = 2; i < chip.Fans; i++)
        x.Fans.Add(new SuperIoChannel($"System Fan #{i - 1}", i));
        x.Controls.Add(new SuperIoChannel("CPU Fan", 0));
        x.Controls.Add(new SuperIoChannel("CPU Optional Fan", 1));
        for (int i = 2; i < chip.Controls; i++)
        x.Controls.Add(new SuperIoChannel($"System Fan #{i - 1}", i));
        return x;
    }
    private static SuperIoLayout CreateBBiostar52(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Voltage #1", 0, true));
        x.Voltages.Add(V("Voltage #2", 1, true));
        x.Voltages.Add(V("Voltage #3", 2, true));
        x.Voltages.Add(V("Voltage #4", 3, true));
        x.Voltages.Add(V("Voltage #5", 4, true));
        x.Voltages.Add(V("Voltage #6", 5, true));
        x.Voltages.Add(V("Voltage #7", 6, true));
        x.Voltages.Add(V("+3V Standby", 7, 10, 10, 0, true));
        x.Voltages.Add(V("CMOS Battery", 8, 10, 10));
        for (int i = 0; i < chip.Temperatures; i++)
        x.Temperatures.Add(new SuperIoChannel("Temperature #" + (i + 1), i));
        for (int i = 0; i < chip.Fans; i++)
        x.Fans.Add(new SuperIoChannel("Fan #" + (i + 1), i));
        for (int i = 0; i < chip.Controls; i++)
        x.Controls.Add(new SuperIoChannel("Fan #" + (i + 1), i));
        return x;
    }
    private static SuperIoLayout CreateBShuttle53(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("DIMM", 1));
        x.Voltages.Add(V("PCH VCCIO", 2));
        x.Voltages.Add(V("CPU VCCIO", 3));
        x.Voltages.Add(V("Graphics", 4));
        x.Voltages.Add(V("+3V Standby", 7, 10, 10));
        x.Voltages.Add(V("CMOS Battery", 8, 10, 10));
        x.Temperatures.Add(new SuperIoChannel("System", 0));
        x.Temperatures.Add(new SuperIoChannel("CPU", 1));
        x.Fans.Add(new SuperIoChannel("Fan #1", 0));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 1));
        return x;
    }
    private static SuperIoLayout CreateBShuttle54(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Voltage #1", 0, true));
        x.Voltages.Add(V("Voltage #2", 1, true));
        x.Voltages.Add(V("Voltage #3", 2, true));
        x.Voltages.Add(V("Voltage #4", 3, true));
        x.Voltages.Add(V("Voltage #5", 4, true));
        x.Voltages.Add(V("Voltage #6", 5, true));
        x.Voltages.Add(V("Voltage #7", 6, true));
        x.Voltages.Add(V("+3V Standby", 7, 10, 10, 0, true));
        x.Voltages.Add(V("CMOS Battery", 8, 10, 10));
        for (int i = 0; i < chip.Temperatures; i++)
        x.Temperatures.Add(new SuperIoChannel("Temperature #" + (i + 1), i));
        for (int i = 0; i < chip.Fans; i++)
        x.Fans.Add(new SuperIoChannel("Fan #" + (i + 1), i));
        for (int i = 0; i < chip.Controls; i++)
        x.Controls.Add(new SuperIoChannel("Fan #" + (i + 1), i));
        return x;
    }
}
