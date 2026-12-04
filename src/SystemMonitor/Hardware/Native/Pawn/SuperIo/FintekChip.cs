// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
namespace SystemMonitor.Hardware.Native.Pawn.SuperIo;

public sealed record FintekChip(string Id, string Name, int Voltages, int Temperatures, int Fans, int Controls)
{
    public static FintekChip? Identify(byte id, byte revision)
    {
        string? model = (id, revision) switch
        {
            (0x05, 0x07) => "F71858", (0x05, 0x41) => "F71882",
            (0x06, 0x01) => "F71862", (0x07, 0x23) => "F71889F",
            (0x08, 0x14) => "F71869", (0x09, 0x01) => "F71808E",
            (0x09, 0x09) => "F71889ED", (0x10, 0x05) => "F71889AD",
            (0x10, 0x07) => "F71869A", _ => null
        };
        if (model is null) return null;
        return new(model.ToLowerInvariant(), "Fintek " + model, model == "F71858" ? 3 : 9,
            model == "F71808E" ? 2 : 3, model is "F71858" or "F71882" ? 4 : 3,
            model == "F71882" ? 4 : model == "F71889AD" ? 3 : 0);
    }
}

public sealed record FintekDevice(int Slot, ushort BasePort, FintekChip Chip);
