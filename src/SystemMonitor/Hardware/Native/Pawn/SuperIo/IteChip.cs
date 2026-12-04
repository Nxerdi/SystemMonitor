// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
namespace SystemMonitor.Hardware.Native.Pawn.SuperIo;

public sealed record IteChip(string Id, string Name, int Voltages, int Temperatures, int Fans, int Controls,
    double VoltageGain, bool ExtendedPwm, bool AlternateSixthFan, bool SelectBankZero)
{
    public static IteChip? Identify(ushort id)
    {
        string? name = id switch
        {
            0x8613 => "IT8613E", 0x8620 => "IT8620E", 0x8625 => "IT8625E", 0x8628 => "IT8628E",
            0x8631 => "IT8631E", 0x8638 => "IT8638E", 0x8655 => "IT8655E", 0x8665 => "IT8665E",
            0x8686 => "IT8686E", 0x8688 => "IT8688E", 0x8689 => "IT8689E", 0x8696 => "IT8696E",
            0x8705 => "IT8705F", 0x8712 => "IT8712F", 0x8716 => "IT8716F", 0x8718 => "IT8718F",
            0x8720 => "IT8720F", 0x8721 => "IT8721F", 0x8726 => "IT8726F", 0x8728 => "IT8728F",
            0x8771 => "IT8771E", 0x8772 => "IT8772E", 0x8790 => "IT8790E", 0x8733 => "IT8792E",
            0x8695 => "IT87952E", _ => null
        };
        if (name is null) return null;
        (int v, int t, int f, int c) = name switch
        {
            "IT8613E" => (10, 4, 5, 4), "IT8625E" => (7, 3, 6, 6),
            "IT8628E" => (10, 6, 6, 6), "IT8631E" or "IT8638E" => (9, 2, 2, 2),
            "IT8665E" or "IT8689E" => (name == "IT8665E" ? 9 : 10, 6, 6, 6),
            "IT8686E" => (10, 7, 6, 5), "IT8688E" => (11, 6, 6, 5),
            "IT8696E" => (10, 6, 6, 6), "IT87952E" or "IT8792E" => (9, 3, 3, 3),
            "IT8655E" => (9, 6, 3, 3), "IT8705F" => (9, 3, 3, 3),
            "IT8620E" => (9, 3, 5, 5), _ => (9, 3, 5, 3)
        };
        double gain = name switch
        {
            "IT8613E" or "IT8620E" or "IT8628E" or "IT8631E" or "IT8638E" or
            "IT8721F" or "IT8728F" or "IT8771E" or "IT8772E" or "IT8686E" or
            "IT8688E" or "IT8689E" or "IT8696E" => 0.012,
            "IT8625E" or "IT8792E" or "IT87952E" => 0.011,
            "IT8655E" or "IT8665E" => 0.0109, _ => 0.016
        };
        bool extended = name is "IT8721F" or "IT8728F" or "IT8665E" or "IT8686E" or "IT8688E" or
            "IT8689E" or "IT87952E" or "IT8628E" or "IT8625E" or "IT8620E" or "IT8613E" or
            "IT8792E" or "IT8655E" or "IT8631E" or "IT8638E" or "IT8696E" or "IT8772E";
        return new IteChip(name.ToLowerInvariant(), "ITE " + name, v, t, f, c, gain, extended,
            name is "IT8665E" or "IT8625E", name is "IT8655E" or "IT8665E");
    }
}

public sealed record IteDevice(int Slot, ushort BasePort, byte Version, IteChip Chip);
