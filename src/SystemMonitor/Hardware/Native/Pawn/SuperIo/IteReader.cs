// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
namespace SystemMonitor.Hardware.Native.Pawn.SuperIo;

public sealed class IteReader
{
    private static readonly byte[] VoltageRegisters = [0x20, 0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x28, 0x2F, 0x2C, 0x2D, 0x2E];
    private static readonly byte[] FanRegisters = [0x0D, 0x0E, 0x0F, 0x80, 0x82, 0x4C];
    private static readonly byte[] FanHighRegisters = [0x18, 0x19, 0x1A, 0x81, 0x83, 0x4D];
    private static readonly byte[] ExtendedPwmRegisters = [0x63, 0x6B, 0x73, 0x7B, 0xA3, 0xAB];
    private readonly ISuperIoBus _bus;
    private readonly bool[] _fansDisabled;
    private readonly bool _has16BitFanCounter;
    private readonly bool _valid;

    public IteDevice Device { get; }
    public double?[] Voltages { get; }
    public double?[] Temperatures { get; }
    public double?[] Fans { get; }
    public double?[] Controls { get; }

    public IteReader(ISuperIoBus bus, IteDevice device)
    {
        _bus = bus;
        Device = device;
        // LHM не публикует каналы, если аппаратный монитор не ответил как ITE.
        bool valid = TryRead(0x58, out byte vendor) && vendor is 0x90 or 0x7F &&
            TryRead(0x00, out byte configuration) &&
            ((configuration & 0x10) != 0 || device.Chip.Id is "it8655e" or "it8665e");
        _valid = valid;
        Voltages = new double?[valid ? device.Chip.Voltages : 0];
        Temperatures = new double?[valid ? device.Chip.Temperatures : 0];
        Fans = new double?[valid ? device.Chip.Fans : 0];
        Controls = new double?[valid ? device.Chip.Controls : 0];
        _fansDisabled = new bool[Fans.Length];
        _has16BitFanCounter = (device.Chip.Id != "it8705f" || device.Version >= 3) &&
            (device.Chip.Id != "it8712f" || device.Version >= 8);
        if (!_has16BitFanCounter || !TryRead(0x0C, out byte modes)) return;
        if (Fans.Length >= 5)
        {
            _fansDisabled[3] = (modes & 0x10) == 0;
            _fansDisabled[4] = (modes & 0x20) == 0;
        }
        if (Fans.Length >= 6)
        {
            if (device.Chip.Id == "it8665e")
            {
                if (TryRead(0x0B, out byte alternate)) _fansDisabled[5] = (alternate & 0x08) == 0;
            }
            else _fansDisabled[5] = (modes & 0x04) == 0;
        }
    }

    public void Update()
    {
        if (!_valid) return;
        if (Device.Chip.SelectBankZero && TryRead(0x06, out byte bank))
            WriteRuntime(0x06, (byte)(bank & 0x9F));

        for (int i = 0; i < Voltages.Length; i++)
            if (TryRead(VoltageRegisters[i], out byte raw))
                Voltages[i] = raw == 0 ? null : (double)(raw * (float)Device.Chip.VoltageGain);

        for (int i = 0; i < Temperatures.Length; i++)
            if (TryRead((byte)(0x29 + i), out byte raw))
            {
                sbyte value = unchecked((sbyte)raw);
                Temperatures[i] = value is > 0 and < 127 ? value : null;
            }

        for (int i = 0; i < Fans.Length; i++)
        {
            if (_fansDisabled[i]) continue;
            byte lowReg = i == 5 && Device.Chip.AlternateSixthFan ? (byte)0x93 : FanRegisters[i];
            if (!TryRead(lowReg, out byte low)) continue;
            if (_has16BitFanCounter)
            {
                byte highReg = i == 5 && Device.Chip.AlternateSixthFan ? (byte)0x94 : FanHighRegisters[i];
                if (!TryRead(highReg, out byte high)) continue;
                int count = low | (high << 8);
                Fans[i] = count <= 0x3F ? null : count == 0xFFFF ? 0 : (double)(1.35e6f / (count * 2));
            }
            else
            {
                int divisor = 2;
                if (i < 2)
                {
                    if (!TryRead(0x0B, out byte divisors)) continue;
                    divisor = 1 << ((divisors >> (3 * i)) & 7);
                }
                Fans[i] = low == 0 ? null : low == 0xFF ? 0 : (double)(1.35e6f / (low * divisor));
            }
        }

        for (int i = 0; i < Controls.Length; i++)
        {
            byte pwmReg = Device.Chip.Id switch
            {
                "it8665e" or "it8625e" => new byte[] { 0x15, 0x16, 0x17, 0x1E, 0x1F, 0x92 }[i],
                _ => new byte[] { 0x15, 0x16, 0x17, 0x7F, 0xA7, 0xAF }[i]
            };
            if (!TryRead(pwmReg, out byte pwm)) continue;
            if ((pwm & 0x80) != 0) { Controls[i] = null; continue; }
            if (Device.Chip.ExtendedPwm)
            {
                if (TryRead(ExtendedPwmRegisters[i], out byte ext))
                    Controls[i] = Math.Round((float)(ext * 100f / 255f));
            }
            else Controls[i] = Math.Round((float)((pwm & 0x7F) * 100f / 127f));
        }
    }

    private bool TryRead(byte register, out byte value)
    {
        ushort address = (ushort)(Device.BasePort + 5);
        _bus.WritePort(address, register);
        value = _bus.ReadPort((ushort)(address + 1));
        return _bus.ReadPort(address) == register || Device.Chip.Id == "it8688e";
    }

    private void WriteRuntime(byte register, byte value)
    {
        ushort address = (ushort)(Device.BasePort + 5);
        _bus.WritePort(address, register);
        _bus.WritePort((ushort)(address + 1), value);
        _bus.ReadPort(address);
    }
}
