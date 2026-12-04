// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
namespace SystemMonitor.Hardware.Native.Pawn.SuperIo;

// Портовые операции оставлены здесь, чтобы декодер можно было проверять без драйвера.
public interface ISuperIoBus : IDisposable
{
    void SelectSlot(int slot);
    void FindBars();
    byte ReadPort(ushort port);
    void WritePort(ushort port, byte value);
    byte ReadRegister(byte register);
    ushort ReadWord(byte register);
    void WriteRegister(byte register, byte value);
}

internal sealed class PawnSuperIoBus(PawnIoModule pawn) : ISuperIoBus
{
    public void SelectSlot(int slot) => pawn.Call("ioctl_select_slot", slot);
    public void FindBars() => pawn.Call("ioctl_find_bars");
    public byte ReadPort(ushort port) => (byte)pawn.Read("ioctl_pio_inb", port);
    public void WritePort(ushort port, byte value) => pawn.Call("ioctl_pio_outb", port, value);
    public byte ReadRegister(byte register) => (byte)pawn.Read("ioctl_superio_inb", register);
    public ushort ReadWord(byte register) => (ushort)pawn.Read("ioctl_superio_inw", register);
    public void WriteRegister(byte register, byte value) => pawn.Call("ioctl_superio_outb", register, value);
    public void Dispose() => pawn.Dispose();
}
