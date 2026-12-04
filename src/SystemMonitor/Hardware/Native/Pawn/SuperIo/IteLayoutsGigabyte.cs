// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
namespace SystemMonitor.Hardware.Native.Pawn.SuperIo;

internal static partial class IteLayouts
{
    private static bool MatchAGigabyte9(string model) => model == "_965P_S3";
    private static bool MatchAGigabyte10(string model) => model == "EP45_DS3R" || model == "EP45_UD3R" || model == "X38_DS5";
    private static bool MatchAGigabyte11(string model) => model == "EX58_EXTREME";
    private static bool MatchAGigabyte12(string model) => model == "P35_DS3" || model == "P35_DS3L";
    private static bool MatchAGigabyte13(string model) => model == "P55_UD4" || model == "P55A_UD3" || model == "P55M_UD4" || model == "H55_USB3" || model == "EX58_UD3R";
    private static bool MatchAGigabyte14(string model) => model == "H55N_USB3";
    private static bool MatchAGigabyte15(string model) => model == "G41M_COMBO" || model == "G41MT_S2" || model == "G41MT_S2P";
    private static bool MatchAGigabyte16(string model) => model == "_970A_UD3";
    private static bool MatchAGigabyte17(string model) => model == "MA770T_UD3" || model == "MA770T_UD3P" || model == "MA790X_UD3P";
    private static bool MatchAGigabyte18(string model) => model == "MA78LM_S2H";
    private static bool MatchAGigabyte19(string model) => model == "MA790X_DS4";
    private static bool MatchAGigabyte20(string model) => model == "MA785GM_US2H" || model == "MA785GMT_UD2H";
    private static bool MatchAGigabyte21(string model) => model == "X58A_UD3R";
    private static bool MatchAGigabyte22(string model) => model == "*";
    private static bool MatchBGigabyte8(string model) => model == "H61M_DS2_REV_1_2" || model == "H61M_USB3_B3_REV_2_0";
    private static bool MatchBGigabyte9(string model) => model == "H67A_UD3H_B3" || model == "H67A_USB3_B3";
    private static bool MatchBGigabyte10(string model) => model == "B75M_D3H";
    private static bool MatchBGigabyte11(string model) => model == "_970A_DS3P";
    private static bool MatchBGigabyte12(string model) => model == "H81M_HD3";
    private static bool MatchBGigabyte13(string model) => model == "H97_D3H";
    private static bool MatchBGigabyte14(string model) => model == "Z170N_WIFI";
    private static bool MatchBGigabyte15(string model) => model == "AX370_Gaming_K7" || model == "AX370_Gaming_5" || model == "AB350_Gaming_3";
    private static bool MatchBGigabyte16(string model) => model == "X399_AORUS_Gaming_7";
    private static bool MatchBGigabyte17(string model) => model == "B450_AORUS_PRO";
    private static bool MatchBGigabyte18(string model) => model == "B450_GAMING_X" || model == "B450_AORUS_ELITE" || model == "B450M_AORUS_ELITE";
    private static bool MatchBGigabyte19(string model) => model == "B450M_GAMING" || model == "B450_AORUS_M";
    private static bool MatchBGigabyte20(string model) => model == "B450_I_AORUS_PRO_WIFI" || model == "B450M_DS3H" || model == "B450M_S2H" || model == "B450M_H" || model == "B450M_K";
    private static bool MatchBGigabyte21(string model) => model == "X470_AORUS_GAMING_7_WIFI";
    private static bool MatchBGigabyte22(string model) => model == "B560M_AORUS_ELITE" || model == "B560M_AORUS_PRO" || model == "B560M_AORUS_PRO_AX" || model == "B560I_AORUS_PRO_AX";
    private static bool MatchBGigabyte23(string model) => model == "B650_EAGLE_AX" || model == "B650_AORUS_ELITE" || model == "B650_AORUS_ELITE_AX" || model == "B650_AORUS_ELITE_V2" || model == "B650_AORUS_ELITE_AX_V2" || model == "B650_AORUS_ELITE_AX_ICE" || model == "B650_GAMING_X_AX" || model == "B650E_AORUS_ELITE_AX_ICE" || model == "B650M_AORUS_PRO" || model == "B650M_AORUS_PRO_AX" || model == "B650M_AORUS_ELITE" || model == "B650M_AORUS_ELITE_AX";
    private static bool MatchBGigabyte24(string model) => model == "B650I_AX";
    private static bool MatchBGigabyte25(string model) => model == "A320M_S2H_CF";
    private static bool MatchBGigabyte26(string model) => model == "B360M_H";
    private static bool MatchBGigabyte27(string model) => model == "B360_AORUS_GAMING_3_WIFI_CF";
    private static bool MatchBGigabyte28(string model) => model == "X570_AORUS_MASTER" || model == "X570_AORUS_ULTRA";
    private static bool MatchBGigabyte29(string model) => model == "X570_AORUS_PRO";
    private static bool MatchBGigabyte30(string model) => model == "X570_GAMING_X";
    private static bool MatchBGigabyte31(string model) => model == "Z390_M_GAMING" || model == "Z390_AORUS_ULTRA" || model == "Z390_UD";
    private static bool MatchBGigabyte32(string model) => model == "Z390_AORUS_PRO";
    private static bool MatchBGigabyte33(string model) => model == "Z790_UD" || model == "Z790_UD_AC";
    private static bool MatchBGigabyte34(string model) => model == "Z790_GAMING_X" || model == "Z790_GAMING_X_AX";
    private static bool MatchBGigabyte35(string model) => model == "Z790_AORUS_PRO_X" || model == "Z690_AORUS_PRO" || model == "Z690_AORUS_ULTRA" || model == "Z690_AORUS_MASTER";
    private static bool MatchBGigabyte36(string model) => model == "X870_AORUS_ELITE_WIFI7" || model == "X870_AORUS_ELITE_WIFI7_ICE";
    private static bool MatchBGigabyte37(string model) => model == "Z690_GAMING_X_DDR4";
    private static bool MatchBGigabyte38(string model) => model == "Z68A_D3H_B3";
    private static bool MatchBGigabyte39(string model) => model == "P67A_UD3_B3" || model == "P67A_UD3R_B3" || model == "P67A_UD4_B3" || model == "Z68AP_D3" || model == "Z68X_UD3H_B3" || model == "Z68XP_UD3R";
    private static bool MatchBGigabyte40(string model) => model == "Z68X_UD7_B3";
    private static bool MatchBGigabyte41(string model) => model == "X79_UD3";
    private static bool MatchBGigabyte42(string model) => model == "B550_AORUS_MASTER" || model == "B550_AORUS_PRO" || model == "B550_AORUS_PRO_AC" || model == "B550_AORUS_PRO_AX" || model == "B550_VISION_D";
    private static bool MatchBGigabyte43(string model) => model == "B550_AORUS_ELITE" || model == "B550_AORUS_ELITE_AX" || model == "B550_GAMING_X" || model == "B550_UD_AC" || model == "B550M_AORUS_PRO" || model == "B550M_AORUS_PRO_AX";
    private static bool MatchBGigabyte44(string model) => model == "B550I_AORUS_PRO_AX" || model == "B550M_AORUS_ELITE" || model == "B550M_GAMING" || model == "B550M_DS3H" || model == "B550M_DS3H_AC" || model == "B550M_S2H" || model == "B550M_H";
    private static bool MatchBGigabyte45(string model) => model == "B660_DS3H_DDR4" || model == "B660_DS3H_AC_DDR4";
    private static bool MatchBGigabyte46(string model) => model == "B660M_DS3H_AX_DDR4";
    private static bool MatchBGigabyte47(string model) => model == "X670E_AORUS_XTREME" || model == "X870E_AORUS_PRO" || model == "X870E_AORUS_PRO_ICE" || model == "X870E_AORUS_XTREME_AI_TOP";
    private static bool MatchBGigabyte48(string model) => model == "X670_AORUS_ELITE_AX";
    private static bool MatchBGigabyte49(string model) => model == "*";
    private static bool MatchCGigabyte0(string model) => model == "X570_AORUS_MASTER" || model == "X570_AORUS_PRO" || model == "X570_AORUS_ULTRA" || model == "B550_AORUS_MASTER" || model == "B550_AORUS_PRO" || model == "B550_AORUS_PRO_AC" || model == "B550_AORUS_PRO_AX" || model == "B550_VISION_D";
    private static bool MatchCGigabyte1(string model) => model == "X470_AORUS_GAMING_7_WIFI";
    private static bool MatchCGigabyte2(string model) => model == "Z390_AORUS_PRO";
    private static bool MatchCGigabyte3(string model) => model == "Z790_AORUS_PRO_X" || model == "Z690_AORUS_PRO" || model == "Z690_AORUS_MASTER";
    private static bool MatchCGigabyte4(string model) => model == "X870E_AORUS_PRO" || model == "X870E_AORUS_PRO_ICE" || model == "X870E_AORUS_XTREME_AI_TOP";
    private static bool MatchCGigabyte5(string model) => model == "X870_AORUS_ELITE_WIFI7" || model == "X870_AORUS_ELITE_WIFI7_ICE";
    private static bool MatchCGigabyte6(string model) => model == "*";
    private static SuperIoLayout CreateAGigabyte9(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("DIMM", 1));
        x.Voltages.Add(V("+3.3V", 2));
        x.Voltages.Add(V("+5V", 3, 6.8f, 10));
        x.Voltages.Add(V("+12V", 7, 24.3f, 8.2f));
        x.Voltages.Add(V("CMOS Battery", 8));
        x.Temperatures.Add(new SuperIoChannel("System", 0));
        x.Temperatures.Add(new SuperIoChannel("CPU", 1));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan", 1));
        return x;
    }
    private static SuperIoLayout CreateAGigabyte10(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("DIMM", 1));
        x.Voltages.Add(V("+3.3V", 2));
        x.Voltages.Add(V("+5V", 3, 6.8f, 10));
        x.Voltages.Add(V("+12V", 7, 24.3f, 8.2f));
        x.Voltages.Add(V("CMOS Battery", 8));
        x.Temperatures.Add(new SuperIoChannel("System", 0));
        x.Temperatures.Add(new SuperIoChannel("CPU", 1));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #2", 1));
        x.Fans.Add(new SuperIoChannel("Power Fan", 2));
        x.Fans.Add(new SuperIoChannel("System Fan #1", 3));
        return x;
    }
    private static SuperIoLayout CreateAGigabyte11(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("DIMM", 1));
        x.Voltages.Add(V("+5V", 3, 6.8f, 10));
        x.Voltages.Add(V("CMOS Battery", 8));
        x.Temperatures.Add(new SuperIoChannel("System", 0));
        x.Temperatures.Add(new SuperIoChannel("CPU", 1));
        x.Temperatures.Add(new SuperIoChannel("Northbridge", 2));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #2", 1));
        x.Fans.Add(new SuperIoChannel("Power Fan", 2));
        x.Fans.Add(new SuperIoChannel("System Fan #1", 3));
        return x;
    }
    private static SuperIoLayout CreateAGigabyte12(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("DIMM", 1));
        x.Voltages.Add(V("+3.3V", 2));
        x.Voltages.Add(V("+5V", 3, 6.8f, 10));
        x.Voltages.Add(V("+12V", 7, 24.3f, 8.2f));
        x.Voltages.Add(V("CMOS Battery", 8));
        x.Temperatures.Add(new SuperIoChannel("System", 0));
        x.Temperatures.Add(new SuperIoChannel("CPU", 1));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #1", 1));
        x.Fans.Add(new SuperIoChannel("System Fan #2", 2));
        x.Fans.Add(new SuperIoChannel("Power Fan", 3));
        return x;
    }
    private static SuperIoLayout CreateAGigabyte13(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("DIMM", 1));
        x.Voltages.Add(V("+3.3V", 2));
        x.Voltages.Add(V("+5V", 3, 6.8f, 10));
        x.Voltages.Add(V("+12V", 5, 24.3f, 8.2f));
        x.Voltages.Add(V("CMOS Battery", 8));
        x.Temperatures.Add(new SuperIoChannel("System", 0));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #2", 1));
        x.Fans.Add(new SuperIoChannel("Power Fan", 2));
        x.Fans.Add(new SuperIoChannel("System Fan #1", 3));
        x.Controls.Add(new SuperIoChannel("CPU Fan", 0));
        x.Controls.Add(new SuperIoChannel("System Fan #2", 1));
        return x;
    }
    private static SuperIoLayout CreateAGigabyte14(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("DIMM", 1));
        x.Voltages.Add(V("+3.3V", 2));
        x.Voltages.Add(V("+5V", 3, 6.8f, 10));
        x.Voltages.Add(V("+12V", 5, 24.3f, 8.2f));
        x.Voltages.Add(V("CMOS Battery", 8));
        x.Temperatures.Add(new SuperIoChannel("System", 0));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan", 1));
        return x;
    }
    private static SuperIoLayout CreateAGigabyte15(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("DIMM", 1));
        x.Voltages.Add(V("+3.3V", 2));
        x.Voltages.Add(V("+5V", 3, 6.8f, 10));
        x.Voltages.Add(V("+12V", 7, 24.3f, 8.2f));
        x.Voltages.Add(V("CMOS Battery", 8));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan", 1));
        return x;
    }
    private static SuperIoLayout CreateAGigabyte16(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("DIMM", 1));
        x.Voltages.Add(V("+3.3V", 2));
        x.Voltages.Add(V("+5V", 3, 6.8f, 10));
        x.Voltages.Add(V("+12V", 4, 24.3f, 8.2f));
        x.Voltages.Add(V("CMOS Battery", 8));
        x.Temperatures.Add(new SuperIoChannel("System", 0));
        x.Temperatures.Add(new SuperIoChannel("CPU", 1));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #1", 1));
        x.Fans.Add(new SuperIoChannel("System Fan #2", 2));
        x.Fans.Add(new SuperIoChannel("Power Fan", 4));
        x.Controls.Add(new SuperIoChannel("PWM #1", 0));
        x.Controls.Add(new SuperIoChannel("PWM #2", 1));
        x.Controls.Add(new SuperIoChannel("PWM #3", 2));
        return x;
    }
    private static SuperIoLayout CreateAGigabyte17(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("DIMM", 1));
        x.Voltages.Add(V("+3.3V", 2));
        x.Voltages.Add(V("+5V", 3, 6.8f, 10));
        x.Voltages.Add(V("+12V", 4, 24.3f, 8.2f));
        x.Voltages.Add(V("CMOS Battery", 8));
        x.Temperatures.Add(new SuperIoChannel("System", 0));
        x.Temperatures.Add(new SuperIoChannel("CPU", 1));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #1", 1));
        x.Fans.Add(new SuperIoChannel("System Fan #2", 2));
        x.Fans.Add(new SuperIoChannel("Power Fan", 3));
        return x;
    }
    private static SuperIoLayout CreateAGigabyte18(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("DIMM", 1));
        x.Voltages.Add(V("+3.3V", 2));
        x.Voltages.Add(V("+5V", 3, 6.8f, 10));
        x.Voltages.Add(V("+12V", 4, 24.3f, 8.2f));
        x.Voltages.Add(V("CMOS Battery", 8));
        x.Temperatures.Add(new SuperIoChannel("System", 0));
        x.Temperatures.Add(new SuperIoChannel("CPU", 1));
        x.Temperatures.Add(new SuperIoChannel("VRM", 2));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #1", 1));
        x.Fans.Add(new SuperIoChannel("System Fan #2", 2));
        x.Fans.Add(new SuperIoChannel("Power Fan", 3));
        return x;
    }
    private static SuperIoLayout CreateAGigabyte19(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("DIMM", 1));
        x.Voltages.Add(V("+3.3V", 2));
        x.Voltages.Add(V("+5V", 3, 6.8f, 10));
        x.Voltages.Add(V("+12V", 4, 24.3f, 8.2f));
        x.Voltages.Add(V("VBat", 8));
        x.Temperatures.Add(new SuperIoChannel("System", 0));
        x.Temperatures.Add(new SuperIoChannel("CPU", 1));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #1", 1));
        x.Fans.Add(new SuperIoChannel("System Fan #2", 2));
        x.Fans.Add(new SuperIoChannel("Power Fan", 4));
        x.Controls.Add(new SuperIoChannel("CPU Fan DC Control", 0));
        x.Controls.Add(new SuperIoChannel("CPU Fan PWM Control", 2));
        x.Controls.Add(new SuperIoChannel("System Fan #1 Control", 1));
        return x;
    }
    private static SuperIoLayout CreateAGigabyte20(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("DIMM", 1));
        x.Voltages.Add(V("+3.3V", 2));
        x.Voltages.Add(V("+5V", 3, 6.8f, 10));
        x.Voltages.Add(V("+12V", 4, 24.3f, 8.2f));
        x.Voltages.Add(V("CMOS Battery", 8));
        x.Temperatures.Add(new SuperIoChannel("System", 0));
        x.Temperatures.Add(new SuperIoChannel("CPU", 1));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan", 1));
        x.Fans.Add(new SuperIoChannel("Northbridge Fan", 2));
        return x;
    }
    private static SuperIoLayout CreateAGigabyte21(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("DIMM", 1));
        x.Voltages.Add(V("+3.3V", 2));
        x.Voltages.Add(V("+5V", 3, 6.8f, 10));
        x.Voltages.Add(V("+12V", 5, 24.3f, 8.2f));
        x.Voltages.Add(V("CMOS Battery", 8));
        x.Temperatures.Add(new SuperIoChannel("System", 0));
        x.Temperatures.Add(new SuperIoChannel("CPU", 1));
        x.Temperatures.Add(new SuperIoChannel("Northbridge", 2));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #2", 1));
        x.Fans.Add(new SuperIoChannel("Power Fan", 2));
        x.Fans.Add(new SuperIoChannel("System Fan #1", 3));
        return x;
    }
    private static SuperIoLayout CreateAGigabyte22(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("DIMM", 1, true));
        x.Voltages.Add(V("+3.3V", 2, true));
        x.Voltages.Add(V("+5V", 3, 6.8f, 10, 0, true));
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
    private static SuperIoLayout CreateBGigabyte8(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("CPU Termination", 0));
        x.Voltages.Add(V("+12V", 2, 30.9f, 10));
        x.Voltages.Add(V("Vcore", 5));
        x.Voltages.Add(V("DIMM", 6));
        x.Voltages.Add(V("+3V Standby", 7, 10, 10));
        x.Voltages.Add(V("CMOS Battery", 8, 10, 10));
        x.Temperatures.Add(new SuperIoChannel("System", 0));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan", 1));
        return x;
    }
    private static SuperIoLayout CreateBGigabyte9(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("CPU Termination", 0));
        x.Voltages.Add(V("+5V", 1, 15, 10));
        x.Voltages.Add(V("+12V", 2, 30.9f, 10));
        x.Voltages.Add(V("Vcore", 5));
        x.Voltages.Add(V("DIMM", 6));
        x.Voltages.Add(V("+3V Standby", 7, 10, 10));
        x.Voltages.Add(V("CMOS Battery", 8, 10, 10));
        x.Temperatures.Add(new SuperIoChannel("System", 0));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #1", 1));
        x.Fans.Add(new SuperIoChannel("Power Fan", 2));
        x.Fans.Add(new SuperIoChannel("System Fan #2", 3));
        return x;
    }
    private static SuperIoLayout CreateBGigabyte10(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("CPU Termination", 0));
        x.Voltages.Add(V("+3.3V", 1, 6.49f, 10));
        x.Voltages.Add(V("+5V", 3, 15, 10));
        x.Voltages.Add(V("+12V", 2, 10, 2));
        x.Voltages.Add(V("iGPU VAXG", 4));
        x.Voltages.Add(V("Vcore", 5));
        x.Voltages.Add(V("DIMM", 6));
        x.Voltages.Add(V("+3V Standby", 7, 10, 10));
        x.Voltages.Add(V("CMOS Battery", 8, 10, 10));
        x.Temperatures.Add(new SuperIoChannel("System", 0));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan", 1));
        x.Controls.Add(new SuperIoChannel("CPU Fan", 2));
        x.Controls.Add(new SuperIoChannel("System Fan", 1));
        return x;
    }
    private static SuperIoLayout CreateBGigabyte11(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("DIMM", 1));
        x.Voltages.Add(V("+12V", 2, 5, 1));
        x.Voltages.Add(V("+5V", 3, 1.5f, 1));
        x.Voltages.Add(V("+3.3V", 4, 6.5f, 10));
        x.Voltages.Add(V("+3V Standby", 7, 10, 10));
        x.Voltages.Add(V("CMOS Battery", 8, 10, 10));
        x.Temperatures.Add(new SuperIoChannel("System", 0));
        x.Temperatures.Add(new SuperIoChannel("CPU Package", 1));
        x.Temperatures.Add(new SuperIoChannel("CPU Cores", 2));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #1", 1));
        x.Fans.Add(new SuperIoChannel("System Fan #2", 2));
        x.Fans.Add(new SuperIoChannel("Power Fan", 4));
        x.Controls.Add(new SuperIoChannel("CPU Fan", 0));
        x.Controls.Add(new SuperIoChannel("System Fan #1", 1));
        x.Controls.Add(new SuperIoChannel("System Fan #2", 2));
        return x;
    }
    private static SuperIoLayout CreateBGigabyte12(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("+3.3V", 1, 6.5f, 10));
        x.Voltages.Add(V("+12V", 2, 5, 1));
        x.Voltages.Add(V("+5V", 3, 1.5f, 1));
        x.Voltages.Add(V("iGPU", 4));
        x.Voltages.Add(V("CPU Input Auxiliary", 5));
        x.Voltages.Add(V("DIMM", 6));
        x.Voltages.Add(V("+3V Standby", 7, 10, 10));
        x.Voltages.Add(V("CMOS Battery", 8, 10, 10));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Temperatures.Add(new SuperIoChannel("System", 0));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan", 1));
        x.Controls.Add(new SuperIoChannel("CPU Fan", 0));
        x.Controls.Add(new SuperIoChannel("System Fan", 1));
        return x;
    }
    private static SuperIoLayout CreateBGigabyte13(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("+3.3V", 1, 6.5f, 10));
        x.Voltages.Add(V("+12V", 2, 5, 1));
        x.Voltages.Add(V("+5V", 3, 1.5f, 1));
        x.Voltages.Add(V("iGPU", 4));
        x.Voltages.Add(V("CPU Input Auxiliary", 5));
        x.Voltages.Add(V("DIMM", 6));
        x.Voltages.Add(V("+3V Standby", 7, 10, 10));
        x.Voltages.Add(V("CMOS Battery", 8, 10, 10));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Temperatures.Add(new SuperIoChannel("System", 0));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("CPU Optional Fan", 1));
        x.Fans.Add(new SuperIoChannel("System Fan #1", 4));
        x.Fans.Add(new SuperIoChannel("System Fan #2", 2));
        x.Fans.Add(new SuperIoChannel("System Fan #3", 3));
        x.Controls.Add(new SuperIoChannel("CPU Fan", 0));
        x.Controls.Add(new SuperIoChannel("CPU Optional Fan", 1));
        x.Controls.Add(new SuperIoChannel("System Fan #1", 4));
        x.Controls.Add(new SuperIoChannel("System Fan #2", 2));
        x.Controls.Add(new SuperIoChannel("System Fan #3", 3));
        return x;
    }
    private static SuperIoLayout CreateBGigabyte14(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0, 0, 1));
        x.Voltages.Add(V("+3.3V", 1, 6.5F, 10));
        x.Voltages.Add(V("+12V", 2, 5, 1));
        x.Voltages.Add(V("+5V", 3, 1.5F, 1));
        x.Voltages.Add(V("iGPU VAXG", 5, 0, 1));
        x.Voltages.Add(V("DIMM A/B", 6, 0, 1));
        x.Voltages.Add(V("+3V Standby", 7, 10, 10));
        x.Voltages.Add(V("CMOS Battery", 8, 10, 10));
        x.Voltages.Add(V("AVCC3", 9, 54, 10));
        x.Temperatures.Add(new SuperIoChannel("System #1", 0));
        x.Temperatures.Add(new SuperIoChannel("PCH", 1));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Temperatures.Add(new SuperIoChannel("PCIe x16", 3));
        x.Temperatures.Add(new SuperIoChannel("VRM", 4));
        x.Temperatures.Add(new SuperIoChannel("System #2", 5));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan", 1));
        x.Controls.Add(new SuperIoChannel("CPU Fan", 0));
        x.Controls.Add(new SuperIoChannel("System Fan", 1));
        return x;
    }
    private static SuperIoLayout CreateBGigabyte15(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("+3.3V", 1, 0.65f, 1));
        x.Voltages.Add(V("+12V", 2, 5, 1));
        x.Voltages.Add(V("+5V", 3, 1.5f, 1));
        x.Voltages.Add(V("VSOC", 4));
        x.Voltages.Add(V("VDDP", 5));
        x.Voltages.Add(V("DIMM", 6));
        x.Voltages.Add(V("+3V Standby", 7, 10, 10));
        x.Voltages.Add(V("CMOS Battery", 8, 10, 10));
        x.Voltages.Add(V("AVCC3", 9, 7.53f, 1));
        x.Temperatures.Add(new SuperIoChannel("System", 0));
        x.Temperatures.Add(new SuperIoChannel("Chipset", 1));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Temperatures.Add(new SuperIoChannel("PCIe x16", 3));
        x.Temperatures.Add(new SuperIoChannel("VRM MOS", 4));
        for (int i = 0; i < chip.Fans; i++)
        x.Fans.Add(new SuperIoChannel("Fan #" + (i + 1), i));
        for (int i = 0; i < chip.Controls; i++)
        x.Controls.Add(new SuperIoChannel("Fan #" + (i + 1), i));
        return x;
    }
    private static SuperIoLayout CreateBGigabyte16(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0, 0, 1));
        x.Voltages.Add(V("+3.3V", 1, 6.5F, 10));
        x.Voltages.Add(V("+12V", 2, 5, 1));
        x.Voltages.Add(V("+5V", 3, 1.5F, 1));
        x.Voltages.Add(V("DIMM C/D", 4, 0, 1));
        x.Voltages.Add(V("Vcore SoC", 5, 0, 1));
        x.Voltages.Add(V("DIMM A/B", 6, 0, 1));
        x.Voltages.Add(V("+3V Standby", 7, 10, 10));
        x.Voltages.Add(V("CMOS Battery", 8, 10, 10));
        x.Voltages.Add(V("AVCC3", 9, 54, 10));
        x.Temperatures.Add(new SuperIoChannel("System #1", 0));
        x.Temperatures.Add(new SuperIoChannel("Chipset", 1));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Temperatures.Add(new SuperIoChannel("PCIe x16", 3));
        x.Temperatures.Add(new SuperIoChannel("VRM", 4));
        for (int i = 0; i < chip.Fans; i++)
        x.Fans.Add(new SuperIoChannel("Fan #" + (i + 1), i));
        for (int i = 0; i < chip.Controls; i++)
        x.Controls.Add(new SuperIoChannel("Fan #" + (i + 1), i));
        return x;
    }
    private static SuperIoLayout CreateBGigabyte17(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0, 0, 1));
        x.Voltages.Add(V("+3.3V", 1, 6.5F, 10));
        x.Voltages.Add(V("+12V", 2, 5, 1));
        x.Voltages.Add(V("+5V", 3, 1.5F, 1));
        x.Voltages.Add(V("Vcore SoC", 4, 0, 1));
        x.Voltages.Add(V("VDDP", 5, 0, 1));
        x.Voltages.Add(V("DIMM", 6, 0, 1));
        x.Voltages.Add(V("+3V Standby", 7, 10, 10));
        x.Voltages.Add(V("CMOS Battery", 8, 10, 10));
        x.Temperatures.Add(new SuperIoChannel("System", 0));
        x.Temperatures.Add(new SuperIoChannel("Chipset", 1));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Temperatures.Add(new SuperIoChannel("PCIe x16", 3));
        x.Temperatures.Add(new SuperIoChannel("VRM MOS", 4));
        x.Temperatures.Add(new SuperIoChannel("VSoC MOS", 5));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #1", 1));
        x.Fans.Add(new SuperIoChannel("System Fan #2", 2));
        x.Fans.Add(new SuperIoChannel("System Fan #3", 3));
        x.Fans.Add(new SuperIoChannel("CPU Optional Fan", 4));
        x.Controls.Add(new SuperIoChannel("CPU Fan", 0));
        x.Controls.Add(new SuperIoChannel("System Fan #1", 1));
        x.Controls.Add(new SuperIoChannel("System Fan #2", 2));
        x.Controls.Add(new SuperIoChannel("System Fan #3", 3));
        x.Controls.Add(new SuperIoChannel("CPU Optional Fan", 4));
        return x;
    }
    private static SuperIoLayout CreateBGigabyte18(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0, 0, 1));
        x.Voltages.Add(V("+3.3V", 1, 6.5F, 10));
        x.Voltages.Add(V("+12V", 2, 5, 1));
        x.Voltages.Add(V("+5V", 3, 1.5F, 1));
        x.Voltages.Add(V("Vcore SoC", 4, 0, 1));
        x.Voltages.Add(V("VDDP", 5, 0, 1));
        x.Voltages.Add(V("DIMM", 6, 0, 1));
        x.Voltages.Add(V("+3V Standby", 7, 10, 10));
        x.Voltages.Add(V("CMOS Battery", 8, 10, 10));
        x.Temperatures.Add(new SuperIoChannel("System", 0));
        x.Temperatures.Add(new SuperIoChannel("Chipset", 1));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Temperatures.Add(new SuperIoChannel("PCIe x16", 3));
        x.Temperatures.Add(new SuperIoChannel("VRM MOS", 4));
        x.Temperatures.Add(new SuperIoChannel("VSoC MOS", 5));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #1", 1));
        x.Fans.Add(new SuperIoChannel("System Fan #2", 2));
        x.Fans.Add(new SuperIoChannel("System Fan #3", 3));
        x.Controls.Add(new SuperIoChannel("CPU Fan", 0));
        x.Controls.Add(new SuperIoChannel("System Fan #1", 1));
        x.Controls.Add(new SuperIoChannel("System Fan #2", 2));
        x.Controls.Add(new SuperIoChannel("System Fan #3", 3));
        return x;
    }
    private static SuperIoLayout CreateBGigabyte19(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0, 0, 1));
        x.Voltages.Add(V("+3.3V", 1, 6.5F, 10));
        x.Voltages.Add(V("+12V", 2, 5, 1));
        x.Voltages.Add(V("+5V", 3, 1.5F, 1));
        x.Voltages.Add(V("Vcore SoC", 4, 0, 1));
        x.Voltages.Add(V("VDDP", 5, 0, 1));
        x.Voltages.Add(V("DIMM", 6, 0, 1));
        x.Voltages.Add(V("+3V Standby", 7, 10, 10));
        x.Voltages.Add(V("CMOS Battery", 8, 10, 10));
        x.Temperatures.Add(new SuperIoChannel("System", 0));
        x.Temperatures.Add(new SuperIoChannel("Chipset", 1));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Temperatures.Add(new SuperIoChannel("VRM MOS", 4));
        x.Temperatures.Add(new SuperIoChannel("VSoC MOS", 5));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #1", 1));
        x.Fans.Add(new SuperIoChannel("System Fan #2", 2));
        x.Controls.Add(new SuperIoChannel("CPU Fan", 0));
        x.Controls.Add(new SuperIoChannel("System Fan #1", 1));
        x.Controls.Add(new SuperIoChannel("System Fan #2", 2));
        return x;
    }
    private static SuperIoLayout CreateBGigabyte20(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0, 0, 1));
        x.Voltages.Add(V("+3.3V", 1, 6.5F, 10));
        x.Voltages.Add(V("+12V", 2, 5, 1));
        x.Voltages.Add(V("+5V", 3, 1.5F, 1));
        x.Voltages.Add(V("Vcore SoC", 4, 0, 1));
        x.Voltages.Add(V("VDDP", 5, 0, 1));
        x.Voltages.Add(V("DIMM", 6, 0, 1));
        x.Voltages.Add(V("+3V Standby", 7, 10, 10));
        x.Voltages.Add(V("CMOS Battery", 8, 10, 10));
        x.Temperatures.Add(new SuperIoChannel("System", 0));
        x.Temperatures.Add(new SuperIoChannel("Chipset", 1));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Temperatures.Add(new SuperIoChannel("VRM MOS", 4));
        x.Temperatures.Add(new SuperIoChannel("VSoC MOS", 5));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan", 1));
        x.Controls.Add(new SuperIoChannel("CPU Fan", 0));
        x.Controls.Add(new SuperIoChannel("System Fan", 1));
        return x;
    }
    private static SuperIoLayout CreateBGigabyte21(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0, 0, 1));
        x.Voltages.Add(V("+3.3V", 1, 6.5F, 10));
        x.Voltages.Add(V("+12V", 2, 5, 1));
        x.Voltages.Add(V("+5V", 3, 1.5F, 1));
        x.Voltages.Add(V("Vcore SoC", 4, 0, 1));
        x.Voltages.Add(V("VDDP", 5, 0, 1));
        x.Voltages.Add(V("DIMM A/B", 6, 0, 1));
        x.Voltages.Add(V("+3V Standby", 7, 10, 10));
        x.Voltages.Add(V("CMOS Battery", 8, 10, 10));
        x.Voltages.Add(V("AVCC3", 9, 54, 10));
        x.Temperatures.Add(new SuperIoChannel("System #1", 0));
        x.Temperatures.Add(new SuperIoChannel("Chipset", 1));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Temperatures.Add(new SuperIoChannel("PCIe x16", 3));
        x.Temperatures.Add(new SuperIoChannel("VRM", 4));
        x.Temperatures.Add(new SuperIoChannel("Sensor #1", 5));
        x.Temperatures.Add(new SuperIoChannel("Sensor #2", 6));
        for (int i = 0; i < chip.Fans; i++)
        x.Fans.Add(new SuperIoChannel("Fan #" + (i + 1), i));
        for (int i = 0; i < chip.Controls; i++)
        x.Controls.Add(new SuperIoChannel("Fan #" + (i + 1), i));
        return x;
    }
    private static SuperIoLayout CreateBGigabyte22(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("+3.3V", 1, 29.4f, 45.3f));
        x.Voltages.Add(V("+12V", 2, 10f, 2f));
        x.Voltages.Add(V("+5V", 3, 15f, 10f));
        x.Voltages.Add(V("iGPU VAGX", 4));
        x.Voltages.Add(V("CPU System Agent", 5));
        x.Voltages.Add(V("DIMM", 6));
        x.Voltages.Add(V("+3V Standby", 7, 10f, 10f));
        x.Voltages.Add(V("CMOS Battery", 8, 10f, 10f));
        x.Voltages.Add(V("AVCC3", 9, 59.9f, 9.8f));
        x.Temperatures.Add(new SuperIoChannel("System #1", 0));
        x.Temperatures.Add(new SuperIoChannel("PCH", 1));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Temperatures.Add(new SuperIoChannel("PCIe x16", 3));
        x.Temperatures.Add(new SuperIoChannel("VRM MOS", 4));
        x.Temperatures.Add(new SuperIoChannel("System #2", 5));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #1", 1));
        x.Fans.Add(new SuperIoChannel("System Fan #2", 2));
        x.Fans.Add(new SuperIoChannel("System Fan #3", 3));
        x.Fans.Add(new SuperIoChannel("CPU Optional Fan", 4));
        x.Controls.Add(new SuperIoChannel("CPU Fan", 0));
        x.Controls.Add(new SuperIoChannel("System Fan #1", 1));
        x.Controls.Add(new SuperIoChannel("System Fan #2", 2));
        x.Controls.Add(new SuperIoChannel("System Fan #3", 3));
        x.Controls.Add(new SuperIoChannel("CPU Optional Fan", 4));
        return x;
    }
    private static SuperIoLayout CreateBGigabyte23(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("+3.3V", 1, 29.4f, 45.3f));
        x.Voltages.Add(V("+12V", 2, 10f, 2f));
        x.Voltages.Add(V("+5V", 3, 15f, 10f));
        x.Voltages.Add(V("Vcore SoC", 4));
        x.Voltages.Add(V("Vcore Misc", 5));
        x.Voltages.Add(V("Dual DDR5 5V", 6, 1.5f, 1));
        x.Voltages.Add(V("+3V Standby", 7, 10f, 10f));
        x.Voltages.Add(V("CMOS Battery", 8, 10f, 10f));
        x.Voltages.Add(V("AVCC3", 9, 10f, 10f));
        x.Temperatures.Add(new SuperIoChannel("System", 0));
        x.Temperatures.Add(new SuperIoChannel("PCH", 1));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Temperatures.Add(new SuperIoChannel("PCIe x16", 3));
        x.Temperatures.Add(new SuperIoChannel("VRM MOS", 4));
        x.Temperatures.Add(new SuperIoChannel("VSoC MOS", 5));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #1", 1));
        x.Fans.Add(new SuperIoChannel("System Fan #2", 2));
        x.Fans.Add(new SuperIoChannel("System Fan #3", 3));
        if (model == "B650_EAGLE_AX")
        {
        x.Fans.Add(new SuperIoChannel("CPU Optional Fan", 4));
        }
        else
        {
        x.Fans.Add(new SuperIoChannel("System Fan #4 / Pump", 4));
        x.Fans.Add(new SuperIoChannel("CPU Optional Fan", 5));
        }
        x.Controls.Add(new SuperIoChannel("CPU Fan", 0));
        x.Controls.Add(new SuperIoChannel("System Fan #1", 1));
        x.Controls.Add(new SuperIoChannel("System Fan #2", 2));
        x.Controls.Add(new SuperIoChannel("System Fan #3", 3));
        if (model == "B650_EAGLE_AX")
        {
        x.Controls.Add(new SuperIoChannel("CPU Optional Fan", 4));
        }
        else
        {
        x.Controls.Add(new SuperIoChannel("System Fan #4 / Pump", 4));
        x.Controls.Add(new SuperIoChannel("CPU Optional Fan", 5));
        }
        return x;
    }
    private static SuperIoLayout CreateBGigabyte24(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("+3.3V", 1, 29.4f, 45.3f));
        x.Voltages.Add(V("+12V", 2, 10f, 2f));
        x.Voltages.Add(V("+5V", 3, 15f, 10f));
        x.Voltages.Add(V("Vcore SoC", 4));
        x.Voltages.Add(V("Vcore Misc", 5));
        x.Temperatures.Add(new SuperIoChannel("System", 0));
        x.Temperatures.Add(new SuperIoChannel("PCH", 1));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Temperatures.Add(new SuperIoChannel("VRM MOS", 4));
        x.Temperatures.Add(new SuperIoChannel("VSoC MOS", 5));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #1", 1));
        x.Fans.Add(new SuperIoChannel("System Fan #2", 2));
        x.Controls.Add(new SuperIoChannel("CPU Fan", 0));
        x.Controls.Add(new SuperIoChannel("System Fan #1", 1));
        x.Controls.Add(new SuperIoChannel("System Fan #2", 2));
        return x;
    }
    private static SuperIoLayout CreateBGigabyte25(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("+3.3V", 1, 29.4f, 45.3f));
        x.Voltages.Add(V("+12V", 2, 10f, 2f));
        x.Voltages.Add(V("+5V", 3, 15f, 10f));
        x.Voltages.Add(V("CPU Vcore SoC", 4));
        x.Voltages.Add(V("CPU VDDP", 5));
        x.Voltages.Add(V("DRAM", 6));
        x.Voltages.Add(V("+3V Standby", 7, 1, 1));
        x.Voltages.Add(V("CMOS Battery", 8, 1, 1));
        x.Voltages.Add(V("AVCC3", 9, 1, 1));
        x.Temperatures.Add(new SuperIoChannel("System", 0));
        x.Temperatures.Add(new SuperIoChannel("Chipset", 1));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Temperatures.Add(new SuperIoChannel("PCIe x16", 3));
        x.Temperatures.Add(new SuperIoChannel("VRM MOS", 4));
        x.Temperatures.Add(new SuperIoChannel("VSoC MOS", 5));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan", 1));
        x.Controls.Add(new SuperIoChannel("CPU Fan", 0));
        x.Controls.Add(new SuperIoChannel("System Fan", 1));
        return x;
    }
    private static SuperIoLayout CreateBGigabyte26(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("+3.3V", 1, 29.4f, 45.3f));
        x.Voltages.Add(V("+12V", 2, 10f, 2f));
        x.Voltages.Add(V("+5V", 3, 15f, 10f));
        x.Voltages.Add(V("VCCSA", 5));
        x.Voltages.Add(V("DIMM A/B", 6));
        x.Voltages.Add(V("+3V Standby", 7, 1, 1));
        x.Voltages.Add(V("CMOS Battery", 8, 1, 1));
        x.Temperatures.Add(new SuperIoChannel("System", 0));
        x.Temperatures.Add(new SuperIoChannel("PCH", 1));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Temperatures.Add(new SuperIoChannel("VRM MOS", 4));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan", 1));
        x.Controls.Add(new SuperIoChannel("CPU Fan", 0));
        x.Controls.Add(new SuperIoChannel("System Fan", 1));
        return x;
    }
    private static SuperIoLayout CreateBGigabyte27(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("+3.3V", 1, 29.4f, 45.3f));
        x.Voltages.Add(V("+12V", 2, 10f, 2f));
        x.Voltages.Add(V("+5V", 3, 15f, 10f));
        x.Voltages.Add(V("CPU Vcore", 4, 0, 1));
        x.Voltages.Add(V("CPU System Agent", 5, 0, 1));
        x.Voltages.Add(V("DIMM A/B", 6, 0, 1));
        x.Voltages.Add(V("+3V Standby", 7, 1, 1));
        x.Voltages.Add(V("CMOS Battery", 8, 1, 1));
        x.Temperatures.Add(new SuperIoChannel("System #1", 0));
        x.Temperatures.Add(new SuperIoChannel("Sensor #1", 1));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Temperatures.Add(new SuperIoChannel("PCIe x16", 3));
        x.Temperatures.Add(new SuperIoChannel("VRM MOS", 4));
        x.Temperatures.Add(new SuperIoChannel("PCH", 5));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #1", 1));
        x.Fans.Add(new SuperIoChannel("System Fan #2", 2));
        x.Fans.Add(new SuperIoChannel("PCH Fan", 3));
        x.Fans.Add(new SuperIoChannel("CPU Optional Fan", 4));
        x.Controls.Add(new SuperIoChannel("CPU Fan", 0));
        x.Controls.Add(new SuperIoChannel("System Fan #1", 1));
        x.Controls.Add(new SuperIoChannel("System Fan #2", 2));
        x.Controls.Add(new SuperIoChannel("PCH Fan", 3));
        x.Controls.Add(new SuperIoChannel("CPU Optional Fan", 4));
        return x;
    }
    private static SuperIoLayout CreateBGigabyte28(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("+3.3V", 1, 29.4f, 45.3f));
        x.Voltages.Add(V("+12V", 2, 10f, 2f));
        x.Voltages.Add(V("+5V", 3, 15f, 10f));
        x.Voltages.Add(V("Vcore SoC", 4));
        x.Voltages.Add(V("VDDP", 5));
        x.Voltages.Add(V("DIMM A/B", 6));
        x.Voltages.Add(V("+3V Standby", 7, 1f, 10f));
        x.Voltages.Add(V("CMOS Battery", 8, 1f, 10f));
        x.Temperatures.Add(new SuperIoChannel("System #1", 0));
        x.Temperatures.Add(new SuperIoChannel("Sensor #1", 1));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Temperatures.Add(new SuperIoChannel("PCIe x16", 3));
        x.Temperatures.Add(new SuperIoChannel("VRM MOS", 4));
        x.Temperatures.Add(new SuperIoChannel("PCH", 5));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #1", 1));
        x.Fans.Add(new SuperIoChannel("System Fan #2", 2));
        x.Fans.Add(new SuperIoChannel("PCH Fan", 3));
        x.Fans.Add(new SuperIoChannel("CPU Optional Fan", 4));
        x.Controls.Add(new SuperIoChannel("CPU Fan", 0));
        x.Controls.Add(new SuperIoChannel("System Fan #1", 1));
        x.Controls.Add(new SuperIoChannel("System Fan #2", 2));
        x.Controls.Add(new SuperIoChannel("PCH Fan", 3));
        x.Controls.Add(new SuperIoChannel("CPU Optional Fan", 4));
        return x;
    }
    private static SuperIoLayout CreateBGigabyte29(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("+3.3V", 1, 29.4f, 45.3f));
        x.Voltages.Add(V("+12V", 2, 10f, 2f));
        x.Voltages.Add(V("+5V", 3, 15f, 10f));
        x.Voltages.Add(V("Vcore SoC", 4));
        x.Voltages.Add(V("VDDP", 5));
        x.Voltages.Add(V("DIMM A/B", 6));
        x.Voltages.Add(V("+3V Standby", 7, 10f, 10f));
        x.Voltages.Add(V("CMOS Battery", 8, 10f, 10f));
        x.Temperatures.Add(new SuperIoChannel("System #1", 0));
        x.Temperatures.Add(new SuperIoChannel("External #1", 1));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Temperatures.Add(new SuperIoChannel("PCIe x16", 3));
        x.Temperatures.Add(new SuperIoChannel("VRM MOS", 4));
        x.Temperatures.Add(new SuperIoChannel("PCH", 5));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #1", 1));
        x.Fans.Add(new SuperIoChannel("System Fan #2", 2));
        x.Fans.Add(new SuperIoChannel("PCH Fan", 3));
        x.Fans.Add(new SuperIoChannel("CPU Optional Fan", 4));
        x.Controls.Add(new SuperIoChannel("CPU Fan", 0));
        x.Controls.Add(new SuperIoChannel("System Fan #1", 1));
        x.Controls.Add(new SuperIoChannel("System Fan #2", 2));
        x.Controls.Add(new SuperIoChannel("PCH Fan", 3));
        x.Controls.Add(new SuperIoChannel("CPU Optional Fan", 4));
        return x;
    }
    private static SuperIoLayout CreateBGigabyte30(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("+3.3V", 1, 29.4f, 45.3f));
        x.Voltages.Add(V("+12V", 2, 10f, 2f));
        x.Voltages.Add(V("+5V", 3, 15f, 10f));
        x.Voltages.Add(V("Vcore SoC", 4));
        x.Voltages.Add(V("VDDP", 5));
        x.Voltages.Add(V("DIMM A/B", 6));
        x.Temperatures.Add(new SuperIoChannel("System #1", 0));
        x.Temperatures.Add(new SuperIoChannel("System #2", 1));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Temperatures.Add(new SuperIoChannel("PCIe x16", 3));
        x.Temperatures.Add(new SuperIoChannel("VRM MOS", 4));
        x.Temperatures.Add(new SuperIoChannel("PCH", 5));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #1", 1));
        x.Fans.Add(new SuperIoChannel("System Fan #2", 2));
        x.Fans.Add(new SuperIoChannel("PCH Fan", 3));
        x.Fans.Add(new SuperIoChannel("CPU Optional Fan", 4));
        x.Controls.Add(new SuperIoChannel("CPU Fan", 0));
        x.Controls.Add(new SuperIoChannel("System Fan #1", 1));
        x.Controls.Add(new SuperIoChannel("System Fan #2", 2));
        x.Controls.Add(new SuperIoChannel("PCH Fan", 3));
        x.Controls.Add(new SuperIoChannel("CPU Optional Fan", 4));
        return x;
    }
    private static SuperIoLayout CreateBGigabyte31(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("+3.3V", 1, 6.49f, 10));
        x.Voltages.Add(V("+12V", 2, 5f, 1));
        x.Voltages.Add(V("+5V", 3, 1.5f, 1));
        x.Voltages.Add(V("CPU VCCGT", 4));
        x.Voltages.Add(V("CPU System Agent", 5));
        x.Voltages.Add(V("VDDQ", 6));
        x.Voltages.Add(V("DDRVTT", 7));
        x.Voltages.Add(V("PCHCore", 8));
        x.Voltages.Add(V("CPU VCCIO", 9));
        x.Voltages.Add(V("DDRVPP", 10));
        x.Temperatures.Add(new SuperIoChannel("System #1", 0));
        x.Temperatures.Add(new SuperIoChannel("PCH", 1));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Temperatures.Add(new SuperIoChannel("PCIe x16", 3));
        x.Temperatures.Add(new SuperIoChannel("VRM MOS", 4));
        x.Temperatures.Add(new SuperIoChannel("System #2", 5));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #1", 1));
        x.Fans.Add(new SuperIoChannel("System Fan #2", 2));
        x.Fans.Add(new SuperIoChannel("System Fan #3", 3));
        x.Controls.Add(new SuperIoChannel("CPU Fan", 0));
        x.Controls.Add(new SuperIoChannel("System Fan #1", 1));
        x.Controls.Add(new SuperIoChannel("System Fan #2", 2));
        x.Controls.Add(new SuperIoChannel("System Fan #3", 3));
        return x;
    }
    private static SuperIoLayout CreateBGigabyte32(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("+3.3V", 1, 6.49f, 10));
        x.Voltages.Add(V("+12V", 2, 5f, 1));
        x.Voltages.Add(V("+5V", 3, 1.5f, 1));
        x.Voltages.Add(V("CPU VCCGT", 4));
        x.Voltages.Add(V("CPU System Agent", 5));
        x.Voltages.Add(V("DDR", 6));
        x.Voltages.Add(V("Voltage #7", 7, true));
        x.Voltages.Add(V("+3V Standby", 8, 1f, 1f, -0.312f));
        x.Voltages.Add(V("CMOS Battery", 9, 6f, 1f, 0.01f));
        x.Voltages.Add(V("AVCC3", 10, 6f, 1f, 0.048f));
        x.Temperatures.Add(new SuperIoChannel("System #1", 0));
        x.Temperatures.Add(new SuperIoChannel("PCH", 1));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Temperatures.Add(new SuperIoChannel("PCIe x16", 3));
        x.Temperatures.Add(new SuperIoChannel("VRM MOS", 4));
        x.Temperatures.Add(new SuperIoChannel("Sensor #1/System #2", 5));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #1", 1));
        x.Fans.Add(new SuperIoChannel("System Fan #2", 2));
        x.Fans.Add(new SuperIoChannel("System Fan #3", 3));
        x.Fans.Add(new SuperIoChannel("CPU Optional Fan", 4));
        x.Controls.Add(new SuperIoChannel("CPU Fan", 0));
        x.Controls.Add(new SuperIoChannel("System Fan #1", 1));
        x.Controls.Add(new SuperIoChannel("System Fan #2", 2));
        x.Controls.Add(new SuperIoChannel("System Fan #3", 3));
        x.Controls.Add(new SuperIoChannel("CPU Optional Fan", 4));
        return x;
    }
    private static SuperIoLayout CreateBGigabyte33(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("+3.3V", 1, 6.49f, 10));
        x.Voltages.Add(V("+12V", 2, 5f, 1));
        x.Voltages.Add(V("+5V", 3, 1.5f, 1));
        x.Voltages.Add(V("iGPU", 4));
        x.Voltages.Add(V("CPU Input Auxiliary", 5));
        x.Voltages.Add(V("Dual DDR5 5V", 6, 1.5f, 1));
        x.Voltages.Add(V("+3V Standby", 7, 1, 1));
        x.Voltages.Add(V("CMOS Battery", 8, 1, 1));
        x.Voltages.Add(V("AVCC3", 9, true));
        x.Temperatures.Add(new SuperIoChannel("System #1", 0));
        x.Temperatures.Add(new SuperIoChannel("Chipset", 1));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Temperatures.Add(new SuperIoChannel("PCIe x16", 3));
        x.Temperatures.Add(new SuperIoChannel("VRM MOS", 4));
        x.Temperatures.Add(new SuperIoChannel("System #2", 5));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #1", 1));
        x.Fans.Add(new SuperIoChannel("System Fan #2", 2));
        x.Fans.Add(new SuperIoChannel("System Fan #3 / Pump", 3));
        x.Fans.Add(new SuperIoChannel("CPU Optional Fan", 4));
        x.Controls.Add(new SuperIoChannel("CPU Fan", 0));
        x.Controls.Add(new SuperIoChannel("System Fan #1", 1));
        x.Controls.Add(new SuperIoChannel("System Fan #2", 2));
        x.Controls.Add(new SuperIoChannel("System Fan #3 / Pump", 3));
        x.Controls.Add(new SuperIoChannel("CPU Optional Fan", 4));
        return x;
    }
    private static SuperIoLayout CreateBGigabyte34(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("+3.3V", 1, 6.49f, 10));
        x.Voltages.Add(V("+12V", 2, 5f, 1));
        x.Voltages.Add(V("+5V", 3, 1.5f, 1));
        x.Voltages.Add(V("iGPU", 4));
        x.Voltages.Add(V("CPU Input Auxiliary", 5));
        x.Voltages.Add(V("Dual DDR5 5V", 6, 1.5f, 1));
        x.Voltages.Add(V("+3V Standby", 7, 1, 1));
        x.Voltages.Add(V("CMOS Battery", 8, 1, 1));
        x.Voltages.Add(V("AVCC3", 9, true));
        x.Temperatures.Add(new SuperIoChannel("System #1", 0));
        x.Temperatures.Add(new SuperIoChannel("Chipset", 1));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Temperatures.Add(new SuperIoChannel("PCIe x16", 3));
        x.Temperatures.Add(new SuperIoChannel("VRM MOS", 4));
        x.Temperatures.Add(new SuperIoChannel("System #2", 5));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #1", 1));
        x.Fans.Add(new SuperIoChannel("System Fan #2", 2));
        x.Fans.Add(new SuperIoChannel("System Fan #3", 3));
        x.Fans.Add(new SuperIoChannel("System Fan #4 / Pump", 4));
        x.Fans.Add(new SuperIoChannel("CPU Optional Fan", 5));
        x.Controls.Add(new SuperIoChannel("CPU Fan", 0));
        x.Controls.Add(new SuperIoChannel("System Fan #1", 1));
        x.Controls.Add(new SuperIoChannel("System Fan #2", 2));
        x.Controls.Add(new SuperIoChannel("System Fan #3", 3));
        x.Controls.Add(new SuperIoChannel("System Fan #4 / Pump", 4));
        x.Controls.Add(new SuperIoChannel("CPU Optional Fan", 5));
        return x;
    }
    private static SuperIoLayout CreateBGigabyte35(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("+3.3V", 1, 6.49f, 10));
        x.Voltages.Add(V("+12V", 2, 5f, 1));
        x.Voltages.Add(V("+5V", 3, 1.5f, 1));
        x.Voltages.Add(V("iGPU VAXG", 4));
        x.Voltages.Add(V("CPU Input Auxiliary", 5));
        x.Voltages.Add(V("Dual DDR5 5V", 6, 1.5f, 1));
        x.Voltages.Add(V("+3V Standby", 7, 1f, 1f));
        x.Voltages.Add(V("CMOS Battery", 8, 1f, 1f));
        x.Voltages.Add(V("AVCC3", 9, true));
        x.Temperatures.Add(new SuperIoChannel("System #1", 0));
        x.Temperatures.Add(new SuperIoChannel("PCH", 1));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Temperatures.Add(new SuperIoChannel("PCIe x16", 3));
        x.Temperatures.Add(new SuperIoChannel("VRM MOS", 4));
        x.Temperatures.Add(new SuperIoChannel("External #1", 5));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #1", 1));
        x.Fans.Add(new SuperIoChannel("System Fan #2", 2));
        x.Fans.Add(new SuperIoChannel("System Fan #3 / Pump", 3));
        x.Fans.Add(new SuperIoChannel("CPU Optional Fan", 4));
        x.Controls.Add(new SuperIoChannel("CPU Fan", 0));
        x.Controls.Add(new SuperIoChannel("System Fan #1", 1));
        x.Controls.Add(new SuperIoChannel("System Fan #2", 2));
        x.Controls.Add(new SuperIoChannel("System Fan #3 / Pump", 3));
        x.Controls.Add(new SuperIoChannel("CPU Optional Fan", 4));
        return x;
    }
    private static SuperIoLayout CreateBGigabyte36(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("+3.3V", 1, 6.49F, 10));
        x.Voltages.Add(V("+12V", 2, 5, 1));
        x.Voltages.Add(V("+5V", 3, 1.5F, 1));
        x.Voltages.Add(V("CPU NB/SoC", 4, 0, 1));
        x.Voltages.Add(V("CPU Misc", 5, 0, 1));
        x.Voltages.Add(V("CPU VDDIO", 6));
        x.Voltages.Add(V("DRAM VDD", 7));
        x.Voltages.Add(V("DRAM VDDQ", 8));
        x.Temperatures.Add(new SuperIoChannel("System #1", 0));
        x.Temperatures.Add(new SuperIoChannel("PCH", 1));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Temperatures.Add(new SuperIoChannel("PCIe x16", 3));
        x.Temperatures.Add(new SuperIoChannel("VRM MOS", 4));
        x.Temperatures.Add(new SuperIoChannel("EC", 5));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #1", 1));
        x.Fans.Add(new SuperIoChannel("System Fan #2", 2));
        x.Fans.Add(new SuperIoChannel("System Fan #3", 3));
        x.Fans.Add(new SuperIoChannel("CPU Optional Fan", 4));
        x.Controls.Add(new SuperIoChannel("CPU Fan", 0));
        x.Controls.Add(new SuperIoChannel("System Fan #1", 1));
        x.Controls.Add(new SuperIoChannel("System Fan #2", 2));
        x.Controls.Add(new SuperIoChannel("System Fan #3", 3));
        x.Controls.Add(new SuperIoChannel("CPU Optional Fan", 4));
        return x;
    }
    private static SuperIoLayout CreateBGigabyte37(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Temperatures.Add(new SuperIoChannel("System #1", 0));
        x.Temperatures.Add(new SuperIoChannel("PCH", 1));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Temperatures.Add(new SuperIoChannel("PCIe x16", 3));
        x.Temperatures.Add(new SuperIoChannel("VRM MOS", 4));
        x.Temperatures.Add(new SuperIoChannel("System #2", 5));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #1", 1));
        x.Fans.Add(new SuperIoChannel("System Fan #2", 2));
        x.Fans.Add(new SuperIoChannel("System Fan #3", 3));
        x.Fans.Add(new SuperIoChannel("CPU Optional Fan", 4));
        x.Fans.Add(new SuperIoChannel("System Fan #4 / Pump", 5));
        x.Controls.Add(new SuperIoChannel("CPU Fan", 0));
        x.Controls.Add(new SuperIoChannel("System Fan #1", 1));
        x.Controls.Add(new SuperIoChannel("System Fan #2", 2));
        x.Controls.Add(new SuperIoChannel("System Fan #3", 3));
        x.Controls.Add(new SuperIoChannel("CPU Optional Fan", 4));
        x.Controls.Add(new SuperIoChannel("System Fan #4 / Pump", 5));
        return x;
    }
    private static SuperIoLayout CreateBGigabyte38(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("CPU Termination", 0));
        x.Voltages.Add(V("+3.3V", 1, 6.49f, 10));
        x.Voltages.Add(V("+12V", 2, 30.9f, 10));
        x.Voltages.Add(V("+5V", 3, 7.15f, 10));
        x.Voltages.Add(V("Vcore", 5));
        x.Voltages.Add(V("DIMM", 6));
        x.Voltages.Add(V("+3V Standby", 7, 10, 10));
        x.Voltages.Add(V("CMOS Battery", 8, 10, 10));
        x.Temperatures.Add(new SuperIoChannel("System", 0));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #1", 1));
        x.Fans.Add(new SuperIoChannel("Power Fan", 2));
        x.Fans.Add(new SuperIoChannel("System Fan #2", 3));
        return x;
    }
    private static SuperIoLayout CreateBGigabyte39(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("CPU Termination", 0));
        x.Voltages.Add(V("+3.3V", 1, 6.49f, 10));
        x.Voltages.Add(V("+12V", 2, 30.9f, 10));
        x.Voltages.Add(V("+5V", 3, 7.15f, 10));
        x.Voltages.Add(V("Vcore", 5));
        x.Voltages.Add(V("DIMM", 6));
        x.Voltages.Add(V("+3V Standby", 7, 10, 10));
        x.Voltages.Add(V("CMOS Battery", 8, 10, 10));
        x.Temperatures.Add(new SuperIoChannel("System", 0));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #2", 1));
        x.Fans.Add(new SuperIoChannel("Power Fan", 2));
        x.Fans.Add(new SuperIoChannel("System Fan #1", 3));
        return x;
    }
    private static SuperIoLayout CreateBGigabyte40(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("CPU Termination", 0));
        x.Voltages.Add(V("+3.3V", 1, 6.49f, 10));
        x.Voltages.Add(V("+12V", 2, 30.9f, 10));
        x.Voltages.Add(V("+5V", 3, 7.15f, 10));
        x.Voltages.Add(V("Vcore", 5));
        x.Voltages.Add(V("DIMM", 6));
        x.Voltages.Add(V("+3V Standby", 7, 10, 10));
        x.Voltages.Add(V("CMOS Battery", 8, 10, 10));
        x.Temperatures.Add(new SuperIoChannel("System", 0));
        x.Temperatures.Add(new SuperIoChannel("CPU", 1));
        x.Temperatures.Add(new SuperIoChannel("System #3", 2));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("Power Fan", 1));
        x.Fans.Add(new SuperIoChannel("System Fan #1", 2));
        x.Fans.Add(new SuperIoChannel("System Fan #2", 3));
        x.Fans.Add(new SuperIoChannel("System Fan #3", 4));
        return x;
    }
    private static SuperIoLayout CreateBGigabyte41(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("CPU Termination", 0));
        x.Voltages.Add(V("DIMM A/B", 1));
        x.Voltages.Add(V("+12V", 2, 10, 2));
        x.Voltages.Add(V("+5V", 3, 15, 10));
        x.Voltages.Add(V("VIN4", 4));
        x.Voltages.Add(V("VCore", 5));
        x.Voltages.Add(V("DIMM C/D", 6));
        x.Voltages.Add(V("+3V Standby", 7, 1, 1));
        x.Voltages.Add(V("CMOS Battery", 8, 1, 1));
        x.Temperatures.Add(new SuperIoChannel("System", 0));
        x.Temperatures.Add(new SuperIoChannel("CPU", 1));
        x.Temperatures.Add(new SuperIoChannel("Northbridge", 2));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #1", 1));
        x.Fans.Add(new SuperIoChannel("System Fan #2", 2));
        x.Fans.Add(new SuperIoChannel("System Fan #3", 3));
        x.Fans.Add(new SuperIoChannel("System Fan #4", 4));
        x.Controls.Add(new SuperIoChannel("CPU Fan", 0));
        x.Controls.Add(new SuperIoChannel("System Fan #1", 1));
        x.Controls.Add(new SuperIoChannel("System Fan #2", 2));
        return x;
    }
    private static SuperIoLayout CreateBGigabyte42(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0, 0, 1));
        x.Voltages.Add(V("+3.3V", 1, 6.5F, 10));
        x.Voltages.Add(V("+12V", 2, 5, 1));
        x.Voltages.Add(V("+5V", 3, 1.5F, 1));
        x.Voltages.Add(V("Vcore SoC", 4, 0, 1));
        x.Voltages.Add(V("VDDP", 5, 0, 1));
        x.Voltages.Add(V("DIMM", 6, 0, 1));
        x.Voltages.Add(V("+3V Standby", 7, 10, 10));
        x.Voltages.Add(V("CMOS Battery", 8, 10, 10));
        x.Temperatures.Add(new SuperIoChannel("System #1", 0));
        x.Temperatures.Add(new SuperIoChannel("External #1", 1));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Temperatures.Add(new SuperIoChannel("PCIe x16", 3));
        x.Temperatures.Add(new SuperIoChannel("VRM MOS", 4));
        x.Temperatures.Add(new SuperIoChannel("Chipset", 5));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #1", 1));
        x.Fans.Add(new SuperIoChannel("System Fan #2", 2));
        x.Fans.Add(new SuperIoChannel("System Fan #3", 3));
        x.Fans.Add(new SuperIoChannel("CPU Optional Fan", 4));
        x.Controls.Add(new SuperIoChannel("CPU Fan", 0));
        x.Controls.Add(new SuperIoChannel("System Fan #1", 1));
        x.Controls.Add(new SuperIoChannel("System Fan #2", 2));
        x.Controls.Add(new SuperIoChannel("System Fan #3", 3));
        x.Controls.Add(new SuperIoChannel("CPU Optional Fan", 4));
        return x;
    }
    private static SuperIoLayout CreateBGigabyte43(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0, 0, 1));
        x.Voltages.Add(V("+3.3V", 1, 6.5F, 10));
        x.Voltages.Add(V("+12V", 2, 5, 1));
        x.Voltages.Add(V("+5V", 3, 1.5F, 1));
        x.Voltages.Add(V("Vcore SoC", 4, 0, 1));
        x.Voltages.Add(V("VDDP", 5, 0, 1));
        x.Voltages.Add(V("DIMM", 6, 0, 1));
        x.Voltages.Add(V("+3V Standby", 7, 10, 10));
        x.Voltages.Add(V("CMOS Battery", 8, 10, 10));
        x.Temperatures.Add(new SuperIoChannel("System #1", 0));
        x.Temperatures.Add(new SuperIoChannel("System #2", 1));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Temperatures.Add(new SuperIoChannel("PCIe x16", 3));
        x.Temperatures.Add(new SuperIoChannel("VRM MOS", 4));
        x.Temperatures.Add(new SuperIoChannel("Chipset", 5));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #1", 1));
        x.Fans.Add(new SuperIoChannel("System Fan #2", 2));
        x.Fans.Add(new SuperIoChannel("System Fan #3", 3));
        x.Fans.Add(new SuperIoChannel("CPU Optional Fan", 4));
        x.Controls.Add(new SuperIoChannel("CPU Fan", 0));
        x.Controls.Add(new SuperIoChannel("System Fan #1", 1));
        x.Controls.Add(new SuperIoChannel("System Fan #2", 2));
        x.Controls.Add(new SuperIoChannel("System Fan #3", 3));
        x.Controls.Add(new SuperIoChannel("CPU Optional Fan", 4));
        return x;
    }
    private static SuperIoLayout CreateBGigabyte44(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0, 0, 1));
        x.Voltages.Add(V("+3.3V", 1, 6.5F, 10));
        x.Voltages.Add(V("+12V", 2, 5, 1));
        x.Voltages.Add(V("+5V", 3, 1.5F, 1));
        x.Voltages.Add(V("Vcore SoC", 4, 0, 1));
        x.Voltages.Add(V("VDDP", 5, 0, 1));
        x.Voltages.Add(V("DIMM", 6, 0, 1));
        x.Voltages.Add(V("+3V Standby", 7, 10, 10));
        x.Voltages.Add(V("CMOS Battery", 8, 10, 10));
        x.Temperatures.Add(new SuperIoChannel("System", 0));
        x.Temperatures.Add(new SuperIoChannel("VSoC MOS", 1));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Temperatures.Add(new SuperIoChannel("VRM MOS", 4));
        x.Temperatures.Add(new SuperIoChannel("Chipset", 5));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #1", 1));
        x.Fans.Add(new SuperIoChannel("System Fan #2", 2));
        x.Controls.Add(new SuperIoChannel("CPU Fan", 0));
        x.Controls.Add(new SuperIoChannel("System Fan #1", 1));
        x.Controls.Add(new SuperIoChannel("System Fan #2", 2));
        return x;
    }
    private static SuperIoLayout CreateBGigabyte45(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("+3.3V", 1, 6.5F, 10));
        x.Voltages.Add(V("+12V", 2, 5, 1));
        x.Voltages.Add(V("+5V", 3, 1.5F, 1));
        x.Voltages.Add(V("iGPU", 4));
        x.Voltages.Add(V("CPU Input Auxiliary", 5));
        x.Voltages.Add(V("DIMM", 6));
        x.Voltages.Add(V("+3V Standby", 7, 10, 10));
        x.Voltages.Add(V("CMOS Battery", 8, 10, 10));
        x.Temperatures.Add(new SuperIoChannel("System #1", 0));
        x.Temperatures.Add(new SuperIoChannel("Chipset", 1));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Temperatures.Add(new SuperIoChannel("PCIe x16", 3));
        x.Temperatures.Add(new SuperIoChannel("VRM MOS", 4));
        x.Temperatures.Add(new SuperIoChannel("System #2", 5));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #1", 1));
        x.Fans.Add(new SuperIoChannel("System Fan #2", 2));
        x.Fans.Add(new SuperIoChannel("System Fan #3 / Pump", 3));
        x.Fans.Add(new SuperIoChannel("CPU Optional Fan", 4));
        x.Controls.Add(new SuperIoChannel("CPU Fan", 0));
        x.Controls.Add(new SuperIoChannel("System Fan #1", 1));
        x.Controls.Add(new SuperIoChannel("System Fan #2", 2));
        x.Controls.Add(new SuperIoChannel("System Fan #3 / Pump", 3));
        x.Controls.Add(new SuperIoChannel("CPU Optional Fan", 4));
        return x;
    }
    private static SuperIoLayout CreateBGigabyte46(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("VAXG", 1));
        x.Voltages.Add(V("CPU Input Auxiliary", 2));
        x.Voltages.Add(V("DIMM A/B", 3));
        x.Voltages.Add(V("+12V", 4));
        x.Voltages.Add(V("+3.3V", 5));
        x.Voltages.Add(V("+5V", 6));
        x.Temperatures.Add(new SuperIoChannel("CPU", 0));
        x.Temperatures.Add(new SuperIoChannel("PCH", 1));
        x.Temperatures.Add(new SuperIoChannel("PCIe x16", 2));
        x.Temperatures.Add(new SuperIoChannel("System #1", 3));
        x.Temperatures.Add(new SuperIoChannel("System #2", 4));
        x.Temperatures.Add(new SuperIoChannel("VRAM MOS", 5));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #1", 2));
        x.Fans.Add(new SuperIoChannel("System Fan #2", 3));
        x.Fans.Add(new SuperIoChannel("System Fan #3", 4));
        x.Controls.Add(new SuperIoChannel("CPU Fan", 0));
        x.Controls.Add(new SuperIoChannel("System Fan #1", 2));
        x.Controls.Add(new SuperIoChannel("System Fan #2", 3));
        x.Controls.Add(new SuperIoChannel("System Fan #3", 4));
        return x;
    }
    private static SuperIoLayout CreateBGigabyte47(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0, 0, 1));
        x.Voltages.Add(V("+3.3V", 1, 6.49F, 10));
        x.Voltages.Add(V("+12V", 2, 5, 1));
        x.Voltages.Add(V("+5V", 3, 1.5F, 1));
        x.Voltages.Add(V("Vcore SoC", 4, 0, 1));
        x.Voltages.Add(V("Vcore Misc", 5, 0, 1));
        x.Voltages.Add(V("CPU VDDIO Memory", 6, 0, 1));
        x.Voltages.Add(V("+3V Standby", 7, 10, 10));
        x.Voltages.Add(V("CMOS Battery", 8, 10, 10));
        x.Temperatures.Add(new SuperIoChannel("System #1", 0));
        x.Temperatures.Add(new SuperIoChannel("PCH", 1));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Temperatures.Add(new SuperIoChannel("PCIe x16", 3));
        x.Temperatures.Add(new SuperIoChannel("VRM MOS", 4));
        x.Temperatures.Add(new SuperIoChannel("External #1", 5));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #1", 1));
        x.Fans.Add(new SuperIoChannel("System Fan #2", 2));
        x.Fans.Add(new SuperIoChannel("System Fan #3", 3));
        x.Fans.Add(new SuperIoChannel("CPU Optional Fan", 4));
        x.Controls.Add(new SuperIoChannel("CPU Fan", 0));
        x.Controls.Add(new SuperIoChannel("System Fan #1", 1));
        x.Controls.Add(new SuperIoChannel("System Fan #2", 2));
        x.Controls.Add(new SuperIoChannel("System Fan #3", 3));
        x.Controls.Add(new SuperIoChannel("CPU Optional Fan", 4));
        return x;
    }
    private static SuperIoLayout CreateBGigabyte48(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0, 0, 1));
        x.Voltages.Add(V("+3.3V", 1, 6.49F, 10));
        x.Voltages.Add(V("+12V", 2, 5, 1));
        x.Voltages.Add(V("+5V", 3, 1.5F, 1));
        x.Voltages.Add(V("Vcore SoC", 4, 0, 1));
        x.Voltages.Add(V("Vcore Misc", 5, 0, 1));
        x.Voltages.Add(V("CPU VDDIO Memory", 6, 0, 1));
        x.Voltages.Add(V("+3V Standby", 7, 10, 10, 0));
        x.Voltages.Add(V("CMOS Battery", 8, 10, 10));
        x.Temperatures.Add(new SuperIoChannel("System #1", 0));
        x.Temperatures.Add(new SuperIoChannel("PCH", 1));
        x.Temperatures.Add(new SuperIoChannel("CPU", 2));
        x.Temperatures.Add(new SuperIoChannel("PCIe x16", 3));
        x.Temperatures.Add(new SuperIoChannel("VRM MOS", 4));
        x.Fans.Add(new SuperIoChannel("CPU Fan", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #1", 1));
        x.Fans.Add(new SuperIoChannel("System Fan #2", 2));
        x.Fans.Add(new SuperIoChannel("System Fan #3", 3));
        x.Fans.Add(new SuperIoChannel("CPU Optional Fan", 4));
        x.Controls.Add(new SuperIoChannel("CPU Fan", 0));
        x.Controls.Add(new SuperIoChannel("System Fan #1", 1));
        x.Controls.Add(new SuperIoChannel("System Fan #2", 2));
        x.Controls.Add(new SuperIoChannel("System Fan #3", 3));
        x.Controls.Add(new SuperIoChannel("CPU Optional Fan", 4));
        return x;
    }
    private static SuperIoLayout CreateBGigabyte49(IteChip chip, string model)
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
    private static SuperIoLayout CreateCGigabyte0(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("VIN0", 0));
        x.Voltages.Add(V("DDRVTT AB", 1));
        x.Voltages.Add(V("Chipset Core", 2));
        x.Voltages.Add(V("Voltage #4", 3, true));
        x.Voltages.Add(V("CPU VDD18", 4));
        x.Voltages.Add(V("PM_CLDO12", 5));
        x.Voltages.Add(V("Voltage #7", 6, true));
        x.Voltages.Add(V("+3V Standby", 7, 1f, 1f));
        x.Voltages.Add(V("CMOS Battery", 8, 1f, 1f));
        x.Temperatures.Add(new SuperIoChannel("PCIe x8", 0));
        x.Temperatures.Add(new SuperIoChannel("External #2", 1));
        x.Temperatures.Add(new SuperIoChannel("System #2", 2));
        x.Fans.Add(new SuperIoChannel("System Fan #5 / Pump", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #6 / Pump", 1));
        x.Fans.Add(new SuperIoChannel("System Fan #4", 2));
        x.Controls.Add(new SuperIoChannel("System Fan #5 / Pump", 0));
        x.Controls.Add(new SuperIoChannel("System Fan #6 / Pump", 1));
        x.Controls.Add(new SuperIoChannel("System Fan #4", 2));
        return x;
    }
    private static SuperIoLayout CreateCGigabyte1(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("VIN0", 0, 0, 1));
        x.Voltages.Add(V("DDR VTT", 1, 0, 1));
        x.Voltages.Add(V("Chipset Core", 2, 0, 1));
        x.Voltages.Add(V("VIN3", 3, 0, 1));
        x.Voltages.Add(V("CPU VDD18", 4, 0, 1));
        x.Voltages.Add(V("Chipset Core +2.5V", 5, 0.5F, 1));
        x.Voltages.Add(V("+3V Standby", 6, 1, 10));
        x.Voltages.Add(V("CMOS Battery", 7, 0.7F, 1));
        x.Temperatures.Add(new SuperIoChannel("PCIe x8", 0));
        x.Temperatures.Add(new SuperIoChannel("System #2", 2));
        for (int i = 0; i < chip.Fans; i++)
        x.Fans.Add(new SuperIoChannel("Fan #" + (i + 1), i));
        for (int i = 0; i < chip.Controls; i++)
        x.Controls.Add(new SuperIoChannel("Fan #" + (i + 1), i));
        return x;
    }
    private static SuperIoLayout CreateCGigabyte2(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("VCore", 0));
        x.Voltages.Add(V("DDRVTT AB", 1));
        x.Voltages.Add(V("Chipset Core", 2));
        x.Voltages.Add(V("VIN3", 3, true));
        x.Voltages.Add(V("VCCIO", 4));
        x.Voltages.Add(V("Voltage #7", 5, true));
        x.Voltages.Add(V("DDR VPP", 6));
        x.Voltages.Add(V("+3V Standby", 7, 1f, 1f));
        x.Voltages.Add(V("CMOS Battery", 8, 1f, 1f));
        x.Temperatures.Add(new SuperIoChannel("PCIe x8", 0));
        x.Temperatures.Add(new SuperIoChannel("External #2", 1));
        x.Temperatures.Add(new SuperIoChannel("System #2", 2));
        x.Fans.Add(new SuperIoChannel("System Fan #5 / Pump", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #6 / Pump", 1));
        x.Fans.Add(new SuperIoChannel("System Fan #4", 2));
        x.Controls.Add(new SuperIoChannel("System Fan #5 / Pump", 0));
        x.Controls.Add(new SuperIoChannel("System Fan #6 / Pump", 1));
        x.Controls.Add(new SuperIoChannel("System Fan #4", 2));
        return x;
    }
    private static SuperIoLayout CreateCGigabyte3(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Vcore", 0));
        x.Voltages.Add(V("DIMM I/O", 1));
        x.Voltages.Add(V("Chipset +0.82V", 2));
        x.Voltages.Add(V("Voltage #4", 3, true));
        x.Voltages.Add(V("CPU System Agent", 4));
        x.Voltages.Add(V("Chipset +1.8V", 5));
        x.Voltages.Add(V("Voltage #7", 6, true));
        x.Voltages.Add(V("+3V Standby", 7, 10, 10));
        x.Voltages.Add(V("CMOS Battery", 8, 10, 10));
        x.Temperatures.Add(new SuperIoChannel("PCIe x4", 0));
        x.Temperatures.Add(new SuperIoChannel("External #2", 1));
        x.Temperatures.Add(new SuperIoChannel("System #2", 2));
        x.Fans.Add(new SuperIoChannel("System Fan #5 / Pump", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #6 / Pump", 1));
        x.Fans.Add(new SuperIoChannel("System Fan #4", 2));
        x.Controls.Add(new SuperIoChannel("System Fan #5 / Pump", 0));
        x.Controls.Add(new SuperIoChannel("System Fan #6 / Pump", 1));
        x.Controls.Add(new SuperIoChannel("System Fan #4", 2));
        return x;
    }
    private static SuperIoLayout CreateCGigabyte4(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("VIN0", 0));
        x.Voltages.Add(V("Voltage #2", 1, true));
        x.Voltages.Add(V("PM_VCC18", 2));
        x.Voltages.Add(V("VIN3", 3));
        x.Voltages.Add(V("CPU VDD18", 4));
        x.Voltages.Add(V("PM_VDD1V", 5));
        x.Voltages.Add(V("VIN6", 6));
        x.Voltages.Add(V("+3V Standby", 7, 1, 1));
        x.Voltages.Add(V("CMOS Battery", 8, 1, 1));
        x.Temperatures.Add(new SuperIoChannel("PCIe x4", 0));
        x.Temperatures.Add(new SuperIoChannel("External #2", 1));
        x.Temperatures.Add(new SuperIoChannel("System #2", 2));
        x.Fans.Add(new SuperIoChannel("System Fan #5 / Pump", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #6 / Pump", 1));
        x.Fans.Add(new SuperIoChannel("System Fan #4 ", 2));
        x.Controls.Add(new SuperIoChannel("System Fan #5 / Pump", 0));
        x.Controls.Add(new SuperIoChannel("System Fan #6 / Pump", 1));
        x.Controls.Add(new SuperIoChannel("System Fan #4", 2));
        return x;
    }
    private static SuperIoLayout CreateCGigabyte5(IteChip chip, string model)
    {
        var x = new SuperIoLayout();
        x.Voltages.Add(V("Voltage #1", 0, true));
        x.Voltages.Add(V("Voltage #2", 1, true));
        x.Voltages.Add(V("Voltage #3", 2, true));
        x.Voltages.Add(V("Voltage #4", 3, true));
        x.Voltages.Add(V("Voltage #5", 4, true));
        x.Voltages.Add(V("Voltage #6", 5, true));
        x.Voltages.Add(V("Voltage #7", 6, true));
        x.Voltages.Add(V("+3V Standby", 7, 10, 10));
        x.Voltages.Add(V("CMOS Battery", 8, 10, 10));
        x.Temperatures.Add(new SuperIoChannel("PCIe x4", 0));
        x.Temperatures.Add(new SuperIoChannel("External #2", 1));
        x.Temperatures.Add(new SuperIoChannel("System #2", 2));
        x.Fans.Add(new SuperIoChannel("System Fan #5 / Pump", 0));
        x.Fans.Add(new SuperIoChannel("System Fan #6 / Pump", 1));
        x.Fans.Add(new SuperIoChannel("System Fan #4", 2));
        x.Controls.Add(new SuperIoChannel("System Fan #5 / Pump", 0));
        x.Controls.Add(new SuperIoChannel("System Fan #6 / Pump", 1));
        x.Controls.Add(new SuperIoChannel("System Fan #4", 2));
        return x;
    }
    private static SuperIoLayout CreateCGigabyte6(IteChip chip, string model)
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
