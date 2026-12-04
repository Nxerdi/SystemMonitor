// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
namespace SystemMonitor.Hardware.Native.Pawn.SuperIo;

public sealed record WinbondChip(string Id, string Name, int Voltages, int Temperatures, int Fans, int Controls)
{
    public static WinbondChip? Identify(byte id, byte revision)
    {
        string? model = (id, revision) switch
        {
            (0x52, 0x17 or 0x3A or 0x41) => "W83627HF",
            (0x82, >= 0x80 and <= 0x8F) => "W83627THF",
            (0x85, 0x41) => "W83687THF",
            (0x88, >= 0x50 and <= 0x6F) => "W83627EHF",
            (0xA0, >= 0x20 and <= 0x2F) => "W83627DHG",
            (0xA5, >= 0x10 and <= 0x1F) => "W83667HG",
            (0xB0, >= 0x70 and <= 0x7F) => "W83627DHG-P",
            (0xB3, >= 0x50 and <= 0x5F) => "W83667HG-B",
            _ => null
        };
        if (model is null) return null;
        bool old = model is "W83627HF" or "W83627THF" or "W83687THF";
        int controls = model == "W83687THF" ? 0 : model == "W83627HF" ? 2 : 3;
        return new(model.Replace("-", "").ToLowerInvariant(), "Winbond " + model,
            old ? 7 : model == "W83627EHF" ? 10 : 9, 3, old ? 3 : 5, controls);
    }
}

public sealed record WinbondDevice(int Slot, ushort BasePort, byte Revision, WinbondChip Chip);
