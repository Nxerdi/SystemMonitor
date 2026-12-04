// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
namespace SystemMonitor.Hardware.Native.Pawn.SuperIo;

internal static class AsusLayouts
{
    private static string Normalize(string value) => new(value.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
    private static readonly Dictionary<string, string> ModelAliases = BuildAliases();
    private static Dictionary<string, string> BuildAliases()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        map[Normalize("B150M_C")] = "B150M_C";
        map[Normalize("B150M-C")] = "B150M_C";
        map[Normalize("B150M_C_D3")] = "B150M_C_D3";
        map[Normalize("B150M-C D3")] = "B150M_C_D3";
        map[Normalize("P8P67")] = "P8P67";
        map[Normalize("P8P67 REV 3.1")] = "P8P67";
        map[Normalize("P8P67_EVO")] = "P8P67_EVO";
        map[Normalize("P8P67 EVO")] = "P8P67_EVO";
        map[Normalize("P8P67_M_PRO")] = "P8P67_M_PRO";
        map[Normalize("P8P67-M PRO")] = "P8P67_M_PRO";
        map[Normalize("P8P67_PRO")] = "P8P67_PRO";
        map[Normalize("P8P67 PRO")] = "P8P67_PRO";
        map[Normalize("P8Z68_V_PRO")] = "P8Z68_V_PRO";
        map[Normalize("P8Z68-V PRO")] = "P8Z68_V_PRO";
        map[Normalize("P8Z77_V")] = "P8Z77_V";
        map[Normalize("P8Z77-V")] = "P8Z77_V";
        map[Normalize("P9X79")] = "P9X79";
        map[Normalize("PRIME_B650_PLUS")] = "PRIME_B650_PLUS";
        map[Normalize("PRIME B650-PLUS")] = "PRIME_B650_PLUS";
        map[Normalize("PRIME_X870_P")] = "PRIME_X870_P";
        map[Normalize("PRIME X870-P")] = "PRIME_X870_P";
        map[Normalize("PROART_B760_CREATOR_D4")] = "PROART_B760_CREATOR_D4";
        map[Normalize("PROART B760-CREATOR D4")] = "PROART_B760_CREATOR_D4";
        map[Normalize("PROART_X670E_CREATOR_WIFI")] = "PROART_X670E_CREATOR_WIFI";
        map[Normalize("PROART X670E-CREATOR WIFI")] = "PROART_X670E_CREATOR_WIFI";
        map[Normalize("PROART_X870E_CREATOR_WIFI")] = "PROART_X870E_CREATOR_WIFI";
        map[Normalize("PROART X870E-CREATOR WIFI")] = "PROART_X870E_CREATOR_WIFI";
        map[Normalize("ROG_CROSSHAIR_VIII_DARK_HERO")] = "ROG_CROSSHAIR_VIII_DARK_HERO";
        map[Normalize("ROG CROSSHAIR VIII DARK HERO")] = "ROG_CROSSHAIR_VIII_DARK_HERO";
        map[Normalize("ROG_CROSSHAIR_VIII_FORMULA")] = "ROG_CROSSHAIR_VIII_FORMULA";
        map[Normalize("ROG CROSSHAIR VIII FORMULA")] = "ROG_CROSSHAIR_VIII_FORMULA";
        map[Normalize("ROG_CROSSHAIR_VIII_HERO")] = "ROG_CROSSHAIR_VIII_HERO";
        map[Normalize("ROG CROSSHAIR VIII HERO")] = "ROG_CROSSHAIR_VIII_HERO";
        map[Normalize("ROG_CROSSHAIR_VIII_HERO_WIFI")] = "ROG_CROSSHAIR_VIII_HERO_WIFI";
        map[Normalize("ROG CROSSHAIR VIII HERO (WI-FI)")] = "ROG_CROSSHAIR_VIII_HERO_WIFI";
        map[Normalize("ROG_CROSSHAIR_X670E_GENE")] = "ROG_CROSSHAIR_X670E_GENE";
        map[Normalize("ROG CROSSHAIR X670E GENE")] = "ROG_CROSSHAIR_X670E_GENE";
        map[Normalize("ROG_CROSSHAIR_X670E_HERO")] = "ROG_CROSSHAIR_X670E_HERO";
        map[Normalize("ROG CROSSHAIR X670E HERO")] = "ROG_CROSSHAIR_X670E_HERO";
        map[Normalize("ROG_CROSSHAIR_X870E_APEX")] = "ROG_CROSSHAIR_X870E_APEX";
        map[Normalize("ROG CROSSHAIR X870E APEX")] = "ROG_CROSSHAIR_X870E_APEX";
        map[Normalize("ROG_CROSSHAIR_X870E_HERO")] = "ROG_CROSSHAIR_X870E_HERO";
        map[Normalize("ROG CROSSHAIR X870E HERO")] = "ROG_CROSSHAIR_X870E_HERO";
        map[Normalize("ROG_MAXIMUS_XII_Z490_FORMULA")] = "ROG_MAXIMUS_XII_Z490_FORMULA";
        map[Normalize("ROG MAXIMUS XII FORMULA")] = "ROG_MAXIMUS_XII_Z490_FORMULA";
        map[Normalize("ROG_MAXIMUS_XI_FORMULA")] = "ROG_MAXIMUS_XI_FORMULA";
        map[Normalize("ROG MAXIMUS XI FORMULA")] = "ROG_MAXIMUS_XI_FORMULA";
        map[Normalize("ROG_MAXIMUS_X_APEX")] = "ROG_MAXIMUS_X_APEX";
        map[Normalize("ROG MAXIMUS X APEX")] = "ROG_MAXIMUS_X_APEX";
        map[Normalize("ROG_MAXIMUS_X_HERO_WIFI_AC")] = "ROG_MAXIMUS_X_HERO_WIFI_AC";
        map[Normalize("ROG MAXIMUS X HERO (WI-FI AC)")] = "ROG_MAXIMUS_X_HERO_WIFI_AC";
        map[Normalize("ROG_MAXIMUS_Z690_EXTREME_GLACIAL")] = "ROG_MAXIMUS_Z690_EXTREME_GLACIAL";
        map[Normalize("ROG MAXIMUS Z690 EXTREME GLACIAL")] = "ROG_MAXIMUS_Z690_EXTREME_GLACIAL";
        map[Normalize("ROG_MAXIMUS_Z690_FORMULA")] = "ROG_MAXIMUS_Z690_FORMULA";
        map[Normalize("ROG MAXIMUS Z690 FORMULA")] = "ROG_MAXIMUS_Z690_FORMULA";
        map[Normalize("ROG_MAXIMUS_Z690_HERO")] = "ROG_MAXIMUS_Z690_HERO";
        map[Normalize("ROG MAXIMUS Z690 HERO")] = "ROG_MAXIMUS_Z690_HERO";
        map[Normalize("ROG_MAXIMUS_Z790_DARK_HERO")] = "ROG_MAXIMUS_Z790_DARK_HERO";
        map[Normalize("ROG MAXIMUS Z790 DARK HERO")] = "ROG_MAXIMUS_Z790_DARK_HERO";
        map[Normalize("ROG_MAXIMUS_Z790_HERO")] = "ROG_MAXIMUS_Z790_HERO";
        map[Normalize("ROG MAXIMUS Z790 HERO")] = "ROG_MAXIMUS_Z790_HERO";
        map[Normalize("ROG_STRIX_B550_F_GAMING_WIFI")] = "ROG_STRIX_B550_F_GAMING_WIFI";
        map[Normalize("ROG STRIX B550-F GAMING (WI-FI)")] = "ROG_STRIX_B550_F_GAMING_WIFI";
        map[Normalize("ROG_STRIX_B550_I_GAMING")] = "ROG_STRIX_B550_I_GAMING";
        map[Normalize("ROG STRIX B550-I GAMING")] = "ROG_STRIX_B550_I_GAMING";
        map[Normalize("ROG_STRIX_B760_I_GAMING_WIFI")] = "ROG_STRIX_B760_I_GAMING_WIFI";
        map[Normalize("ROG STRIX B760-I GAMING WIFI")] = "ROG_STRIX_B760_I_GAMING_WIFI";
        map[Normalize("ROG_STRIX_B850_A_GAMING_WIFI")] = "ROG_STRIX_B850_A_GAMING_WIFI";
        map[Normalize("ROG STRIX B850-A GAMING WIFI")] = "ROG_STRIX_B850_A_GAMING_WIFI";
        map[Normalize("ROG_STRIX_B850_E_GAMING_WIFI")] = "ROG_STRIX_B850_E_GAMING_WIFI";
        map[Normalize("ROG STRIX B850-E GAMING WIFI")] = "ROG_STRIX_B850_E_GAMING_WIFI";
        map[Normalize("ROG_STRIX_B850_I_GAMING_WIFI")] = "ROG_STRIX_B850_I_GAMING_WIFI";
        map[Normalize("ROG STRIX B850-I GAMING WIFI")] = "ROG_STRIX_B850_I_GAMING_WIFI";
        map[Normalize("ROG_STRIX_X570_I_GAMING")] = "ROG_STRIX_X570_I_GAMING";
        map[Normalize("ROG STRIX X570-I GAMING")] = "ROG_STRIX_X570_I_GAMING";
        map[Normalize("ROG_STRIX_X670E_A_GAMING_WIFI")] = "ROG_STRIX_X670E_A_GAMING_WIFI";
        map[Normalize("ROG STRIX X670E-A GAMING WIFI")] = "ROG_STRIX_X670E_A_GAMING_WIFI";
        map[Normalize("ROG_STRIX_X670E_E_GAMING_WIFI")] = "ROG_STRIX_X670E_E_GAMING_WIFI";
        map[Normalize("ROG STRIX X670E-E GAMING WIFI")] = "ROG_STRIX_X670E_E_GAMING_WIFI";
        map[Normalize("ROG_STRIX_X670E_F_GAMING_WIFI")] = "ROG_STRIX_X670E_F_GAMING_WIFI";
        map[Normalize("ROG STRIX X670E-F GAMING WIFI")] = "ROG_STRIX_X670E_F_GAMING_WIFI";
        map[Normalize("ROG_STRIX_X870E_E_GAMING_WIFI")] = "ROG_STRIX_X870E_E_GAMING_WIFI";
        map[Normalize("ROG STRIX X870E-E GAMING WIFI")] = "ROG_STRIX_X870E_E_GAMING_WIFI";
        map[Normalize("ROG_STRIX_X870_I_GAMING_WIFI")] = "ROG_STRIX_X870_I_GAMING_WIFI";
        map[Normalize("ROG STRIX X870-I GAMING WIFI")] = "ROG_STRIX_X870_I_GAMING_WIFI";
        map[Normalize("ROG_STRIX_Z790_E_GAMING_WIFI_II")] = "ROG_STRIX_Z790_E_GAMING_WIFI_II";
        map[Normalize("ROG STRIX Z790-E GAMING WIFI II")] = "ROG_STRIX_Z790_E_GAMING_WIFI_II";
        map[Normalize("ROG_ZENITH_II_EXTREME")] = "ROG_ZENITH_II_EXTREME";
        map[Normalize("ROG ZENITH II EXTREME")] = "ROG_ZENITH_II_EXTREME";
        map[Normalize("TUF_GAMING_B550M_PLUS_WIFI")] = "TUF_GAMING_B550M_PLUS_WIFI";
        map[Normalize("TUF GAMING B550M-PLUS (WI-FI)")] = "TUF_GAMING_B550M_PLUS_WIFI";
        map[Normalize("TUF_GAMING_B760M_PLUS_WIFI_D4")] = "TUF_GAMING_B760M_PLUS_WIFI_D4";
        map[Normalize("TUF GAMING B760M-PLUS WIFI D4")] = "TUF_GAMING_B760M_PLUS_WIFI_D4";
        map[Normalize("TUF_GAMING_B850M_PLUS_II")] = "TUF_GAMING_B850M_PLUS_II";
        map[Normalize("TUF GAMING B850M-PLUS II")] = "TUF_GAMING_B850M_PLUS_II";
        map[Normalize("TUF_GAMING_B850_BTF_WIFI_W")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("Acer")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("AMD")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("Alienware")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("AOpen")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("Apple")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("ASRock")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("ASUSTeK")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("ASUS ")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("Biostar")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("Clevo")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("Dell")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("DFI")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("DFI Inc")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("ECS")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("ELITEGROUP")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("EPoX COMPUTER CO., LTD")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("EVGA")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("FIC")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("First International Computer")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("Foxconn")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("Framework")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("Fujitsu")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("Gigabyte")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("Hewlett-Packard")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("HP")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("IBM")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("Intel")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("Intel Corp")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("Jetway")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("Lenovo")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("LattePanda")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("Medion")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("Microsoft")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("Micro-Star International")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("MSI")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("NEC ")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("NEC")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("Pegatron")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("Samsung")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("Sapphire")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("Shuttle")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("Sony")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("Supermicro")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("Toshiba")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("XFX")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("Zotac")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("To be filled by O.E.M.")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("TUF GAMING B850-BTF WIFI W")] = "TUF_GAMING_B850_BTF_WIFI_W";
        map[Normalize("TUF_GAMING_X570_PLUS_WIFI")] = "TUF_GAMING_X570_PLUS_WIFI";
        map[Normalize("TUF GAMING X570-PLUS (WI-FI)")] = "TUF_GAMING_X570_PLUS_WIFI";
        map[Normalize("TUF_GAMING_X870_PRO_WIFI7_W_NEO")] = "TUF_GAMING_X870_PRO_WIFI7_W_NEO";
        map[Normalize("TUF GAMING X870-PRO WIFI7 W NEO")] = "TUF_GAMING_X870_PRO_WIFI7_W_NEO";
        map[Normalize("Z170_A")] = "Z170_A";
        map[Normalize("Z170-A")] = "Z170_A";
        return map;
    }
    public static bool TryGet(NuvotonChip chip, string product, out SuperIoLayout layout)
    {
        string key = Normalize(product);
        if (!ModelAliases.TryGetValue(key, out string? model)) model = key;
        string kind = chip.Id is "nct6771f" or "nct6776f" ? "F" : chip.Id is "nct6686d" or "nct6687d" ? "E" : "D";
        layout = (kind, model) switch
        {
            ("D", "B150M_C") => CreateD7(chip, model),
            ("D", "B150M_C_D3") => CreateD7(chip, model),
            ("D", "P8Z77_V") => CreateD4(chip, model),
            ("D", "PRIME_B650_PLUS") => CreateD26(chip, model),
            ("D", "PRIME_X870_P") => CreateD31(chip, model),
            ("D", "PROART_B760_CREATOR_D4") => CreateD36(chip, model),
            ("D", "PROART_X670E_CREATOR_WIFI") => CreateD30(chip, model),
            ("D", "PROART_X870E_CREATOR_WIFI") => CreateD35(chip, model),
            ("D", "ROG_CROSSHAIR_VIII_DARK_HERO") => CreateD11(chip, model),
            ("D", "ROG_CROSSHAIR_VIII_FORMULA") => CreateD11(chip, model),
            ("D", "ROG_CROSSHAIR_VIII_HERO") => CreateD11(chip, model),
            ("D", "ROG_CROSSHAIR_VIII_HERO_WIFI") => CreateD11(chip, model),
            ("D", "ROG_CROSSHAIR_X670E_GENE") => CreateD27(chip, model),
            ("D", "ROG_CROSSHAIR_X670E_HERO") => CreateD27(chip, model),
            ("D", "ROG_CROSSHAIR_X870E_APEX") => CreateD33(chip, model),
            ("D", "ROG_CROSSHAIR_X870E_HERO") => CreateD34(chip, model),
            ("D", "ROG_MAXIMUS_XII_Z490_FORMULA") => CreateD13(chip, model),
            ("D", "ROG_MAXIMUS_XI_FORMULA") => CreateD12(chip, model),
            ("D", "ROG_MAXIMUS_X_APEX") => CreateD5(chip, model),
            ("D", "ROG_MAXIMUS_X_HERO_WIFI_AC") => CreateD14(chip, model),
            ("D", "ROG_MAXIMUS_Z690_EXTREME_GLACIAL") => CreateD17(chip, model),
            ("D", "ROG_MAXIMUS_Z690_FORMULA") => CreateD15(chip, model),
            ("D", "ROG_MAXIMUS_Z690_HERO") => CreateD16(chip, model),
            ("D", "ROG_MAXIMUS_Z790_DARK_HERO") => CreateD19(chip, model),
            ("D", "ROG_MAXIMUS_Z790_HERO") => CreateD18(chip, model),
            ("D", "ROG_STRIX_B550_F_GAMING_WIFI") => CreateD25(chip, model),
            ("D", "ROG_STRIX_B550_I_GAMING") => CreateD22(chip, model),
            ("D", "ROG_STRIX_B760_I_GAMING_WIFI") => CreateD20(chip, model),
            ("D", "ROG_STRIX_B850_A_GAMING_WIFI") => CreateD37(chip, model),
            ("D", "ROG_STRIX_B850_E_GAMING_WIFI") => CreateD38(chip, model),
            ("D", "ROG_STRIX_B850_I_GAMING_WIFI") => CreateD39(chip, model),
            ("D", "ROG_STRIX_X570_I_GAMING") => CreateD24(chip, model),
            ("D", "ROG_STRIX_X670E_A_GAMING_WIFI") => CreateD28(chip, model),
            ("D", "ROG_STRIX_X670E_E_GAMING_WIFI") => CreateD28(chip, model),
            ("D", "ROG_STRIX_X670E_F_GAMING_WIFI") => CreateD28(chip, model),
            ("D", "ROG_STRIX_X870E_E_GAMING_WIFI") => CreateD29(chip, model),
            ("D", "ROG_STRIX_X870_I_GAMING_WIFI") => CreateD32(chip, model),
            ("D", "ROG_STRIX_Z790_E_GAMING_WIFI_II") => CreateD21(chip, model),
            ("D", "ROG_ZENITH_II_EXTREME") => CreateD23(chip, model),
            ("D", "TUF_GAMING_B550M_PLUS_WIFI") => CreateD9(chip, model),
            ("D", "TUF_GAMING_B760M_PLUS_WIFI_D4") => CreateD10(chip, model),
            ("D", "TUF_GAMING_B850M_PLUS_II") => CreateD40(chip, model),
            ("D", "TUF_GAMING_B850_BTF_WIFI_W") => CreateD37(chip, model),
            ("D", "TUF_GAMING_X570_PLUS_WIFI") => CreateD8(chip, model),
            ("D", "TUF_GAMING_X870_PRO_WIFI7_W_NEO") => CreateD37(chip, model),
            ("D", "Z170_A") => CreateD6(chip, model),
            ("F", "P8P67") => CreateF0(chip, model),
            ("F", "P8P67_EVO") => CreateF0(chip, model),
            ("F", "P8P67_M_PRO") => CreateF1(chip, model),
            ("F", "P8P67_PRO") => CreateF0(chip, model),
            ("F", "P8Z68_V_PRO") => CreateF2(chip, model),
            ("F", "P9X79") => CreateF3(chip, model),
            _ => null!
        };
        return layout is not null;
    }
    private static SuperIoLayout CreateF0(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
    x.Voltages.Add(new SuperIoChannel("Vcore", 0));
    x.Voltages.Add(new SuperIoChannel("+12V", 1, 11, 1));
    x.Voltages.Add(new SuperIoChannel("AVCC", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+3.3V", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+5V", 4, 12, 3));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 8, 34, 34));
    x.Temperatures.Add(new SuperIoChannel("CPU", 0));
    x.Temperatures.Add(new SuperIoChannel("Auxiliary", 2));
    x.Temperatures.Add(new SuperIoChannel("Motherboard", 3));
    x.Fans.Add(new SuperIoChannel("Chassis Fan #1", 0));
    x.Fans.Add(new SuperIoChannel("CPU Fan", 1));
    x.Fans.Add(new SuperIoChannel("Power Fan", 2));
    x.Fans.Add(new SuperIoChannel("Chassis Fan #2", 3));
    x.Controls.Add(new SuperIoChannel("Chassis Fan #2", 0));
    x.Controls.Add(new SuperIoChannel("CPU Fan", 1));
    x.Controls.Add(new SuperIoChannel("Chassis Fan #1", 2));
        return x;
    }
    private static SuperIoLayout CreateF1(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
    x.Voltages.Add(new SuperIoChannel("Vcore", 0));
    x.Voltages.Add(new SuperIoChannel("+12V", 1, 11, 1));
    x.Voltages.Add(new SuperIoChannel("AVCC", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+3.3V", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+5V", 4, 12, 3));
    x.Voltages.Add(new SuperIoChannel("Voltage #6", 5, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #7", 6, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 8, 34, 34));
    x.Temperatures.Add(new SuperIoChannel("CPU", 0));
    x.Temperatures.Add(new SuperIoChannel("Motherboard", 3));
    x.Fans.Add(new SuperIoChannel("Chassis Fan #1", 0));
    x.Fans.Add(new SuperIoChannel("CPU Fan", 1));
    x.Fans.Add(new SuperIoChannel("Chassis Fan #2", 2));
    x.Fans.Add(new SuperIoChannel("Power Fan", 3));
    x.Fans.Add(new SuperIoChannel("Auxiliary Fan", 4));
        return x;
    }
    private static SuperIoLayout CreateF2(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
    x.Voltages.Add(new SuperIoChannel("Vcore", 0));
    x.Voltages.Add(new SuperIoChannel("+12V", 1, 11, 1));
    x.Voltages.Add(new SuperIoChannel("AVCC", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+3.3V", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+5V", 4, 12, 3));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 8, 34, 34));
    x.Temperatures.Add(new SuperIoChannel("CPU", 0));
    x.Temperatures.Add(new SuperIoChannel("Auxiliary", 2));
    x.Temperatures.Add(new SuperIoChannel("Motherboard", 3));
    for (int i = 0; i < chip.Fans; i++)
        x.Fans.Add(new SuperIoChannel("Fan #" + (i + 1), i));
    for (int i = 0; i < chip.Controls; i++)
        x.Controls.Add(new SuperIoChannel("Fan #" + (i + 1), i));
        return x;
    }
    private static SuperIoLayout CreateF3(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
    x.Voltages.Add(new SuperIoChannel("Vcore", 0));
    x.Voltages.Add(new SuperIoChannel("+12V", 1, 11, 1));
    x.Voltages.Add(new SuperIoChannel("AVCC", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+3.3V", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+5V", 4, 12, 3));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 8, 34, 34));
    x.Temperatures.Add(new SuperIoChannel("CPU", 0));
    x.Temperatures.Add(new SuperIoChannel("Motherboard", 3));
    for (int i = 0; i < chip.Fans; i++)
        x.Fans.Add(new SuperIoChannel("Fan #" + (i + 1), i));
    for (int i = 0; i < chip.Controls; i++)
        x.Controls.Add(new SuperIoChannel("Fan #" + (i + 1), i));
        return x;
    }
    private static SuperIoLayout CreateD4(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
    x.Voltages.Add(new SuperIoChannel("Vcore", 0));
    x.Voltages.Add(new SuperIoChannel("Voltage #2", 1, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("AVCC", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+3.3V", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("Voltage #5", 4, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #6", 5, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #7", 6, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 8, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CPU Termination", 9));
    x.Voltages.Add(new SuperIoChannel("Voltage #11", 10, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #12", 11, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #13", 12, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #14", 13, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #15", 14, 0, 1, 0, true));
    x.Temperatures.Add(new SuperIoChannel("CPU Core", 0));
    x.Temperatures.Add(new SuperIoChannel("Auxiliary", 1));
    x.Temperatures.Add(new SuperIoChannel("Motherboard", 2));
    x.Fans.Add(new SuperIoChannel("Chassis Fan #1", 0));
    x.Fans.Add(new SuperIoChannel("CPU Fan", 1));
    x.Fans.Add(new SuperIoChannel("Chassis Fan #2", 2));
    x.Fans.Add(new SuperIoChannel("Chassis Fan #3", 3));
    x.Controls.Add(new SuperIoChannel("Chassis Fan #1", 0));
    x.Controls.Add(new SuperIoChannel("CPU Fan", 1));
    x.Controls.Add(new SuperIoChannel("Chassis Fan #2", 2));
    x.Controls.Add(new SuperIoChannel("Chassis Fan #3", 3));
        return x;
    }
    private static SuperIoLayout CreateD5(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
    x.Voltages.Add(new SuperIoChannel("Vcore", 0, 2, 2));
    x.Voltages.Add(new SuperIoChannel("+5V", 1, 4, 1));
    x.Voltages.Add(new SuperIoChannel("AVSB", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+3.3V", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+12V", 4, 11, 1));
    x.Voltages.Add(new SuperIoChannel("Voltage #6", 5, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("CPU Graphics", 6, 2, 2));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 8, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CPU Termination", 9));
    x.Voltages.Add(new SuperIoChannel("DIMM", 10, 1, 1));
    x.Voltages.Add(new SuperIoChannel("CPU System Agent", 11));
    x.Voltages.Add(new SuperIoChannel("PCH Core", 12));
    x.Voltages.Add(new SuperIoChannel("Phase Locked Loop", 13));
    x.Voltages.Add(new SuperIoChannel("CPU VCCIO/IMC", 14));
    x.Temperatures.Add(new SuperIoChannel("CPU (PECI)", 0));
    x.Temperatures.Add(new SuperIoChannel("T2", 1));
    x.Temperatures.Add(new SuperIoChannel("T1", 2));
    x.Temperatures.Add(new SuperIoChannel("CPU", 3));
    x.Temperatures.Add(new SuperIoChannel("PCH", 4));
    x.Temperatures.Add(new SuperIoChannel("Temperature #4", 5));
    x.Temperatures.Add(new SuperIoChannel("Temperature #5", 6));
    x.Fans.Add(new SuperIoChannel("Chassis Fan #1", 0));
    x.Fans.Add(new SuperIoChannel("CPU Fan", 1));
    x.Fans.Add(new SuperIoChannel("Chassis Fan #2", 2));
    x.Fans.Add(new SuperIoChannel("Chassis Fan #3", 3));
    x.Fans.Add(new SuperIoChannel("AIO Pump", 4));
    x.Controls.Add(new SuperIoChannel("Chassis Fan #1", 0));
    x.Controls.Add(new SuperIoChannel("CPU Fan", 1));
    x.Controls.Add(new SuperIoChannel("Chassis Fan #2", 2));
    x.Controls.Add(new SuperIoChannel("Chassis Fan #3", 3));
    x.Controls.Add(new SuperIoChannel("AIO Pump", 4));
        return x;
    }
    private static SuperIoLayout CreateD6(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
        string[] fanControlNames;
    x.Voltages.Add(new SuperIoChannel("Vcore", 0, 2, 2));
    x.Voltages.Add(new SuperIoChannel("+5V", 1, 4, 1));
    x.Voltages.Add(new SuperIoChannel("AVSB", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+3.3V", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+12V", 4, 11, 1));
    x.Voltages.Add(new SuperIoChannel("Voltage #6", 5, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("CPU Graphics", 6, 2, 2));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 8, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CPU Termination", 9));
    x.Voltages.Add(new SuperIoChannel("DIMM", 10, 1, 1));
    x.Voltages.Add(new SuperIoChannel("CPU System Agent", 11));
    x.Voltages.Add(new SuperIoChannel("PCH Core", 12));
    x.Voltages.Add(new SuperIoChannel("Phase Locked Loop", 13));
    x.Voltages.Add(new SuperIoChannel("CPU VCCIO/IMC", 14));
    x.Temperatures.Add(new SuperIoChannel("CPU (PECI)", 0));
    x.Temperatures.Add(new SuperIoChannel("CPU", 1));
    x.Temperatures.Add(new SuperIoChannel("Motherboard", 2));
    x.Temperatures.Add(new SuperIoChannel("CPU", 3));
    x.Temperatures.Add(new SuperIoChannel("PCH", 4));
    x.Temperatures.Add(new SuperIoChannel("Temperature #4", 5));
    x.Temperatures.Add(new SuperIoChannel("Temperature #5", 6));
    string[] fanNames = ["Chassis Fan 1", "CPU Fan", "Chassis Fan 2", "Chassis Fan 3", "Chassis Fan 4", "CPU Fan Optional"];
    fanControlNames = ["Chassis Fan 1", "CPU Fan", "Chassis Fan 2", "Chassis Fan 3", "Chassis Fan 4", "Water Pump"];
    for (int i = 0; i < fanNames.Length; i++)
        x.Fans.Add(new SuperIoChannel(fanNames[i], i));
    for (int i = 0; i < fanControlNames.Length; i++)
        x.Controls.Add(new SuperIoChannel(fanControlNames[i], i));
        return x;
    }
    private static SuperIoLayout CreateD7(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
    x.Voltages.Add(new SuperIoChannel("Vcore", 0, 2, 2));
    x.Voltages.Add(new SuperIoChannel("+5V", 1, 4, 1));
    x.Voltages.Add(new SuperIoChannel("AVSB", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+3.3V", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+12V", 4, 11, 1));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 8, 34, 34));
    x.Voltages.Add(new SuperIoChannel("PCH", 9));
    x.Temperatures.Add(new SuperIoChannel("CPU (PECI)", 0));
    x.Temperatures.Add(new SuperIoChannel("CPU", 1));
    x.Temperatures.Add(new SuperIoChannel("Motherboard", 2));
    x.Fans.Add(new SuperIoChannel("CPU Fan", 1));
    x.Fans.Add(new SuperIoChannel("Chassis Fan #1", 0));
    x.Fans.Add(new SuperIoChannel("Chassis Fan #2", 2));
    x.Controls.Add(new SuperIoChannel("CPU Fan", 1));
    x.Controls.Add(new SuperIoChannel("System Fan #1", 0));
    x.Controls.Add(new SuperIoChannel("System Fan #2", 2));
        return x;
    }
    private static SuperIoLayout CreateD8(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
    x.Voltages.Add(new SuperIoChannel("Vcore", 0));
    x.Voltages.Add(new SuperIoChannel("+5V", 1, 4, 1));
    x.Voltages.Add(new SuperIoChannel("AVSB", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+3.3V", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+12V", 4, 11, 1));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 8, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CPU Termination", 9));
    x.Temperatures.Add(new SuperIoChannel("CPU", 22));
    x.Temperatures.Add(new SuperIoChannel("Motherboard", 2));
    x.Temperatures.Add(new SuperIoChannel("Chipset", 10));
    x.Fans.Add(new SuperIoChannel("CPU Fan", 1));
    x.Fans.Add(new SuperIoChannel("CPU Optional Fan", 6));
    x.Fans.Add(new SuperIoChannel("Chassis Fan #1", 0));
    x.Fans.Add(new SuperIoChannel("Chassis Fan #2", 2));
    x.Fans.Add(new SuperIoChannel("Chassis Fan #3", 3));
    x.Fans.Add(new SuperIoChannel("Chipset Fan", 4));
    x.Fans.Add(new SuperIoChannel("AIO Pump", 5));
    x.Controls.Add(new SuperIoChannel("CPU Fan", 1));
    x.Controls.Add(new SuperIoChannel("CPU Optional Fan", 6));
    x.Controls.Add(new SuperIoChannel("Chassis Fan #1", 0));
    x.Controls.Add(new SuperIoChannel("Chassis Fan #2", 2));
    x.Controls.Add(new SuperIoChannel("Chassis Fan #3", 3));
    x.Controls.Add(new SuperIoChannel("Chipset Fan", 4));
    x.Controls.Add(new SuperIoChannel("AIO Pump", 5));
        return x;
    }
    private static SuperIoLayout CreateD9(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
    x.Voltages.Add(new SuperIoChannel("Vcore", 0));
    x.Voltages.Add(new SuperIoChannel("Voltage #2", 1, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("AVCC", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+3.3V", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("Voltage #5", 4, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #6", 5, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #7", 6, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 8, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CPU Termination", 9));
    x.Voltages.Add(new SuperIoChannel("Voltage #11", 10, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #12", 11, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #13", 12, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #14", 13, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #15", 14, 0, 1, 0, true));
    x.Temperatures.Add(new SuperIoChannel("PECI 0", 0));
    x.Temperatures.Add(new SuperIoChannel("CPU", 1));
    x.Temperatures.Add(new SuperIoChannel("System", 2));
    x.Temperatures.Add(new SuperIoChannel("AUX 0", 3));
    x.Temperatures.Add(new SuperIoChannel("AUX 1", 4));
    x.Temperatures.Add(new SuperIoChannel("AUX 2", 5));
    x.Temperatures.Add(new SuperIoChannel("AUX 3", 6));
    x.Temperatures.Add(new SuperIoChannel("AUX 4", 7));
    x.Temperatures.Add(new SuperIoChannel("SMBus 0", 8));
    x.Temperatures.Add(new SuperIoChannel("SMBus 1", 9));
    x.Temperatures.Add(new SuperIoChannel("PECI 1", 10));
    x.Temperatures.Add(new SuperIoChannel("PCH Chip CPU Max", 11));
    x.Temperatures.Add(new SuperIoChannel("PCH Chip", 12));
    x.Temperatures.Add(new SuperIoChannel("PCH CPU", 13));
    x.Temperatures.Add(new SuperIoChannel("PCH MCH", 14));
    x.Temperatures.Add(new SuperIoChannel("Agent 0 DIMM 0", 15));
    x.Temperatures.Add(new SuperIoChannel("Agent 0 DIMM 1", 16));
    x.Temperatures.Add(new SuperIoChannel("Agent 1 DIMM 0", 17));
    x.Temperatures.Add(new SuperIoChannel("Agent 1 DIMM 1", 18));
    x.Temperatures.Add(new SuperIoChannel("Device 0", 19));
    x.Temperatures.Add(new SuperIoChannel("Device 1", 20));
    x.Temperatures.Add(new SuperIoChannel("PECI 0 Calibrated", 21));
    x.Temperatures.Add(new SuperIoChannel("PECI 1 Calibrated", 22));
    x.Temperatures.Add(new SuperIoChannel("Virtual", 23));
    for (int i = 0; i < chip.Fans; i++)
        x.Fans.Add(new SuperIoChannel("Fan #" + (i + 1), i));
    for (int i = 0; i < chip.Controls; i++)
        x.Controls.Add(new SuperIoChannel("Fan #" + (i + 1), i));
        return x;
    }
    private static SuperIoLayout CreateD10(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
        string[] fanControlNames;
    x.Voltages.Add(new SuperIoChannel("Vcore", 0, 15, 136));
    x.Voltages.Add(new SuperIoChannel("+5V", 1, 4, 1));
    x.Voltages.Add(new SuperIoChannel("AVSB", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+3.3V", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+12V", 4, 11, 1));
    x.Voltages.Add(new SuperIoChannel("Voltage #6", 5, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #7", 6, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 8, 34, 34));
    x.Voltages.Add(new SuperIoChannel("VTT", 9, 1, 1));
    x.Voltages.Add(new SuperIoChannel("DRAM", 10, 1, 1));
    x.Voltages.Add(new SuperIoChannel("Voltage #12", 11, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #13", 12, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #14", 13, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #15", 14, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #16", 15, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #17", 16, 0, 1, 0, true));
    x.Temperatures.Add(new SuperIoChannel("CPU Package", 0));
    x.Temperatures.Add(new SuperIoChannel("Temperature #2", 1));
    x.Temperatures.Add(new SuperIoChannel("Motherboard", 2));
    x.Temperatures.Add(new SuperIoChannel("Temperature #4", 3));
    x.Temperatures.Add(new SuperIoChannel("CPU", 23));
    fanControlNames = ["Chassis Fan 1", "CPU Fan", "CPU Optional Fan", "Chassis Fan 2", "Chassis Fan 3", "AIO Pump"];
    for (int i = 0; i < fanControlNames.Length; i++)
        x.Fans.Add(new SuperIoChannel(fanControlNames[i], i));
    for (int i = 0; i < fanControlNames.Length; i++)
        x.Controls.Add(new SuperIoChannel(fanControlNames[i], i));
        return x;
    }
    private static SuperIoLayout CreateD11(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
        string[] fanControlNames;
    x.Voltages.Add(new SuperIoChannel("Vcore", 0));
    x.Voltages.Add(new SuperIoChannel("Voltage #2", 1, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("AVCC", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+3.3V", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("Voltage #5", 4, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #6", 5, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("CPU SoC", 6));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 8, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CPU Termination", 9));
    x.Voltages.Add(new SuperIoChannel("Voltage #11", 10, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #12", 11, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #13", 12, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("DIMM", 13));
    x.Voltages.Add(new SuperIoChannel("Voltage #15", 14, 0, 1, 0, true));
    x.Temperatures.Add(new SuperIoChannel("PECI 0", 0));
    x.Temperatures.Add(new SuperIoChannel("CPU", 1));
    x.Temperatures.Add(new SuperIoChannel("Motherboard", 2));
    x.Temperatures.Add(new SuperIoChannel("AUX 0", 3));
    x.Temperatures.Add(new SuperIoChannel("AUX 1", 4));
    x.Temperatures.Add(new SuperIoChannel("AUX 2", 5));
    x.Temperatures.Add(new SuperIoChannel("AUX 3", 6));
    x.Temperatures.Add(new SuperIoChannel("AUX 4", 7));
    x.Temperatures.Add(new SuperIoChannel("SMBus 0", 8));
    x.Temperatures.Add(new SuperIoChannel("SMBus 1", 9));
    x.Temperatures.Add(new SuperIoChannel("PECI 1", 10));
    x.Temperatures.Add(new SuperIoChannel("PCH Chip CPU Max", 11));
    x.Temperatures.Add(new SuperIoChannel("PCH Chip", 12));
    x.Temperatures.Add(new SuperIoChannel("PCH CPU", 13));
    x.Temperatures.Add(new SuperIoChannel("PCH MCH", 14));
    x.Temperatures.Add(new SuperIoChannel("Agent 0 DIMM 0", 15));
    x.Temperatures.Add(new SuperIoChannel("Agent 0 DIMM 1", 16));
    x.Temperatures.Add(new SuperIoChannel("Agent 1 DIMM 0", 17));
    x.Temperatures.Add(new SuperIoChannel("Agent 1 DIMM 1", 18));
    x.Temperatures.Add(new SuperIoChannel("Device 0", 19));
    x.Temperatures.Add(new SuperIoChannel("Device 1", 20));
    x.Temperatures.Add(new SuperIoChannel("PECI 0 Calibrated", 21));
    x.Temperatures.Add(new SuperIoChannel("PECI 1 Calibrated", 22));
    x.Temperatures.Add(new SuperIoChannel("Virtual", 23));
    fanControlNames = ["Chassis Fan 1", "CPU Fan", "Chassis Fan 2", "Chassis Fan 3", "High Amp Fan", "Waterpump", "AIO Pump"];
    for (int i = 0; i < fanControlNames.Length; i++)
        x.Fans.Add(new SuperIoChannel(fanControlNames[i], i));
    for (int i = 0; i < fanControlNames.Length; i++)
        x.Controls.Add(new SuperIoChannel(fanControlNames[i], i));
        return x;
    }
    private static SuperIoLayout CreateD12(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
        string[] fanControlNames;
    x.Voltages.Add(new SuperIoChannel("Vcore", 0));
    x.Voltages.Add(new SuperIoChannel("+5V", 1, 4, 1));
    x.Voltages.Add(new SuperIoChannel("AVSB", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+3.3V", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+12V", 4, 11, 1));
    x.Voltages.Add(new SuperIoChannel("VIN8", 5));
    x.Voltages.Add(new SuperIoChannel("CPU Graphics", 6));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 8, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CPU Termination", 9, 1, 1));
    x.Voltages.Add(new SuperIoChannel("DIMM", 10));
    x.Voltages.Add(new SuperIoChannel("CPU VCCIO", 11, 1, 1));
    x.Voltages.Add(new SuperIoChannel("PCH Core", 12));
    x.Voltages.Add(new SuperIoChannel("Phase Locked Loop", 13));
    x.Voltages.Add(new SuperIoChannel("CPU System Agent", 14));
    x.Temperatures.Add(new SuperIoChannel("Motherboard", 0));
    x.Temperatures.Add(new SuperIoChannel("CPU", 1));
    x.Temperatures.Add(new SuperIoChannel("Motherboard", 2));
    x.Temperatures.Add(new SuperIoChannel("CPU (Weighted)", 6));
    x.Temperatures.Add(new SuperIoChannel("CPU (PECI)", 7));
    x.Temperatures.Add(new SuperIoChannel("CPU", 8));
    fanControlNames = ["Chassis Fan 1", "CPU Fan", "Chassis Fan 2", "Chassis Fan 3", "High Amp Fan", "Water Pump+", "AIO Pump"];
    for (int i = 0; i < fanControlNames.Length; i++)
        x.Fans.Add(new SuperIoChannel(fanControlNames[i], i));
    for (int i = 0; i < fanControlNames.Length; i++)
        x.Controls.Add(new SuperIoChannel(fanControlNames[i], i));
        return x;
    }
    private static SuperIoLayout CreateD13(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
        string[] fanControlNames;
    x.Voltages.Add(new SuperIoChannel("Vcore", 0));
    x.Voltages.Add(new SuperIoChannel("+5V", 1, 4, 1));
    x.Voltages.Add(new SuperIoChannel("AVSB", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("3VCC", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+12V", 4, 11, 1));
    x.Voltages.Add(new SuperIoChannel("IVR Atom L2 Cluster #1", 5));
    x.Voltages.Add(new SuperIoChannel("Voltage #7", 6));
    x.Voltages.Add(new SuperIoChannel("3VSB", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("VBat", 8, 34, 34));
    x.Voltages.Add(new SuperIoChannel("VTT", 9, 1, 1));
    x.Voltages.Add(new SuperIoChannel("Voltage #11", 10));
    x.Voltages.Add(new SuperIoChannel("IVR Atom L2 Cluster #0", 11, 1, 1));
    x.Voltages.Add(new SuperIoChannel("PCH", 12));
    x.Voltages.Add(new SuperIoChannel("Voltage #14", 13));
    x.Voltages.Add(new SuperIoChannel("Voltage #15", 14));
    x.Temperatures.Add(new SuperIoChannel("Temperature #1", 0));
    x.Temperatures.Add(new SuperIoChannel("CPU", 1));
    x.Temperatures.Add(new SuperIoChannel("Motherboard", 2));
    x.Temperatures.Add(new SuperIoChannel("Temperature #4", 4));
    x.Temperatures.Add(new SuperIoChannel("Temperature #5", 5));
    x.Temperatures.Add(new SuperIoChannel("Temperature #6", 6));
    x.Temperatures.Add(new SuperIoChannel("Temperature #7", 7));
    x.Temperatures.Add(new SuperIoChannel("PCH", 12));
    x.Temperatures.Add(new SuperIoChannel("Temperature #9", 21));
    fanControlNames = ["Chassis Fan 1", "CPU Fan", "Chassis Fan 2", "Chassis Fan 3", "Chassis Fan 4", "Waterpump", "AIO Pump"];
    for (int i = 0; i < fanControlNames.Length; i++)
        x.Fans.Add(new SuperIoChannel(fanControlNames[i], i));
    for (int i = 0; i < fanControlNames.Length; i++)
        x.Controls.Add(new SuperIoChannel(fanControlNames[i], i));
        return x;
    }
    private static SuperIoLayout CreateD14(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
        string[] fanControlNames;
    x.Voltages.Add(new SuperIoChannel("Vcore", 0, 2, 2));
    x.Voltages.Add(new SuperIoChannel("+5V", 1, 4, 1));
    x.Voltages.Add(new SuperIoChannel("AVSB", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+3.3V", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+12V", 4, 11, 1));
    x.Voltages.Add(new SuperIoChannel("Voltage #6", 5, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("CPU Graphics", 6, 2, 2));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 8, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CPU Termination", 9));
    x.Voltages.Add(new SuperIoChannel("DIMM", 10, 1, 1));
    x.Voltages.Add(new SuperIoChannel("CPU System Agent", 11));
    x.Voltages.Add(new SuperIoChannel("PCH Core", 12));
    x.Voltages.Add(new SuperIoChannel("Phase Locked Loop", 13));
    x.Voltages.Add(new SuperIoChannel("CPU VCCIO/IMC", 14));
    x.Temperatures.Add(new SuperIoChannel("CPU (PECI)", 0));
    x.Temperatures.Add(new SuperIoChannel("T2", 1));
    x.Temperatures.Add(new SuperIoChannel("Motherboard", 2));
    x.Temperatures.Add(new SuperIoChannel("Temperature #3", 4));
    x.Temperatures.Add(new SuperIoChannel("Temperature #4", 5));
    x.Temperatures.Add(new SuperIoChannel("Temperature #5", 6));
    fanControlNames = ["Chassis Fan 1", "CPU Fan", "Chassis Fan 2", "Chassis Fan 3", "AIO Pump", "HAMP"];
    for (int i = 0; i < fanControlNames.Length; i++)
        x.Fans.Add(new SuperIoChannel(fanControlNames[i], i));
    for (int i = 0; i < fanControlNames.Length; i++)
        x.Controls.Add(new SuperIoChannel(fanControlNames[i], i));
        return x;
    }
    private static SuperIoLayout CreateD15(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
        string[] fanControlNames;
    x.Voltages.Add(new SuperIoChannel("Vcore", 0));
    x.Voltages.Add(new SuperIoChannel("+5V", 1, 4, 1));
    x.Voltages.Add(new SuperIoChannel("AVSB", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("3VCC", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+12V", 4, 11, 1));
    x.Voltages.Add(new SuperIoChannel("IVR Atom L2 Cluster #1", 5));
    x.Voltages.Add(new SuperIoChannel("Voltage #7", 6));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 8, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CPU Termination", 9, 1, 1));
    x.Voltages.Add(new SuperIoChannel("Voltage #10", 10));
    x.Voltages.Add(new SuperIoChannel("IVR Atom L2 Cluster #0", 11, 1, 1));
    x.Voltages.Add(new SuperIoChannel("PCH", 12));
    x.Voltages.Add(new SuperIoChannel("Voltage #14", 13));
    x.Voltages.Add(new SuperIoChannel("Voltage #15", 14));
    x.Temperatures.Add(new SuperIoChannel("Temperature #1", 0));
    x.Temperatures.Add(new SuperIoChannel("CPU", 1));
    x.Temperatures.Add(new SuperIoChannel("Motherboard", 2));
    x.Temperatures.Add(new SuperIoChannel("Temperature #4", 4));
    x.Temperatures.Add(new SuperIoChannel("Temperature #5", 5));
    x.Temperatures.Add(new SuperIoChannel("Temperature #6", 6));
    x.Temperatures.Add(new SuperIoChannel("Temperature #7", 7));
    x.Temperatures.Add(new SuperIoChannel("PCH", 12));
    x.Temperatures.Add(new SuperIoChannel("Temperature #9", 21));
    fanControlNames = ["Chassis Fan 1", "CPU Fan", "Chassis Fan 2", "Chassis Fan 3", "Chassis Fan 4", "Waterpump", "AIO Pump"];
    for (int i = 0; i < fanControlNames.Length; i++)
        x.Fans.Add(new SuperIoChannel(fanControlNames[i], i));
    for (int i = 0; i < fanControlNames.Length; i++)
        x.Controls.Add(new SuperIoChannel(fanControlNames[i], i));
        return x;
    }
    private static SuperIoLayout CreateD16(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
        string[] fanControlNames;
    x.Voltages.Add(new SuperIoChannel("Vcore", 0));
    x.Voltages.Add(new SuperIoChannel("+5V", 1, 4, 1));
    x.Voltages.Add(new SuperIoChannel("AVSB", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("3VCC", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+12V", 4, 11, 1));
    x.Voltages.Add(new SuperIoChannel("IVR Atom L2 Cluster #1", 5));
    x.Voltages.Add(new SuperIoChannel("Voltage #7", 6));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 8, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CPU Termination", 9, 1, 1));
    x.Voltages.Add(new SuperIoChannel("Voltage #11", 10));
    x.Voltages.Add(new SuperIoChannel("IVR Atom L2 Cluster #0", 11, 1, 1));
    x.Voltages.Add(new SuperIoChannel("PCH", 12));
    x.Voltages.Add(new SuperIoChannel("Voltage #14 ", 13));
    x.Voltages.Add(new SuperIoChannel("Voltage #15", 14));
    x.Temperatures.Add(new SuperIoChannel("CPU Package", 0));
    x.Temperatures.Add(new SuperIoChannel("CPU (Weighted)", 1));
    x.Temperatures.Add(new SuperIoChannel("Motherboard", 2));
    x.Temperatures.Add(new SuperIoChannel("PCH", 12));
    x.Temperatures.Add(new SuperIoChannel("CPU", 21));
    fanControlNames = ["Chassis Fan 1", "CPU Fan", "Chassis Fan 2", "Chassis Fan 3", "Chassis Fan 4", "Waterpump", "AIO Pump"];
    for (int i = 0; i < fanControlNames.Length; i++)
        x.Fans.Add(new SuperIoChannel(fanControlNames[i], i));
    for (int i = 0; i < fanControlNames.Length; i++)
        x.Controls.Add(new SuperIoChannel(fanControlNames[i], i));
        return x;
    }
    private static SuperIoLayout CreateD17(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
        string[] fanControlNames;
    x.Voltages.Add(new SuperIoChannel("Vcore", 0));
    x.Voltages.Add(new SuperIoChannel("+5V", 1, 4, 1));
    x.Voltages.Add(new SuperIoChannel("AVSB", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("3VCC", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+12V", 4, 11, 1));
    x.Voltages.Add(new SuperIoChannel("IVR Atom L2 Cluster #1", 5));
    x.Voltages.Add(new SuperIoChannel("Voltage #7", 6));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 8, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CPU Termination", 9, 1, 1));
    x.Voltages.Add(new SuperIoChannel("Voltage #11", 10));
    x.Voltages.Add(new SuperIoChannel("IVR Atom L2 Cluster #0", 11, 1, 1));
    x.Voltages.Add(new SuperIoChannel("PCH", 12));
    x.Voltages.Add(new SuperIoChannel("Voltage #14", 13));
    x.Voltages.Add(new SuperIoChannel("Voltage #15", 14));
    x.Temperatures.Add(new SuperIoChannel("Temperature #1", 0));
    x.Temperatures.Add(new SuperIoChannel("CPU", 1));
    x.Temperatures.Add(new SuperIoChannel("Motherboard", 2));
    x.Temperatures.Add(new SuperIoChannel("Temperature #4", 4));
    x.Temperatures.Add(new SuperIoChannel("Temperature #5", 5));
    x.Temperatures.Add(new SuperIoChannel("Temperature #6", 6));
    x.Temperatures.Add(new SuperIoChannel("Temperature #7", 7));
    x.Temperatures.Add(new SuperIoChannel("PCH", 12));
    x.Temperatures.Add(new SuperIoChannel("Temperature #9", 21));
    fanControlNames = ["Chassis Fan 1", "CPU Fan", "Radiator Fan 1", "Radiator Fan 2", "Chassis Fan 2", "Water Pump 1", "Water Pump 2"];
    for (int i = 0; i < fanControlNames.Length; i++)
        x.Fans.Add(new SuperIoChannel(fanControlNames[i], i));
    for (int i = 0; i < fanControlNames.Length; i++)
        x.Controls.Add(new SuperIoChannel(fanControlNames[i], i));
        return x;
    }
    private static SuperIoLayout CreateD18(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
    x.Temperatures.Add(new SuperIoChannel("CPU Package", 0));
    x.Temperatures.Add(new SuperIoChannel("CPU", 1));
    x.Temperatures.Add(new SuperIoChannel("Motherboard", 2));
    x.Temperatures.Add(new SuperIoChannel("Temperature #8", 8));
    x.Temperatures.Add(new SuperIoChannel("Temperature #9", 9));
    x.Temperatures.Add(new SuperIoChannel("Temperature #10", 10));
    x.Temperatures.Add(new SuperIoChannel("Temperature #11", 11));
    x.Temperatures.Add(new SuperIoChannel("Temperature #12", 12));
    x.Temperatures.Add(new SuperIoChannel("Chipset", 13));
    x.Temperatures.Add(new SuperIoChannel("Temperature #14", 14));
    x.Temperatures.Add(new SuperIoChannel("Temperature #15", 15));
    x.Temperatures.Add(new SuperIoChannel("Temperature #16", 16));
    x.Temperatures.Add(new SuperIoChannel("Temperature #17", 17));
    x.Temperatures.Add(new SuperIoChannel("Temperature #18", 18));
    x.Temperatures.Add(new SuperIoChannel("Temperature #19", 19));
    x.Temperatures.Add(new SuperIoChannel("Temperature #20", 20));
    x.Temperatures.Add(new SuperIoChannel("Temperature #21", 21));
    for (int i = 0; i < chip.Fans; i++)
        x.Fans.Add(new SuperIoChannel("Fan #" + (i + 1), i));
    for (int i = 0; i < chip.Controls; i++)
        x.Controls.Add(new SuperIoChannel("Fan #" + (i + 1), i));
        return x;
    }
    private static SuperIoLayout CreateD19(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
    x.Voltages.Add(new SuperIoChannel("Vcore", 0));
    x.Voltages.Add(new SuperIoChannel("+5V", 1, 4, 1));
    x.Voltages.Add(new SuperIoChannel("AVSB", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("3VCC", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+12V", 4, 11, 1));
    x.Voltages.Add(new SuperIoChannel("IVR Atom L2 Cluster #1", 5));
    x.Voltages.Add(new SuperIoChannel("Voltage #6", 6));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 8, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CPU Termination", 9, 1, 1));
    x.Voltages.Add(new SuperIoChannel("Voltage #11", 10, 1, 1));
    x.Voltages.Add(new SuperIoChannel("IVR Atom L2 Cluster #0", 11, 1, 1));
    x.Voltages.Add(new SuperIoChannel("PCH", 12));
    x.Voltages.Add(new SuperIoChannel("CPU System Agent", 13, 1, 1));
    x.Voltages.Add(new SuperIoChannel("CPU Input Auxiliary", 14, 1, 1));
    x.Voltages.Add(new SuperIoChannel("Voltage #15", 15));
    x.Temperatures.Add(new SuperIoChannel("CPU Package", 0));
    x.Temperatures.Add(new SuperIoChannel("Motherboard", 2));
    x.Temperatures.Add(new SuperIoChannel("Chipset", 12));
    x.Temperatures.Add(new SuperIoChannel("PCH", 13));
    x.Temperatures.Add(new SuperIoChannel("CPU", 22));
    x.Fans.Add(new SuperIoChannel("Chassis Fan #1", 0));
    x.Fans.Add(new SuperIoChannel("CPU Fan", 1));
    x.Fans.Add(new SuperIoChannel("Chassis Fan #2", 2));
    x.Fans.Add(new SuperIoChannel("Chassis Fan #3", 3));
    x.Fans.Add(new SuperIoChannel("Chassis Fan #4", 4));
    x.Fans.Add(new SuperIoChannel("Water Pump", 5));
    x.Fans.Add(new SuperIoChannel("AIO Pump", 6));
    x.Controls.Add(new SuperIoChannel("Chassis Fan #1", 0));
    x.Controls.Add(new SuperIoChannel("CPU Fan", 1));
    x.Controls.Add(new SuperIoChannel("Chassis Fan #2", 2));
    x.Controls.Add(new SuperIoChannel("Chassis Fan #3", 3));
    x.Controls.Add(new SuperIoChannel("Chassis Fan #4", 4));
    x.Controls.Add(new SuperIoChannel("Water Pump", 5));
    x.Controls.Add(new SuperIoChannel("AIO Pump", 6));
        return x;
    }
    private static SuperIoLayout CreateD20(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
    x.Voltages.Add(new SuperIoChannel("Vcore", 0));
    x.Voltages.Add(new SuperIoChannel("+5V", 1, 4, 1));
    x.Voltages.Add(new SuperIoChannel("AVSB", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("3VCC", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+12V", 4, 11, 1));
    x.Voltages.Add(new SuperIoChannel("Voltage #6", 5, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #7", 6, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 8, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CPU Termination", 9, 1, 1));
    x.Voltages.Add(new SuperIoChannel("IMC VDD", 10, 1, 1));
    x.Voltages.Add(new SuperIoChannel("Voltage #12", 11, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #13", 12, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #14", 13, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #15", 14, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #16", 15, 0, 1, 0, true));
    x.Temperatures.Add(new SuperIoChannel("CPU Package", 0));
    x.Temperatures.Add(new SuperIoChannel("CPU", 1));
    x.Temperatures.Add(new SuperIoChannel("Motherboard", 2));
    x.Temperatures.Add(new SuperIoChannel("VRM", 3));
    x.Temperatures.Add(new SuperIoChannel("Thermistor Sensor", 8));
    x.Temperatures.Add(new SuperIoChannel("PCH", 13));
    x.Temperatures.Add(new SuperIoChannel("CPU Calibrated", 22));
    x.Fans.Add(new SuperIoChannel("Chassis Fan", 0));
    x.Fans.Add(new SuperIoChannel("CPU Fan", 1));
    x.Fans.Add(new SuperIoChannel("AIO Pump", 5));
    x.Controls.Add(new SuperIoChannel("Chassis Fan", 0));
    x.Controls.Add(new SuperIoChannel("CPU Fan", 1));
    x.Controls.Add(new SuperIoChannel("AIO Pump", 5));
        return x;
    }
    private static SuperIoLayout CreateD21(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
    x.Temperatures.Add(new SuperIoChannel("CPU Package", 0));
    x.Temperatures.Add(new SuperIoChannel("Motherboard", 2));
    x.Temperatures.Add(new SuperIoChannel("Chipset", 12));
    x.Temperatures.Add(new SuperIoChannel("PCH", 13));
    x.Temperatures.Add(new SuperIoChannel("CPU", 22));
    x.Fans.Add(new SuperIoChannel("Chassis Fan #1", 0));
    x.Fans.Add(new SuperIoChannel("CPU Fan", 1));
    x.Fans.Add(new SuperIoChannel("Chassis Fan #2", 2));
    x.Fans.Add(new SuperIoChannel("Chassis Fan #3", 3));
    x.Fans.Add(new SuperIoChannel("Chassis Fan #4", 4));
    x.Fans.Add(new SuperIoChannel("Chassis FAN #5", 5));
    x.Fans.Add(new SuperIoChannel("AIO Pump", 6));
    x.Controls.Add(new SuperIoChannel("Chassis Fan #1", 0));
    x.Controls.Add(new SuperIoChannel("CPU Fan", 1));
    x.Controls.Add(new SuperIoChannel("Chassis Fan #2", 2));
    x.Controls.Add(new SuperIoChannel("Chassis Fan #3", 3));
    x.Controls.Add(new SuperIoChannel("Chassis Fan #4", 4));
    x.Controls.Add(new SuperIoChannel("Chassis Fan #5", 5));
    x.Controls.Add(new SuperIoChannel("AIO Pump", 6));
        return x;
    }
    private static SuperIoLayout CreateD22(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
    x.Voltages.Add(new SuperIoChannel("Vcore", 0, 10, 10));
    x.Voltages.Add(new SuperIoChannel("+5V", 1, 4, 1));
    x.Voltages.Add(new SuperIoChannel("AVCC", 2, 10, 10));
    x.Voltages.Add(new SuperIoChannel("+3.3V", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+12V", 4, 11, 1));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 8, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CPU Termination", 9));
    x.Temperatures.Add(new SuperIoChannel("CPU", 1));
    x.Temperatures.Add(new SuperIoChannel("Motherboard", 2));
    x.Temperatures.Add(new SuperIoChannel("PCH Chip CPU Max", 11));
    x.Temperatures.Add(new SuperIoChannel("PCH Chip", 12));
    x.Temperatures.Add(new SuperIoChannel("PCH CPU", 13));
    x.Temperatures.Add(new SuperIoChannel("PCH MCH", 14));
    x.Temperatures.Add(new SuperIoChannel("Agent 0 DIMM 0", 15));
    x.Temperatures.Add(new SuperIoChannel("Agent 1 DIMM 0", 17));
    x.Temperatures.Add(new SuperIoChannel("Device 0", 19));
    x.Temperatures.Add(new SuperIoChannel("Device 1", 20));
    x.Temperatures.Add(new SuperIoChannel("PECI 0 Calibrated", 21));
    x.Temperatures.Add(new SuperIoChannel("PECI 1 Calibrated", 22));
    x.Temperatures.Add(new SuperIoChannel("Virtual", 23));
    for (int i = 0; i < chip.Fans; i++)
    {
        switch (i)
        {
            case 0:
                x.Fans.Add(new SuperIoChannel("Chassis Fan", 0));
                break;
            case 1:
                x.Fans.Add(new SuperIoChannel("CPU Fan", 1));
                break;
            case 4:
                x.Fans.Add(new SuperIoChannel("AIO Pump", 4));
                break;
        }
    }
    for (int i = 0; i < chip.Controls; i++)
    {
        switch (i)
        {
            case 0:
                x.Controls.Add(new SuperIoChannel("Chassis Fan", 0));
                break;
            case 1:
                x.Controls.Add(new SuperIoChannel("CPU Fan", 1));
                break;
            case 4:
                x.Controls.Add(new SuperIoChannel("AIO Pump", 4));
                break;
        }
    }
        return x;
    }
    private static SuperIoLayout CreateD23(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
    x.Voltages.Add(new SuperIoChannel("Vcore", 0));
    x.Voltages.Add(new SuperIoChannel("+5V", 1, 4, 1));
    x.Voltages.Add(new SuperIoChannel("+3.3V", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+12V", 4, 6, 1));
    x.Voltages.Add(new SuperIoChannel("DIMM C/D", 11, 10, 10));
    x.Voltages.Add(new SuperIoChannel("DIMM A/B", 13));
    x.Voltages.Add(new SuperIoChannel("Phase Locked Loop", 14));
    x.Temperatures.Add(new SuperIoChannel("CPU", 1));
    x.Temperatures.Add(new SuperIoChannel("Motherboard", 2));
    x.Temperatures.Add(new SuperIoChannel("Temperature #3", 3));
    x.Temperatures.Add(new SuperIoChannel("Temperature #4", 4));
    x.Temperatures.Add(new SuperIoChannel("Temperature #5", 5));
    x.Temperatures.Add(new SuperIoChannel("Temperature #6", 6));
    x.Temperatures.Add(new SuperIoChannel("Temperature #7", 7));
    x.Temperatures.Add(new SuperIoChannel("Temperature #21", 21));
    for (int i = 0; i < chip.Fans; i++)
    {
        switch (i)
        {
            case 0:
                x.Fans.Add(new SuperIoChannel("Chassis Fan", 0));
                break;
            case 1:
                x.Fans.Add(new SuperIoChannel("CPU Fan", 1));
                break;
            case 2:
                x.Fans.Add(new SuperIoChannel("CPU Optional Fan", 2));
                break;
            case 4:
                x.Fans.Add(new SuperIoChannel("AIO Pump", 4));
                break;
        }
    }
    for (int i = 0; i < chip.Controls; i++)
    {
        switch (i)
        {
            case 0:
                x.Controls.Add(new SuperIoChannel("Chassis Fan", 0));
                break;
            case 1:
                x.Controls.Add(new SuperIoChannel("CPU Fan", 1));
                break;
            case 2:
                x.Controls.Add(new SuperIoChannel("CPU Optional Fan", 2));
                break;
            case 4:
                x.Controls.Add(new SuperIoChannel("AIO Pump", 4));
                break;
        }
    }
        return x;
    }
    private static SuperIoLayout CreateD24(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
    x.Voltages.Add(new SuperIoChannel("Vcore", 0, 10, 10));
    x.Voltages.Add(new SuperIoChannel("+5V", 1, 4, 1));
    x.Voltages.Add(new SuperIoChannel("AVCC", 2, 10, 10));
    x.Voltages.Add(new SuperIoChannel("+3.3V", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+12V", 4, 11, 1));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 8, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CPU Termination", 9));
    x.Temperatures.Add(new SuperIoChannel("CPU", 1));
    x.Temperatures.Add(new SuperIoChannel("Motherboard", 2));
    x.Temperatures.Add(new SuperIoChannel("Temperature #3", 3));
    x.Temperatures.Add(new SuperIoChannel("Temperature #4", 4));
    x.Temperatures.Add(new SuperIoChannel("Temperature #5", 5));
    x.Temperatures.Add(new SuperIoChannel("Temperature #6", 6));
    x.Temperatures.Add(new SuperIoChannel("Temperature #7", 7));
    x.Temperatures.Add(new SuperIoChannel("Temperature #21", 21));
    for (int i = 0; i < chip.Fans; i++)
    {
        switch (i)
        {
            case 0:
                x.Fans.Add(new SuperIoChannel("Chassis Fan", 0));
                break;
            case 1:
                x.Fans.Add(new SuperIoChannel("CPU Fan", 1));
                break;
            case 4:
                x.Fans.Add(new SuperIoChannel("AIO Pump", 4));
                break;
        }
    }
    for (int i = 0; i < chip.Controls; i++)
    {
        switch (i)
        {
            case 0:
                x.Controls.Add(new SuperIoChannel("Chassis Fan", 0));
                break;
            case 1:
                x.Controls.Add(new SuperIoChannel("CPU Fan", 1));
                break;
            case 4:
                x.Controls.Add(new SuperIoChannel("AIO Pump", 4));
                break;
        }
    }
        return x;
    }
    private static SuperIoLayout CreateD25(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
    x.Voltages.Add(new SuperIoChannel("Vcore", 0, 2, 2));
    x.Voltages.Add(new SuperIoChannel("+5V", 1, 4, 1));
    x.Voltages.Add(new SuperIoChannel("AVCC", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+3.3V", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+12V", 4, 11, 1));
    x.Voltages.Add(new SuperIoChannel("Voltage #6", 5, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #7", 6, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 8, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CPU Termination", 9));
    x.Voltages.Add(new SuperIoChannel("Voltage #11", 10, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #12", 11, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #13", 12, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #14", 13, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #15", 14, 0, 1, 0, true));
    x.Temperatures.Add(new SuperIoChannel("CPU Core", 0));
    for (int i = 0; i < chip.Fans; i++)
        x.Fans.Add(new SuperIoChannel("Fan #" + (i + 1), i));
    for (int i = 0; i < chip.Controls; i++)
        x.Controls.Add(new SuperIoChannel("Fan #" + (i + 1), i));
        return x;
    }
    private static SuperIoLayout CreateD26(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
    x.Voltages.Add(new SuperIoChannel("Vcore", 0));
    x.Voltages.Add(new SuperIoChannel("+5V", 1, 4, 1));
    x.Voltages.Add(new SuperIoChannel("AVSB", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+3.3V", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+12V", 4, 11, 1));
    x.Voltages.Add(new SuperIoChannel("Voltage #6", 5, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #7", 6, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 8, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CPU Termination", 9));
    x.Voltages.Add(new SuperIoChannel("CPU VDDIO Memory", 10, 1, 1));
    x.Temperatures.Add(new SuperIoChannel("CPU", 22));
    x.Temperatures.Add(new SuperIoChannel("Motherboard", 2));
    x.Temperatures.Add(new SuperIoChannel("CPU Package", 3));
    x.Fans.Add(new SuperIoChannel("CPU Fan", 1));
    x.Fans.Add(new SuperIoChannel("CPU Optional Fan", 4));
    x.Fans.Add(new SuperIoChannel("Chassis Fan #1", 0));
    x.Fans.Add(new SuperIoChannel("Chassis Fan #2", 2));
    x.Fans.Add(new SuperIoChannel("Chassis Fan #3", 3));
    x.Fans.Add(new SuperIoChannel("AIO Pump", 5));
    x.Controls.Add(new SuperIoChannel("CPU Fan", 1));
    x.Controls.Add(new SuperIoChannel("Chassis Fan #1", 0));
    x.Controls.Add(new SuperIoChannel("Chassis Fan #2", 2));
    x.Controls.Add(new SuperIoChannel("Chassis Fan #3", 3));
    x.Controls.Add(new SuperIoChannel("AIO Pump", 5));
        return x;
    }
    private static SuperIoLayout CreateD27(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
    x.Voltages.Add(new SuperIoChannel("Vcore", 0, 2, 2));
    x.Voltages.Add(new SuperIoChannel("+5V", 1, 4, 1));
    x.Voltages.Add(new SuperIoChannel("AVCC", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+3.3V", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+12V", 4, 11, 1));
    x.Voltages.Add(new SuperIoChannel("Voltage #6", 5, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #7", 6, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 8, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CPU Termination", 9));
    x.Voltages.Add(new SuperIoChannel("Voltage #11", 10, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #12", 11, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #13", 12, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #14", 13, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #15", 14, 0, 1, 0, true));
    x.Temperatures.Add(new SuperIoChannel("CPU Core", 0));
    x.Temperatures.Add(new SuperIoChannel("Temperature #1", 1));
    x.Temperatures.Add(new SuperIoChannel("Motherboard", 2));
    x.Temperatures.Add(new SuperIoChannel("Temperature #3", 3));
    x.Temperatures.Add(new SuperIoChannel("Temperature #4", 4));
    x.Temperatures.Add(new SuperIoChannel("Temperature #5", 5));
    x.Temperatures.Add(new SuperIoChannel("Temperature #6", 6));
    x.Temperatures.Add(new SuperIoChannel("Temperature #7", 8));
    x.Temperatures.Add(new SuperIoChannel("CPU", 22));
    x.Temperatures.Add(new SuperIoChannel("Thermistor Sensor", 24));
    for (int i = 0; i < chip.Fans; i++)
        x.Fans.Add(new SuperIoChannel("Fan #" + (i + 1), i));
    for (int i = 0; i < chip.Controls; i++)
        x.Controls.Add(new SuperIoChannel("Fan #" + (i + 1), i));
        return x;
    }
    private static SuperIoLayout CreateD28(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
    x.Voltages.Add(new SuperIoChannel("Vcore", 0, 2, 2));
    x.Voltages.Add(new SuperIoChannel("+5V", 1, 4, 1));
    x.Voltages.Add(new SuperIoChannel("AVCC", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+3.3V", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+12V", 4, 11, 1));
    x.Voltages.Add(new SuperIoChannel("Voltage #6", 5, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #7", 6, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 8, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CPU Termination", 9));
    x.Voltages.Add(new SuperIoChannel("Voltage #11", 10, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #12", 11, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #13", 12, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #14", 13, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #15", 14, 0, 1, 0, true));
    x.Temperatures.Add(new SuperIoChannel("CPU Core", 0));
    x.Temperatures.Add(new SuperIoChannel("VRM", 1));
    x.Temperatures.Add(new SuperIoChannel("Motherboard", 2));
    x.Temperatures.Add(new SuperIoChannel("Temperature #3", 3));
    x.Temperatures.Add(new SuperIoChannel("Temperature #4", 4));
    x.Temperatures.Add(new SuperIoChannel("Temperature #5", 5));
    x.Temperatures.Add(new SuperIoChannel("Temperature #6", 6));
    x.Temperatures.Add(new SuperIoChannel("Thermistor Sensor", 24));
    for (int i = 0; i < chip.Fans; i++)
        x.Fans.Add(new SuperIoChannel("Fan #" + (i + 1), i));
    for (int i = 0; i < chip.Controls; i++)
        x.Controls.Add(new SuperIoChannel("Fan #" + (i + 1), i));
        return x;
    }
    private static SuperIoLayout CreateD29(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
        string[] fanControlNames;
    x.Voltages.Add(new SuperIoChannel("Vcore", 0));
    x.Voltages.Add(new SuperIoChannel("+5V", 1, 4, 1));
    x.Voltages.Add(new SuperIoChannel("AVSB", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+3.3V", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+12V", 4, 11, 1));
    x.Voltages.Add(new SuperIoChannel("Voltage #6", 5, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #7", 6, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 8, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CPU Termination", 9, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("CPU VDDIO Memory", 10, 1, 1));
    x.Temperatures.Add(new SuperIoChannel("Motherboard", 2));
    x.Temperatures.Add(new SuperIoChannel("CPU", 22));
    fanControlNames = ["Chassis Fan #1", "CPU Fan", "Chassis Fan #2", "Chassis Fan #3", "Chassis Fan #4", "Chassis Fan #5", "AIO Pump"];
    for (int i = 0; i < fanControlNames.Length; i++)
        x.Fans.Add(new SuperIoChannel(fanControlNames[i], i));
    for (int i = 0; i < fanControlNames.Length; i++)
        x.Controls.Add(new SuperIoChannel(fanControlNames[i], i));
        return x;
    }
    private static SuperIoLayout CreateD30(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
    x.Voltages.Add(new SuperIoChannel("Vcore", 0));
    x.Voltages.Add(new SuperIoChannel("+5V", 1, 4, 1));
    x.Voltages.Add(new SuperIoChannel("AVCC", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+3.3V", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+12V", 4, 11, 1));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 8, 34, 34));
    x.Temperatures.Add(new SuperIoChannel("CPU", 22));
    x.Temperatures.Add(new SuperIoChannel("Motherboard", 2));
    x.Temperatures.Add(new SuperIoChannel("Thermistor Sensor", 24));
    x.Temperatures.Add(new SuperIoChannel("Temperature #1", 1));
    for (int i = 0; i < chip.Fans; i++)
        x.Fans.Add(new SuperIoChannel("Fan #" + (i + 1), i));
    for (int i = 0; i < chip.Controls; i++)
        x.Controls.Add(new SuperIoChannel("Fan #" + (i + 1), i));
        return x;
    }
    private static SuperIoLayout CreateD31(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
        string[] fanControlNames;
    x.Voltages.Add(new SuperIoChannel("Vcore", 0));
    x.Voltages.Add(new SuperIoChannel("+5V", 1, 4, 1));
    x.Voltages.Add(new SuperIoChannel("AVSB", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+3.3V", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+12V", 4, 11, 1));
    x.Voltages.Add(new SuperIoChannel("Voltage #6", 5, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #7", 6, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 8, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CPU Termination", 9, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CPU VDDIO Memory", 10, 1, 1));
    x.Voltages.Add(new SuperIoChannel("Voltage #12", 11, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("+1.8V Standby", 12, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #14", 13, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #15", 14, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #16", 15, 0, 1, 0, true));
    x.Temperatures.Add(new SuperIoChannel("Motherboard", 2));
    x.Temperatures.Add(new SuperIoChannel("VRM", 7));
    x.Temperatures.Add(new SuperIoChannel("CPU", 22));
    fanControlNames = ["Chassis Fan #1", "CPU Fan", "Chassis Fan #2", "Chassis Fan #3", "CPU_OPT", "Chassis Fan #4", "AIO Pump"];
    for (int i = 0; i < fanControlNames.Length; i++)
        x.Fans.Add(new SuperIoChannel(fanControlNames[i], i));
    for (int i = 0; i < fanControlNames.Length; i++)
        x.Controls.Add(new SuperIoChannel(fanControlNames[i], i));
        return x;
    }
    private static SuperIoLayout CreateD32(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
    x.Voltages.Add(new SuperIoChannel("Vcore", 0));
    x.Voltages.Add(new SuperIoChannel("+5V", 1, 4.02, 1));
    x.Voltages.Add(new SuperIoChannel("AVSB", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+3.3V", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+12V", 4, 10.98, 1));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 8, 34, 34));
    x.Voltages.Add(new SuperIoChannel("VTT", 9, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CPU VDDIO Memory", 10, 34, 34));
    x.Voltages.Add(new SuperIoChannel("VMISC", 11, 34, 34));
    x.Voltages.Add(new SuperIoChannel("1.8V Standby", 12, 7.66, 10));
    x.Temperatures.Add(new SuperIoChannel("CPU", 22));
    x.Temperatures.Add(new SuperIoChannel("Motherboard", 2));
    x.Fans.Add(new SuperIoChannel("Chassis", 0));
    x.Fans.Add(new SuperIoChannel("CPU", 1));
    x.Fans.Add(new SuperIoChannel("Chipset / Disk", 5));
    x.Fans.Add(new SuperIoChannel("AIO Pump", 6));
    x.Controls.Add(new SuperIoChannel("Chassis", 0));
    x.Controls.Add(new SuperIoChannel("CPU", 1));
    x.Controls.Add(new SuperIoChannel("Chipset / Disk", 5));
    x.Controls.Add(new SuperIoChannel("AIO Pump", 6));
        return x;
    }
    private static SuperIoLayout CreateD33(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
        string[] fanControlNames;
    {
        x.Voltages.Add(new SuperIoChannel("Vcore", 0, 15, 136));
        x.Voltages.Add(new SuperIoChannel("+5V", 1, 4, 1));
        x.Voltages.Add(new SuperIoChannel("AVSB", 2, 34, 34));
        x.Voltages.Add(new SuperIoChannel("+3.3V", 3, 34, 34));
        x.Voltages.Add(new SuperIoChannel("+12V", 4, 11, 1));
        x.Voltages.Add(new SuperIoChannel("VMISC", 5, 9, 82));
        x.Voltages.Add(new SuperIoChannel("CPU SOC", 6, 9, 82));
        x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
        x.Voltages.Add(new SuperIoChannel("CMOS Battery", 8, 34, 34));
        x.Voltages.Add(new SuperIoChannel("VTT", 9, 34, 34));
        x.Voltages.Add(new SuperIoChannel("Chipset 0 VDD", 10, 1, 1));
        x.Voltages.Add(new SuperIoChannel("Chipset 1 VDD", 11, 1, 1));
        x.Voltages.Add(new SuperIoChannel("Chipset Standby", 12));
        x.Voltages.Add(new SuperIoChannel("CPU VDDIO Memory", 13, 9, 82));
        x.Voltages.Add(new SuperIoChannel("1.8V PLL", 14, 17, 36));
        x.Temperatures.Add(new SuperIoChannel("CPU Package", 0));
        x.Temperatures.Add(new SuperIoChannel("VRM", 1));
        x.Temperatures.Add(new SuperIoChannel("Motherboard", 2));
        x.Temperatures.Add(new SuperIoChannel("CPU", 21));
        x.Temperatures.Add(new SuperIoChannel("CPU", 22));
        for (int i = 3; i < chip.Temperatures; i++)
        {
            if (i != 21 && i != 22)
            {
                x.Temperatures.Add(new SuperIoChannel($"Temperature #{i}", i));
            }
        }
        fanControlNames = ["Chassis Fan #1", "CPU Fan", "Chassis Fan #2", "Extra Flow Fan", "Unused", "Water Pump", "AIO Pump"];
        for (int i = 0; i < fanControlNames.Length; i++)
        {
            x.Fans.Add(new SuperIoChannel(fanControlNames[i], i));
        }
        for (int i = 0; i < fanControlNames.Length; i++)
        {
            x.Controls.Add(new SuperIoChannel(fanControlNames[i], i));
        }
    }
        return x;
    }
    private static SuperIoLayout CreateD34(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
        string[] fanControlNames;
    x.Voltages.Add(new SuperIoChannel("Vcore", 0));
    x.Voltages.Add(new SuperIoChannel("+5V", 1, 4, 1));
    x.Voltages.Add(new SuperIoChannel("AVSB", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+3.3V", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+12V", 4, 11, 1));
    x.Voltages.Add(new SuperIoChannel("Voltage #6", 5, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #7", 6, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 8, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CPU Termination", 9, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("CPU VDDIO Memory", 10, 1, 1));
    x.Temperatures.Add(new SuperIoChannel("CPU Package", 0));
    x.Temperatures.Add(new SuperIoChannel("Motherboard", 2));
    x.Temperatures.Add(new SuperIoChannel("CPU", 22));
    fanControlNames = ["Chassis Fan #1", "CPU Fan", "Chassis Fan #2", "Chassis Fan #3", "Chassis Fan #4", "Water Pump", "AIO Pump"];
    for (int i = 0; i < fanControlNames.Length; i++)
        x.Fans.Add(new SuperIoChannel(fanControlNames[i], i));
    for (int i = 0; i < fanControlNames.Length; i++)
        x.Controls.Add(new SuperIoChannel(fanControlNames[i], i));
        return x;
    }
    private static SuperIoLayout CreateD35(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
    x.Voltages.Add(new SuperIoChannel("Vcore", 0));
    x.Voltages.Add(new SuperIoChannel("Voltage #2", 1, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("AVCC", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+3.3V", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("Voltage #5", 4, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #6", 5, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #7", 6, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 8, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CPU Termination", 9));
    x.Voltages.Add(new SuperIoChannel("Voltage #11", 10, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #12", 11, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #13", 12, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #14", 13, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #15", 14, 0, 1, 0, true));
    x.Temperatures.Add(new SuperIoChannel("Motherboard", 2));
    x.Temperatures.Add(new SuperIoChannel("CPU", 22));
    for (int i = 0; i < chip.Fans; i++)
        x.Fans.Add(new SuperIoChannel("Fan #" + (i + 1), i));
    for (int i = 0; i < chip.Controls; i++)
        x.Controls.Add(new SuperIoChannel("Fan #" + (i + 1), i));
        return x;
    }
    private static SuperIoLayout CreateD36(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
    x.Voltages.Add(new SuperIoChannel("Vcore", 0));
    x.Voltages.Add(new SuperIoChannel("+5V", 1, 4, 1));
    x.Voltages.Add(new SuperIoChannel("AVSB", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("3VCC", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+12V", 4, 11, 1));
    x.Voltages.Add(new SuperIoChannel("IVR Atom L2 Cluster #1", 5));
    x.Voltages.Add(new SuperIoChannel("Voltage #7", 6));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 8, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CPU Termination", 9, 1, 1));
    x.Voltages.Add(new SuperIoChannel("Voltage #11", 10));
    x.Voltages.Add(new SuperIoChannel("IVR Atom L2 Cluster #0", 11, 1, 1));
    x.Voltages.Add(new SuperIoChannel("PCH", 12));
    x.Voltages.Add(new SuperIoChannel("Voltage #14", 13));
    x.Voltages.Add(new SuperIoChannel("Voltage #15", 14));
    x.Temperatures.Add(new SuperIoChannel("CPU Package", 0));
    x.Temperatures.Add(new SuperIoChannel("CPU", 1));
    x.Temperatures.Add(new SuperIoChannel("Motherboard", 2));
    x.Temperatures.Add(new SuperIoChannel("Thermistor Sensor", 8));
    x.Temperatures.Add(new SuperIoChannel("PCH", 13));
    x.Temperatures.Add(new SuperIoChannel("PECI 0 Calibrated", 22));
    x.Fans.Add(new SuperIoChannel("Chassis Fan #1", 0));
    x.Fans.Add(new SuperIoChannel("CPU Fan", 1));
    x.Fans.Add(new SuperIoChannel("Chassis Fan #2", 2));
    x.Fans.Add(new SuperIoChannel("Chassis Fan #3", 3));
    x.Fans.Add(new SuperIoChannel("Chassis Fan #4", 4));
    x.Fans.Add(new SuperIoChannel("CPU Optional Fan", 5));
    x.Fans.Add(new SuperIoChannel("AIO Pump", 6));
    x.Controls.Add(new SuperIoChannel("Chassis Fan #1", 0));
    x.Controls.Add(new SuperIoChannel("CPU Fan", 1));
    x.Controls.Add(new SuperIoChannel("Chassis Fan #2", 2));
    x.Controls.Add(new SuperIoChannel("Chassis Fan #3", 3));
    x.Controls.Add(new SuperIoChannel("Chassis Fan #4", 4));
    x.Controls.Add(new SuperIoChannel("CPU Optional Fan", 5));
    x.Controls.Add(new SuperIoChannel("AIO Pump", 6));
        return x;
    }
    private static SuperIoLayout CreateD37(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
        string[] fanControlNames;
    x.Voltages.Add(new SuperIoChannel("Vcore", 0));
    x.Voltages.Add(new SuperIoChannel("+5V", 1, 4.02, 1));
    x.Voltages.Add(new SuperIoChannel("AVSB", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+3.3V", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+12V", 4, 10.98, 1));
    x.Voltages.Add(new SuperIoChannel("Voltage #6", 5, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #7", 6, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 8, 34, 34));
    x.Voltages.Add(new SuperIoChannel("Voltage #10", 9, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("CPU VDDIO Memory", 10, 34, 34));
    x.Voltages.Add(new SuperIoChannel("VMisc", 11, 34, 34));
    x.Voltages.Add(new SuperIoChannel("1.8V Standby", 12, 7.66, 10));
    x.Voltages.Add(new SuperIoChannel("Voltage #14", 13, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #15", 14, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #16", 15, 0, 1, 0, true));
    x.Temperatures.Add(new SuperIoChannel("Motherboard", 2));
    x.Temperatures.Add(new SuperIoChannel("CPU Package", 26));
    x.Temperatures.Add(new SuperIoChannel("CPU", 21));
    if (model == "TUF_GAMING_X870_PRO_WIFI7_W_NEO")
    {
        x.Temperatures.Add(new SuperIoChannel("Temperature #14", 27));
        x.Temperatures.Add(new SuperIoChannel("T_Sensor", 24));
        fanControlNames = ["Chassis Fan #1", "CPU Fan", "Chassis Fan #2", "Chassis Fan #3", "Chassis Fan #4", "Water Pump+", "AIO Pump"];
    }
    else
    {
        x.Temperatures.Add(new SuperIoChannel("VRM", 1));
        x.Temperatures.Add(new SuperIoChannel("T_Sensor", 24));
        fanControlNames = ["CPU Fan", "CPU Optional Fan", "Chassis Fan #1", "Chassis Fan #2", "Chassis Fan #3", "Chassis Fan #4", "AIO Pump"];
    }
    for (int i = 0; i < fanControlNames.Length; i++)
        x.Fans.Add(new SuperIoChannel(fanControlNames[i], i));
    for (int i = 0; i < fanControlNames.Length; i++)
        x.Controls.Add(new SuperIoChannel(fanControlNames[i], i));
        return x;
    }
    private static SuperIoLayout CreateD38(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
        string[] fanControlNames;
    x.Voltages.Add(new SuperIoChannel("Vcore", 0));
    x.Voltages.Add(new SuperIoChannel("+5V", 1, 4.02, 1));
    x.Voltages.Add(new SuperIoChannel("AVSB", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+3.3V", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+12V", 4, 10.98, 1));
    x.Voltages.Add(new SuperIoChannel("Voltage #6", 5, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #7", 6, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 8, 34, 34));
    x.Voltages.Add(new SuperIoChannel("VTT", 9, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CPU VDDIO Memory", 10, 34, 34));
    x.Voltages.Add(new SuperIoChannel("VMisc", 11, 34, 34));
    x.Voltages.Add(new SuperIoChannel("1.8V Standby", 12, 7.66, 10));
    x.Voltages.Add(new SuperIoChannel("Voltage #14", 13, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #15", 14, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #16", 15, 0, 1, 0, true));
    x.Temperatures.Add(new SuperIoChannel("CPU", 21));
    x.Temperatures.Add(new SuperIoChannel("Motherboard", 2));
    fanControlNames = ["Chassis Fan #1", "CPU Fan", "Chassis Fan #2", "Chassis Fan #3", "Chassis Fan #4", "Chassis Fan #5", "AIO Pump"];
    for (int i = 0; i < fanControlNames.Length; i++)
        x.Fans.Add(new SuperIoChannel(fanControlNames[i], i));
    for (int i = 0; i < fanControlNames.Length; i++)
        x.Controls.Add(new SuperIoChannel(fanControlNames[i], i));
        return x;
    }
    private static SuperIoLayout CreateD39(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
    x.Voltages.Add(new SuperIoChannel("Vcore", 0));
    x.Voltages.Add(new SuperIoChannel("+5V", 1, 4.02, 1));
    x.Voltages.Add(new SuperIoChannel("AVSB", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+3.3V", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+12V", 4, 10.98, 1));
    x.Voltages.Add(new SuperIoChannel("Voltage #6", 5, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #7", 6, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 8, 34, 34));
    x.Voltages.Add(new SuperIoChannel("VTT", 9, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CPU VDDIO Memory", 10, 34, 34));
    x.Voltages.Add(new SuperIoChannel("VMISC", 11, 34, 34));
    x.Voltages.Add(new SuperIoChannel("1,8V Standby", 12, 7.66, 10));
    x.Voltages.Add(new SuperIoChannel("Voltage #14", 13, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #15", 14, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #16", 15, 0, 1, 0, true));
    x.Temperatures.Add(new SuperIoChannel("CPU", 22));
    x.Temperatures.Add(new SuperIoChannel("Motherboard", 2));
    x.Temperatures.Add(new SuperIoChannel("T-Sensor", 6));
    x.Fans.Add(new SuperIoChannel("Chassis Fan", 0));
    x.Fans.Add(new SuperIoChannel("CPU Fan", 1));
    x.Fans.Add(new SuperIoChannel("Extra Flow Fan", 5));
    x.Fans.Add(new SuperIoChannel("AIO Pump", 6));
    x.Controls.Add(new SuperIoChannel("Chassis Fan", 0));
    x.Controls.Add(new SuperIoChannel("CPU Fan", 1));
    x.Controls.Add(new SuperIoChannel("Extra Flow Fan", 5));
    x.Controls.Add(new SuperIoChannel("AIO Pump", 6));
        return x;
    }
    private static SuperIoLayout CreateD40(NuvotonChip chip, string model)
    {
        var x = new SuperIoLayout();
    x.Voltages.Add(new SuperIoChannel("Vcore", 0));
    x.Voltages.Add(new SuperIoChannel("+5V", 1, 4.02, 1));
    x.Voltages.Add(new SuperIoChannel("AVSB", 2, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+3.3V", 3, 34, 34));
    x.Voltages.Add(new SuperIoChannel("+12V", 4, 10.98, 1));
    x.Voltages.Add(new SuperIoChannel("Voltage #6", 5, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #7", 6, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("+3V Standby", 7, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CMOS Battery", 8, 34, 34));
    x.Voltages.Add(new SuperIoChannel("VTT", 9, 34, 34));
    x.Voltages.Add(new SuperIoChannel("CPU VDDIO Memory", 10, 34, 34));
    x.Voltages.Add(new SuperIoChannel("VMISC", 11, 34, 34));
    x.Voltages.Add(new SuperIoChannel("1,8V Standby", 12, 7.66, 10));
    x.Voltages.Add(new SuperIoChannel("Voltage #14", 13, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #15", 14, 0, 1, 0, true));
    x.Voltages.Add(new SuperIoChannel("Voltage #16", 15, 0, 1, 0, true));
    x.Temperatures.Add(new SuperIoChannel("CPU", 22));
    x.Temperatures.Add(new SuperIoChannel("Motherboard", 2));
    x.Temperatures.Add(new SuperIoChannel("T-Sensor", 6));
    x.Fans.Add(new SuperIoChannel("Chassis Fan #1", 0));
    x.Fans.Add(new SuperIoChannel("CPU Fan", 1));
    x.Fans.Add(new SuperIoChannel("Chassis Fan #2", 2));
    x.Fans.Add(new SuperIoChannel("Chassis Fan #3", 3));
    x.Fans.Add(new SuperIoChannel("CPU Optional Fan", 4));
    x.Fans.Add(new SuperIoChannel("AIO Pump", 5));
    x.Controls.Add(new SuperIoChannel("Chassis Fan #1", 0));
    x.Controls.Add(new SuperIoChannel("CPU Fan", 1));
    x.Controls.Add(new SuperIoChannel("Chassis Fan #2", 2));
    x.Controls.Add(new SuperIoChannel("Chassis Fan #3", 3));
    x.Controls.Add(new SuperIoChannel("CPU Optional Fan", 4));
    x.Controls.Add(new SuperIoChannel("AIO Pump", 5));
        return x;
    }
}
