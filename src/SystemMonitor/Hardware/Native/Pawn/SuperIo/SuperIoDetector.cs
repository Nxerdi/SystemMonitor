// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
namespace SystemMonitor.Hardware.Native.Pawn.SuperIo;

public sealed record SuperIoDevice(int Slot, ushort BasePort, NuvotonChip Chip);

public static class SuperIoDetector
{
    public static SuperIoDevice? Detect(ISuperIoBus bus, int slot, BoardIdentity? board = null)
    {
        ushort config = slot == 0 ? (ushort)0x2E : (ushort)0x4E;
        try
        {
            bus.SelectSlot(slot);
            bus.WritePort(config, 0x87);
            bus.WritePort(config, 0x87);
            var chip = NuvotonChip.Identify(bus.ReadRegister(0x20), bus.ReadRegister(0x21), board);
            if (chip is null) return null;
            bus.FindBars();
            bus.WriteRegister(0x07, 0x0B);
            ushort address = bus.ReadWord(0x60);
            ushort verify = bus.ReadWord(0x60);
            if (chip.Id == "nct6701d" && address == verify && Invalid(address))
            {
                address = bus.ReadWord(0x64);
                verify = bus.ReadWord(0x64);
            }
            if (address != verify) return null;
            if ((address & 7) == 5) address &= 0xFFF8;
            if (Invalid(address)) return null;
            return new SuperIoDevice(slot, address, chip);
        }
        catch (PawnIoException) { return null; }
        finally { try { bus.WritePort(config, 0xAA); } catch (PawnIoException) { } }
    }

    private static bool Invalid(ushort address) => address < 0x100 || (address & 0xF007) != 0;
}
