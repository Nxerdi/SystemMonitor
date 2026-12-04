// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
namespace SystemMonitor.Hardware.Native.Pawn.SuperIo;

public static class WinbondFintekDetector
{
    public static (WinbondDevice? Winbond, FintekDevice? Fintek) Detect(ISuperIoBus bus, int slot)
    {
        ushort config = slot == 0 ? (ushort)0x2E : (ushort)0x4E;
        try
        {
            bus.SelectSlot(slot);
            bus.WritePort(config, 0x87);
            bus.WritePort(config, 0x87);
            byte id = bus.ReadRegister(0x20), revision = bus.ReadRegister(0x21);
            var winbond = WinbondChip.Identify(id, revision);
            var fintek = FintekChip.Identify(id, revision);
            if (winbond is null && fintek is null) return (null, null);
            bus.FindBars();
            bus.WriteRegister(0x07, fintek is null ? (byte)0x0B : fintek.Id == "f71858" ? (byte)0x02 : (byte)0x04);
            ushort address = bus.ReadWord(0x60);
            ushort verify = bus.ReadWord(0x60);
            if (fintek is not null && bus.ReadWord(0x23) != 0x1934) return (null, null);
            if (address != verify) return (null, null);
            if ((address & 7) == 5) address &= 0xFFF8;
            if (address < 0x100 || (address & 0xF007) != 0) return (null, null);
            return winbond is not null ? (new(slot, address, revision, winbond), null) :
                (null, new(slot, address, fintek!));
        }
        catch (PawnIoException) { return (null, null); }
        finally { try { bus.WritePort(config, 0xAA); } catch (PawnIoException) { } }
    }
}
