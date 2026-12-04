// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
namespace SystemMonitor.Hardware.Native.Pawn.SuperIo;

public static class IteDetector
{
    public static IteDevice? Detect(ISuperIoBus bus, int slot)
    {
        ushort config = slot == 0 ? (ushort)0x2E : (ushort)0x4E;
        bool entered = false;
        try
        {
            bus.SelectSlot(slot);
            ushort id = slot == 1 ? bus.ReadWord(0x20) : (ushort)0xFFFF;
            if (id == 0xFFFF || slot == 0)
            {
                bus.WritePort(config, 0x87);
                bus.WritePort(config, 0x01);
                bus.WritePort(config, 0x55);
                bus.WritePort(config, slot == 0 ? (byte)0x55 : (byte)0xAA);
                entered = true;
                id = bus.ReadWord(0x20);
            }
            var chip = IteChip.Identify(id);
            if (chip is null) return null;
            bus.FindBars();
            bus.WriteRegister(0x07, 0x04);
            ushort address = bus.ReadWord(0x60);
            Thread.Sleep(1);
            ushort verify = bus.ReadWord(0x60);
            byte version = (byte)(bus.ReadRegister(0x22) & 0x0F);
            bus.WriteRegister(0x07, id == 0x8705 ? (byte)0x05 : (byte)0x07);
            byte gpioRegister = id == 0x8705 ? (byte)0x60 : (byte)0x62;
            ushort gpio = bus.ReadWord(gpioRegister);
            Thread.Sleep(1);
            ushort gpioVerify = bus.ReadWord(gpioRegister);
            if (address != verify || Invalid(address) || gpio != gpioVerify || Invalid(gpio)) return null;
            return new IteDevice(slot, address, version, chip);
        }
        catch (PawnIoException) { return null; }
        finally
        {
            // Вторичный IT879x на 0x4E LHM оставляет в конфигурационном режиме.
            if (entered && slot == 0)
                try { bus.WritePort(config, 0x02); bus.WritePort((ushort)(config + 1), 0x02); }
                catch (PawnIoException) { }
        }
    }

    private static bool Invalid(ushort address) => address < 0x100 || (address & 0xF007) != 0;
}
