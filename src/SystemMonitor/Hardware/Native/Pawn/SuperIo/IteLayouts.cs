// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
namespace SystemMonitor.Hardware.Native.Pawn.SuperIo;

internal static partial class IteLayouts
{
    private static readonly Dictionary<string, string> ModelAliases = new(StringComparer.Ordinal)
    {
        ["965PS3"] = "_965P_S3",
        ["970ADS3P"] = "_970A_DS3P",
        ["970ADS3PFX"] = "_970A_DS3P",
        ["970AUD3"] = "_970A_UD3",
        ["A320MS2HCF"] = "A320M_S2H_CF",
        ["A620IAX"] = "B650I_AX",
        ["A890GXMA"] = "A890GXM_A",
        ["AB350GAMING3"] = "AB350_Gaming_3",
        ["AB350GAMING3CF"] = "AB350_Gaming_3",
        ["AX370GAMING5"] = "AX370_Gaming_5",
        ["AX370GAMINGK7"] = "AX370_Gaming_K7",
        ["B360AORUSGAMING3WIFICF"] = "B360_AORUS_GAMING_3_WIFI_CF",
        ["B360MH"] = "B360M_H",
        ["B450AORUSELITE"] = "B450_AORUS_ELITE",
        ["B450AORUSELITEV2"] = "B450_AORUS_ELITE",
        ["B450AORUSM"] = "B450_AORUS_M",
        ["B450AORUSPRO"] = "B450_AORUS_PRO",
        ["B450AORUSPROWIFI"] = "B450_AORUS_PRO",
        ["B450GAMINGX"] = "B450_GAMING_X",
        ["B450IAORUSPROWIFI"] = "B450_I_AORUS_PRO_WIFI",
        ["B450MAORUSELITE"] = "B450M_AORUS_ELITE",
        ["B450MAORUSELITECF"] = "B450M_AORUS_ELITE",
        ["B450MAORUSMCF"] = "B450_AORUS_M",
        ["B450MDS3H"] = "B450M_DS3H",
        ["B450MDS3HV2CF"] = "B450M_DS3H",
        ["B450MGAMING"] = "B450M_GAMING",
        ["B450MGAMINGCF"] = "B450M_GAMING",
        ["B450MH"] = "B450M_H",
        ["B450MHCF"] = "B450M_H",
        ["B450MIAORUSPROWIFICF"] = "B450_I_AORUS_PRO_WIFI",
        ["B450MK"] = "B450M_K",
        ["B450MKCF"] = "B450M_K",
        ["B450MS2H"] = "B450M_S2H",
        ["B450MS2HV2CF"] = "B450M_S2H",
        ["B550AORUSELITE"] = "B550_AORUS_ELITE",
        ["B550AORUSELITEAX"] = "B550_AORUS_ELITE_AX",
        ["B550AORUSELITEAXV3"] = "B550_AORUS_ELITE_AX",
        ["B550AORUSELITEV2"] = "B550_AORUS_ELITE",
        ["B550AORUSMASTER"] = "B550_AORUS_MASTER",
        ["B550AORUSPRO"] = "B550_AORUS_PRO",
        ["B550AORUSPROAC"] = "B550_AORUS_PRO_AC",
        ["B550AORUSPROAX"] = "B550_AORUS_PRO_AX",
        ["B550AORUSPROV2"] = "B550_AORUS_PRO",
        ["B550GAMINGX"] = "B550_GAMING_X",
        ["B550GAMINGXV2"] = "B550_GAMING_X",
        ["B550IAORUSPROAX"] = "B550I_AORUS_PRO_AX",
        ["B550MAORUSELITE"] = "B550M_AORUS_ELITE",
        ["B550MAORUSPRO"] = "B550M_AORUS_PRO",
        ["B550MAORUSPROAX"] = "B550M_AORUS_PRO_AX",
        ["B550MAORUSPROP"] = "B550M_AORUS_PRO",
        ["B550MDS3H"] = "B550M_DS3H",
        ["B550MDS3HAC"] = "B550M_DS3H_AC",
        ["B550MGAMING"] = "B550M_GAMING",
        ["B550MH"] = "B550M_H",
        ["B550MS2H"] = "B550M_S2H",
        ["B550UDAC"] = "B550_UD_AC",
        ["B550UDACY1"] = "B550_UD_AC",
        ["B550VISIOND"] = "B550_VISION_D",
        ["B550VISIONDP"] = "B550_VISION_D",
        ["B560IAORUSPROAX"] = "B560I_AORUS_PRO_AX",
        ["B560MAORUSELITE"] = "B560M_AORUS_ELITE",
        ["B560MAORUSPRO"] = "B560M_AORUS_PRO",
        ["B560MAORUSPROAX"] = "B560M_AORUS_PRO_AX",
        ["B650AORUSELITE"] = "B650_AORUS_ELITE",
        ["B650AORUSELITEAX"] = "B650_AORUS_ELITE_AX",
        ["B650AORUSELITEAXICE"] = "B650_AORUS_ELITE_AX_ICE",
        ["B650AORUSELITEAXV2"] = "B650_AORUS_ELITE_AX_V2",
        ["B650AORUSELITEV2"] = "B650_AORUS_ELITE_V2",
        ["B650EAGLEAX"] = "B650_EAGLE_AX",
        ["B650EAORUSELITEAXICE"] = "B650E_AORUS_ELITE_AX_ICE",
        ["B650GAMINGXAX"] = "B650_GAMING_X_AX",
        ["B650IAX"] = "B650I_AX",
        ["B650MAORUSELITE"] = "B650M_AORUS_ELITE",
        ["B650MAORUSELITEAX"] = "B650M_AORUS_ELITE_AX",
        ["B650MAORUSPRO"] = "B650M_AORUS_PRO",
        ["B650MAORUSPROAX"] = "B650M_AORUS_PRO_AX",
        ["B660DS3HACDDR4"] = "B660_DS3H_AC_DDR4",
        ["B660DS3HDDR4"] = "B660_DS3H_DDR4",
        ["B660GTN"] = "B660GTN",
        ["B660MDS3HAXDDR4"] = "B660M_DS3H_AX_DDR4",
        ["B75MD3H"] = "B75M_D3H",
        ["CROSSHAIRIIIFORMULA"] = "CROSSHAIR_III_FORMULA",
        ["EP45DS3R"] = "EP45_DS3R",
        ["EP45UD3R"] = "EP45_UD3R",
        ["EX58EXTREME"] = "EX58_EXTREME",
        ["EX58UD3R"] = "EX58_UD3R",
        ["FH67"] = "FH67",
        ["G41MCOMBO"] = "G41M_COMBO",
        ["G41MTS2"] = "G41MT_S2",
        ["G41MTS2P"] = "G41MT_S2P",
        ["GA970AUD3"] = "_970A_UD3",
        ["GAMA770TUD3"] = "MA770T_UD3",
        ["GAMA770TUD3P"] = "MA770T_UD3P",
        ["GAMA785GMTUD2H"] = "MA785GMT_UD2H",
        ["GAMA785GMUS2H"] = "MA785GM_US2H",
        ["GAMA78LMS2H"] = "MA78LM_S2H",
        ["GAMA790XDS4"] = "MA790X_DS4",
        ["GAMA790XUD3P"] = "MA790X_UD3P",
        ["H55NUSB3"] = "H55N_USB3",
        ["H55USB3"] = "H55_USB3",
        ["H61MDS2REV12"] = "H61M_DS2_REV_1_2",
        ["H61MUSB3B3REV20"] = "H61M_USB3_B3_REV_2_0",
        ["H67AUD3HB3"] = "H67A_UD3H_B3",
        ["H67AUSB3B3"] = "H67A_USB3_B3",
        ["H81MHD3"] = "H81M_HD3",
        ["H97D3H"] = "H97_D3H",
        ["H97D3HCF"] = "H97_D3H",
        ["LPBIP45T2RSELITE"] = "LP_BI_P45_T2RS_Elite",
        ["LPDKP55T3EH9"] = "LP_DK_P55_T3EH9",
        ["M2NSLIDELUXE"] = "M2N_SLI_Deluxe",
        ["M4A79XTDEVO"] = "M4A79XTD_EVO",
        ["MA770TUD3"] = "MA770T_UD3",
        ["MA770TUD3P"] = "MA770T_UD3P",
        ["MA785GMTUD2H"] = "MA785GMT_UD2H",
        ["MA785GMUS2H"] = "MA785GM_US2H",
        ["MA78LMS2H"] = "MA78LM_S2H",
        ["MA790XDS4"] = "MA790X_DS4",
        ["MA790XUD3P"] = "MA790X_UD3P",
        ["P35DS3"] = "P35_DS3",
        ["P35DS3L"] = "P35_DS3L",
        ["P55AUD3"] = "P55A_UD3",
        ["P55DELUXE"] = "P55_Deluxe",
        ["P55MUD4"] = "P55M_UD4",
        ["P55UD4"] = "P55_UD4",
        ["P67AUD3B3"] = "P67A_UD3_B3",
        ["P67AUD3RB3"] = "P67A_UD3R_B3",
        ["P67AUD4B3"] = "P67A_UD4_B3",
        ["PRIMEX370PRO"] = "PRIME_X370_PRO",
        ["ROGSTRIXX470I"] = "ROG_STRIX_X470_I",
        ["ROGSTRIXX470IGAMING"] = "ROG_STRIX_X470_I",
        ["ROGZENITHEXTREME"] = "ROG_ZENITH_EXTREME",
        ["TUFGAMINGB450PLUSII"] = "TUF_GAMING_B450_PLUS_II",
        ["TUFX470PLUSGAMING"] = "TUF_X470_PLUS_GAMING",
        ["X38DS5"] = "X38_DS5",
        ["X399AORUSGAMING7"] = "X399_AORUS_Gaming_7",
        ["X470AORUSGAMING7WIFI"] = "X470_AORUS_GAMING_7_WIFI",
        ["X470AORUSGAMING7WIFICF"] = "X470_AORUS_GAMING_7_WIFI",
        ["X570AORUSMASTER"] = "X570_AORUS_MASTER",
        ["X570AORUSPRO"] = "X570_AORUS_PRO",
        ["X570AORUSULTRA"] = "X570_AORUS_ULTRA",
        ["X570GAMINGX"] = "X570_GAMING_X",
        ["X58AUD3R"] = "X58A_UD3R",
        ["X670AORUSELITEAX"] = "X670_AORUS_ELITE_AX",
        ["X670EAORUSXTREME"] = "X670E_AORUS_XTREME",
        ["X670EVALKYRIE"] = "X670E_Valkyrie",
        ["X79UD3"] = "X79_UD3",
        ["X870AORUSELITEWIFI7"] = "X870_AORUS_ELITE_WIFI7",
        ["X870AORUSELITEWIFI7ICE"] = "X870_AORUS_ELITE_WIFI7_ICE",
        ["X870EAORUSPRO"] = "X870E_AORUS_PRO",
        ["X870EAORUSPROICE"] = "X870E_AORUS_PRO_ICE",
        ["X870EAORUSXTREMEAITOP"] = "X870E_AORUS_XTREME_AI_TOP",
        ["Z170NWIFI"] = "Z170N_WIFI",
        ["Z170NWIFICF"] = "Z170N_WIFI",
        ["Z390AORUSPRO"] = "Z390_AORUS_PRO",
        ["Z390AORUSPROCF"] = "Z390_AORUS_PRO",
        ["Z390AORUSULTRA"] = "Z390_AORUS_ULTRA",
        ["Z390MGAMING"] = "Z390_M_GAMING",
        ["Z390MGAMINGCF"] = "Z390_M_GAMING",
        ["Z390UD"] = "Z390_UD",
        ["Z68AD3HB3"] = "Z68A_D3H_B3",
        ["Z68APD3"] = "Z68AP_D3",
        ["Z68XPUD3R"] = "Z68XP_UD3R",
        ["Z68XUD3HB3"] = "Z68X_UD3H_B3",
        ["Z68XUD7B3"] = "Z68X_UD7_B3",
        ["Z690AORUSMASTER"] = "Z690_AORUS_MASTER",
        ["Z690AORUSPRO"] = "Z690_AORUS_PRO",
        ["Z690AORUSULTRA"] = "Z690_AORUS_ULTRA",
        ["Z690GAMINGXDDR4"] = "Z690_GAMING_X_DDR4",
        ["Z790AORUSPROX"] = "Z790_AORUS_PRO_X",
        ["Z790AORUSPROXWIFI7"] = "Z790_AORUS_PRO_X",
        ["Z790GAMINGX"] = "Z790_GAMING_X",
        ["Z790GAMINGXAX"] = "Z790_GAMING_X_AX",
        ["Z790UD"] = "Z790_UD",
        ["Z790UDAC"] = "Z790_UD_AC",
    };
    private static string Normalize(string value) => new(value.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
    private static SuperIoChannel V(string name, int index) => new(name, index);
    private static SuperIoChannel V(string name, int index, bool hidden) => new(name, index, Hidden: hidden);
    private static SuperIoChannel V(string name, int index, double ri, double rf, double vf = 0, bool hidden = false) => new(name, index, ri, rf, vf, hidden);
    public static SuperIoLayout For(IteChip chip, BoardIdentity board)
    {
        string maker = board.Manufacturer.StartsWith("Gigabyte", StringComparison.OrdinalIgnoreCase) ? "Gigabyte" :
            board.Manufacturer.StartsWith("ASUSTeK", StringComparison.OrdinalIgnoreCase) || board.Manufacturer.Equals("ASUS", StringComparison.OrdinalIgnoreCase) || board.Manufacturer.StartsWith("ASUS ", StringComparison.OrdinalIgnoreCase) ? "ASUS" :
            board.Manufacturer.Equals("ASRock", StringComparison.OrdinalIgnoreCase) ? "ASRock" :
            board.Manufacturer.StartsWith("DFI", StringComparison.OrdinalIgnoreCase) ? "DFI" :
            board.Manufacturer.StartsWith("Biostar", StringComparison.OrdinalIgnoreCase) ? "Biostar" :
            board.Manufacturer.StartsWith("Shuttle", StringComparison.OrdinalIgnoreCase) ? "Shuttle" :
            board.Manufacturer.StartsWith("ECS", StringComparison.OrdinalIgnoreCase) || board.Manufacturer.StartsWith("ELITEGROUP", StringComparison.OrdinalIgnoreCase) ? "ECS" : "Other";
        string key = Normalize(board.Product);
        string model = ModelAliases.GetValueOrDefault(key, key);
        char family = chip.Id is "it8705f" or "it8712f" or "it8716f" or "it8718f" or "it8720f" or "it8726f" ? 'A' : chip.Id is "it87952e" or "it8792e" or "it8790e" ? 'C' : 'B';
        if (family == 'A' && maker == "ASRock" && model == "P55_Deluxe") return AsrockP55();
        if (family == 'A' && maker == "ASUS" && MatchAASUS0(model)) return CreateAASUS0(chip, model);
        if (family == 'A' && maker == "ASUS" && MatchAASUS1(model)) return CreateAASUS1(chip, model);
        if (family == 'A' && maker == "ASUS" && MatchAASUS2(model)) return CreateAASUS2(chip, model);
        if (family == 'A' && maker == "DFI" && MatchADFI6(model)) return CreateADFI6(chip, model);
        if (family == 'A' && maker == "DFI" && MatchADFI7(model)) return CreateADFI7(chip, model);
        if (family == 'A' && maker == "Gigabyte" && MatchAGigabyte9(model)) return CreateAGigabyte9(chip, model);
        if (family == 'A' && maker == "Gigabyte" && MatchAGigabyte10(model)) return CreateAGigabyte10(chip, model);
        if (family == 'A' && maker == "Gigabyte" && MatchAGigabyte11(model)) return CreateAGigabyte11(chip, model);
        if (family == 'A' && maker == "Gigabyte" && MatchAGigabyte12(model)) return CreateAGigabyte12(chip, model);
        if (family == 'A' && maker == "Gigabyte" && MatchAGigabyte13(model)) return CreateAGigabyte13(chip, model);
        if (family == 'A' && maker == "Gigabyte" && MatchAGigabyte14(model)) return CreateAGigabyte14(chip, model);
        if (family == 'A' && maker == "Gigabyte" && MatchAGigabyte15(model)) return CreateAGigabyte15(chip, model);
        if (family == 'A' && maker == "Gigabyte" && MatchAGigabyte16(model)) return CreateAGigabyte16(chip, model);
        if (family == 'A' && maker == "Gigabyte" && MatchAGigabyte17(model)) return CreateAGigabyte17(chip, model);
        if (family == 'A' && maker == "Gigabyte" && MatchAGigabyte18(model)) return CreateAGigabyte18(chip, model);
        if (family == 'A' && maker == "Gigabyte" && MatchAGigabyte19(model)) return CreateAGigabyte19(chip, model);
        if (family == 'A' && maker == "Gigabyte" && MatchAGigabyte20(model)) return CreateAGigabyte20(chip, model);
        if (family == 'A' && maker == "Gigabyte" && MatchAGigabyte21(model)) return CreateAGigabyte21(chip, model);
        if (family == 'B' && maker == "ASUS" && MatchBASUS0(model)) return CreateBASUS0(chip, model);
        if (family == 'B' && maker == "ASUS" && MatchBASUS1(model)) return CreateBASUS1(chip, model);
        if (family == 'B' && maker == "ASUS" && MatchBASUS2(model)) return CreateBASUS2(chip, model);
        if (family == 'B' && maker == "ASUS" && MatchBASUS3(model)) return CreateBASUS3(chip, model);
        if (family == 'B' && maker == "ASUS" && MatchBASUS4(model)) return CreateBASUS4(chip, model);
        if (family == 'B' && maker == "ECS" && MatchBECS6(model)) return CreateBECS6(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte8(model)) return CreateBGigabyte8(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte9(model)) return CreateBGigabyte9(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte10(model)) return CreateBGigabyte10(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte11(model)) return CreateBGigabyte11(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte12(model)) return CreateBGigabyte12(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte13(model)) return CreateBGigabyte13(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte14(model)) return CreateBGigabyte14(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte15(model)) return CreateBGigabyte15(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte16(model)) return CreateBGigabyte16(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte17(model)) return CreateBGigabyte17(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte18(model)) return CreateBGigabyte18(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte19(model)) return CreateBGigabyte19(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte20(model)) return CreateBGigabyte20(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte21(model)) return CreateBGigabyte21(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte22(model)) return CreateBGigabyte22(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte23(model)) return CreateBGigabyte23(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte24(model)) return CreateBGigabyte24(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte25(model)) return CreateBGigabyte25(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte26(model)) return CreateBGigabyte26(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte27(model)) return CreateBGigabyte27(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte28(model)) return CreateBGigabyte28(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte29(model)) return CreateBGigabyte29(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte30(model)) return CreateBGigabyte30(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte31(model)) return CreateBGigabyte31(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte32(model)) return CreateBGigabyte32(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte33(model)) return CreateBGigabyte33(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte34(model)) return CreateBGigabyte34(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte35(model)) return CreateBGigabyte35(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte36(model)) return CreateBGigabyte36(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte37(model)) return CreateBGigabyte37(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte38(model)) return CreateBGigabyte38(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte39(model)) return CreateBGigabyte39(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte40(model)) return CreateBGigabyte40(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte41(model)) return CreateBGigabyte41(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte42(model)) return CreateBGigabyte42(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte43(model)) return CreateBGigabyte43(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte44(model)) return CreateBGigabyte44(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte45(model)) return CreateBGigabyte45(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte46(model)) return CreateBGigabyte46(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte47(model)) return CreateBGigabyte47(chip, model);
        if (family == 'B' && maker == "Gigabyte" && MatchBGigabyte48(model)) return CreateBGigabyte48(chip, model);
        if (family == 'B' && maker == "Biostar" && MatchBBiostar50(model)) return CreateBBiostar50(chip, model);
        if (family == 'B' && maker == "Biostar" && MatchBBiostar51(model)) return CreateBBiostar51(chip, model);
        if (family == 'B' && maker == "Shuttle" && MatchBShuttle53(model)) return CreateBShuttle53(chip, model);
        if (family == 'C' && maker == "Gigabyte" && MatchCGigabyte0(model)) return CreateCGigabyte0(chip, model);
        if (family == 'C' && maker == "Gigabyte" && MatchCGigabyte1(model)) return CreateCGigabyte1(chip, model);
        if (family == 'C' && maker == "Gigabyte" && MatchCGigabyte2(model)) return CreateCGigabyte2(chip, model);
        if (family == 'C' && maker == "Gigabyte" && MatchCGigabyte3(model)) return CreateCGigabyte3(chip, model);
        if (family == 'C' && maker == "Gigabyte" && MatchCGigabyte4(model)) return CreateCGigabyte4(chip, model);
        if (family == 'C' && maker == "Gigabyte" && MatchCGigabyte5(model)) return CreateCGigabyte5(chip, model);
        if (family == 'A' && maker == "ASUS") return CreateAASUS3(chip, model);
        if (family == 'A' && maker == "ASRock") return CreateAASRock5(chip, model);
        if (family == 'A' && maker == "DFI") return CreateADFI8(chip, model);
        if (family == 'A' && maker == "Gigabyte") return CreateAGigabyte22(chip, model);
        if (family == 'B' && maker == "ASUS") return CreateBASUS5(chip, model);
        if (family == 'B' && maker == "ECS") return CreateBECS7(chip, model);
        if (family == 'B' && maker == "Gigabyte") return CreateBGigabyte49(chip, model);
        if (family == 'B' && maker == "Biostar") return CreateBBiostar52(chip, model);
        if (family == 'B' && maker == "Shuttle") return CreateBShuttle54(chip, model);
        if (family == 'C' && maker == "Gigabyte") return CreateCGigabyte6(chip, model);
        return Default(chip, family);
    }
    private static SuperIoLayout AsrockP55()
    {
        var x = new SuperIoLayout();
        x.Voltages.AddRange([V("Vcore", 0), V("+3.3V", 2), V("+12V", 4, 30, 10), V("+5V", 5, 6.8, 10), V("CMOS Battery", 8)]);
        x.Temperatures.AddRange([new("CPU", 0), new("Motherboard", 1)]);
        x.Fans.AddRange([new("CPU Fan", 0), new("Chassis Fan #1", 1)]);
        return x;
    }

    private static SuperIoLayout Default(IteChip chip, char family)
    {
        var x = new SuperIoLayout();
        if (family == 'A')
        {
            x.Voltages.Add(V("Vcore", 0));
            for (int i = 1; i < 8; i++) x.Voltages.Add(V($"Voltage #{i + 1}", i, true));
            x.Voltages.Add(V("CMOS Battery", 8));
        }
        else
        {
            for (int i = 0; i < 7; i++) x.Voltages.Add(V($"Voltage #{i + 1}", i, true));
            x.Voltages.Add(V("+3V Standby", 7, 10, 10, 0, true));
            x.Voltages.Add(V("CMOS Battery", 8, 10, 10));
        }
        for (int i = 0; i < chip.Temperatures; i++) x.Temperatures.Add(new($"Temperature #{i + 1}", i));
        for (int i = 0; i < chip.Fans; i++) x.Fans.Add(new($"Fan #{i + 1}", i));
        for (int i = 0; i < chip.Controls; i++) x.Controls.Add(new($"Fan #{i + 1}", i));
        return x;
    }
}
