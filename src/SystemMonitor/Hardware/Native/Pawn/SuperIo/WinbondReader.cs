// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
namespace SystemMonitor.Hardware.Native.Pawn.SuperIo;

public sealed class WinbondReader
{
    private static readonly byte[] FanBits = [0x47, 0x4B, 0x4C, 0x59, 0x5D];
    private static readonly int[] Div0 = [36, 38, 30, 8, 10];
    private static readonly int[] Div1 = [37, 39, 31, 9, 11];
    private static readonly int[] Div2 = [5, 6, 7, 23, 15];
    private static readonly byte[] FanRegisters = [0x28, 0x29, 0x2A, 0x3F, 0x53];
    private static readonly byte[] PwmRegisters = [0x01, 0x03, 0x11];
    private readonly ISuperIoBus _bus;
    private readonly bool[] _peci = new bool[3];

    public WinbondDevice Device { get; }
    public double?[] Voltages { get; }
    public double?[] Temperatures { get; }
    public double?[] Fans { get; }
    public double?[] Controls { get; }

    public WinbondReader(ISuperIoBus bus, WinbondDevice device)
    {
        _bus = bus;
        Device = device;
        // LHM creates no channels when the runtime vendor ID is not Winbond.
        bool valid = (Read(0x80, 0x4F) << 8 | Read(0, 0x4F)) == 0x5CA3;
        Voltages = new double?[valid ? device.Chip.Voltages : 0];
        Temperatures = new double?[valid ? device.Chip.Temperatures : 0];
        Fans = new double?[valid ? device.Chip.Fans : 0];
        Controls = new double?[valid ? device.Chip.Controls : 0];
        if (!valid) return;
        byte source = Read(0, 0x49);
        if (device.Chip.Id is "w83627dhg" or "w83627dhgp")
        {
            _peci[0] = (source & 7) != 0;
            _peci[1] = (source & 0x70) != 0;
        }
        else if (device.Chip.Id is "w83667hg" or "w83667hgb")
        {
            _peci[0] = (source & 4) != 0;
            _peci[1] = (source & 0x40) != 0;
        }
    }

    public void Update()
    {
        bool old = Device.Chip.Id is "w83627hf" or "w83627thf" or "w83687thf";
        for (int i = 0; i < Voltages.Length; i++)
        {
            byte register = old ? (byte)(i < 5 ? 0x20 + i : 0x50 + i - 5) :
                (byte)(i < 7 ? 0x20 + i : 0x50 + i - 7);
            byte bank = (byte)(old ? i < 5 ? 0 : 5 : i < 7 ? 0 : 5);
            if (register == 0x51 && (Read(0, 0x5D) & 1) == 0) { Voltages[i] = null; continue; }
            byte raw = Read(bank, register);
            double value = old && i == 0 ? (Read(0, 0x18) & 1) == 0 ? 0.016f * raw : 0.00488f * raw + 0.69f :
                (old ? 0.016f : 0.008f) * raw;
            Voltages[i] = value > 0 ? value : null;
        }
        for (int i = 0; i < Temperatures.Length; i++)
        {
            byte bank = (byte)(i < 2 ? i + 1 : 0);
            byte register = (byte)(i < 2 ? 0x50 : 0x27);
            int raw = (sbyte)Read(bank, register) << 1;
            if (bank != 0) raw |= Read(bank, (byte)(register + 1)) >> 7;
            double value = raw / 2.0;
            Temperatures[i] = value is >= -55 and <= 125 && !_peci[i] ? value : null;
        }
        ulong bits = 0;
        foreach (byte register in FanBits) bits = bits << 8 | Read(0, register);
        for (int i = 0; i < Fans.Length; i++)
        {
            int count = Read((byte)(i == 4 ? 5 : 0), FanRegisters[i]);
            int divisorBits = (int)((((bits >> Div2[i]) & 1) << 2) |
                (((bits >> Div1[i]) & 1) << 1) | ((bits >> Div0[i]) & 1));
            // LHM adjusts the divisor after reading. This read-only port retains the current divisor.
            Fans[i] = count == 0 ? null : count == 0xFF ? 0 : 1.35e6f / (count * (1 << divisorBits));
        }
        for (int i = 0; i < Controls.Length; i++)
        {
            byte register = Device.Chip.Id == "w83627hf" ? (byte)(0x5A + i) : PwmRegisters[i];
            Controls[i] = Math.Round(Read(0, register) * 100.0f / 255);
        }
    }

    private byte Read(byte bank, byte register)
    {
        ushort port = Device.BasePort;
        _bus.WritePort((ushort)(port + 5), 0x4E);
        _bus.WritePort((ushort)(port + 6), bank);
        _bus.WritePort((ushort)(port + 5), register);
        return _bus.ReadPort((ushort)(port + 6));
    }
}
