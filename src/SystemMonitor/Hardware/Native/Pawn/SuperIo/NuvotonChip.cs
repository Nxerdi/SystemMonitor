// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
namespace SystemMonitor.Hardware.Native.Pawn.SuperIo;

public sealed record NuvotonChip(string Id, string Name, bool Ec, int Voltages, int Temperatures, int Fans, int Controls)
{
    public static NuvotonChip? Identify(byte id, byte revision, BoardIdentity? board = null) => (id, revision) switch
    {
        (0xB4, >= 0x70 and <= 0x7F) => New("nct6771f", 9, 4, 4, 3),
        (0xC3, >= 0x30 and <= 0x3F) => New("nct6776f", 9, 4, 5, 3),
        (0xC4, >= 0x50 and <= 0x5F) => New("nct610xd", 9, 7, 3, 3),
        (0xC5, >= 0x60 and <= 0x6F) => New("nct6779d", 16, 7, 5, 5),
        (0xC7, 0x32) => New("nct6683d", 14, 11, 17, 8, true),
        (0xC8, 0x03) => New("nct6791d", 16, 26, 6, 6),
        (0xC9, 0x11) => New("nct6792d", 16, 26, 6, 6),
        (0xC9, 0x13) => New("nct6792da", 16, 7, 6, 6),
        (0xD1, 0x21) => New("nct6793d", 16, 26, 6, 6),
        (0xD3, 0x52) => New("nct6795d", 16, 26, 6, 6),
        (0xD4, 0x23) => New("nct6796d", 16, 26, 6, 6),
        (0xD4, 0x2A) when board?.Product.Equals("X870E Nova WiFi", StringComparison.OrdinalIgnoreCase) == true => New("nct5585d", 16, 4, 7, 7),
        (0xD4, 0x2A) => New("nct6796dr", 16, 26, 7, 7),
        (0xD4, 0x2B) => New("nct6798d", 16, 27, 7, 7),
        (0xD4, 0x40 or 0x41) => New("nct6686d", 14, 11, 17, 8, true),
        (0xD4, 0x51) => New("nct6797d", 16, 26, 7, 7),
        (0xD5, 0x92) when (board?.Manufacturer.Equals("MSI", StringComparison.OrdinalIgnoreCase) == true ||
            board?.Manufacturer.StartsWith("Micro-Star International", StringComparison.OrdinalIgnoreCase) == true) &&
            new[] { "B840", "B850", "B860", "X870", "Z890" }.Any(prefix => board.Product.Contains(prefix, StringComparison.OrdinalIgnoreCase)) =>
            New("nct6687dr", 14, 7, 16, 16, true),
        (0xD5, 0x92) => New("nct6687d", 14, 11, 17, 8, true),
        (0xD8, 0x02) when board?.Manufacturer.Equals("ASRock", StringComparison.OrdinalIgnoreCase) == true &&
            (board.Product.Contains("X870E Nova WiFi", StringComparison.OrdinalIgnoreCase) ||
             board.Product.Contains("B650M-HDV/M.2", StringComparison.OrdinalIgnoreCase)) => New("nct6796ds", 16, 11, 7, 7),
        (0xD8, 0x02) => New("nct6799d", 16, 27, 7, 7),
        (0xD8, 0x06) => New("nct6701d", 16, 28, 7, 7),
        _ => null
    };

    private static NuvotonChip New(string id, int v, int t, int f, int c, bool ec = false) =>
        new(id, id == "nct6796dr" ? "Nuvoton NCT6796D-R" :
            id == "nct6796ds" ? "Nuvoton NCT6796D-S" : id == "nct6687dr" ? "Nuvoton NCT6687D-R" :
            id == "nct610xd" ? "Nuvoton NCT6102D/NCT6104D/NCT6106D" :
            id == "nct6792da" ? "Nuvoton NCT6792D-A" :
            $"Nuvoton {id.ToUpperInvariant()}", ec, v, t, f, c);
}
