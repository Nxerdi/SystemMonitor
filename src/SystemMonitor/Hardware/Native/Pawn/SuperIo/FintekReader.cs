// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
namespace SystemMonitor.Hardware.Native.Pawn.SuperIo;

public sealed class FintekReader
{
    private readonly ISuperIoBus _bus;
    public FintekDevice Device { get; }
    public double?[] Voltages { get; }
    public double?[] Temperatures { get; }
    public double?[] Fans { get; }
    public double?[] Controls { get; }

    public FintekReader(ISuperIoBus bus, FintekDevice device)
    {
        _bus = bus;
        Device = device;
        Voltages = new double?[device.Chip.Voltages];
        Temperatures = new double?[device.Chip.Temperatures];
        Fans = new double?[device.Chip.Fans];
        Controls = new double?[device.Chip.Controls];
    }

    public void Update()
    {
        for (int i = 0; i < Voltages.Length; i++)
            Voltages[i] = Device.Chip.Id == "f71808e" && i == 6 ? 0 : 0.008f * Read((byte)(0x20 + i));
        for (int i = 0; i < Temperatures.Length; i++)
        {
            if (Device.Chip.Id == "f71858")
            {
                int mode = Read(0x69) & 3;
                int high = Read((byte)(0x70 + 2 * i));
                int low = Read((byte)(0x71 + 2 * i));
                if (high is 0xBB or 0xCC) { Temperatures[i] = null; continue; }
                int bits = mode == 2 ? (high & 0x80) << 8 : mode == 3 ? (low & 1) << 15 : 0;
                bits |= high << 7;
                bits |= (low & 0xE0) >> 1;
                Temperatures[i] = (short)(bits & 0xFFF0) / 128.0f;
            }
            else
            {
                sbyte value = (sbyte)Read((byte)(0x70 + 2 * (i + 1)));
                Temperatures[i] = value is > 0 and < 127 ? value : null;
            }
        }
        for (int i = 0; i < Fans.Length; i++)
        {
            int value = Read((byte)(0xA0 + i * 0x10)) << 8 | Read((byte)(0xA1 + i * 0x10));
            Fans[i] = value == 0 ? null : value < 0x0FFF ? 1.5e6f / value : 0;
        }
        for (int i = 0; i < Controls.Length; i++)
            Controls[i] = Read((byte)(Device.Chip.Id is "f71882" or "f71889ad" ? 0xA3 + 0x10 * i : 0x2D + i)) * 100.0f / 255;
    }

    private byte Read(byte register)
    {
        _bus.WritePort((ushort)(Device.BasePort + 5), register);
        return _bus.ReadPort((ushort)(Device.BasePort + 6));
    }
}
