// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
namespace SystemMonitor.Hardware.Native.Pawn.SuperIo;

public sealed class NuvotonReader(ISuperIoBus bus, SuperIoDevice device)
{
    private static readonly ushort[] EcVoltages = [0x120, 0x122, 0x124, 0x126, 0x128, 0x12A, 0x12C, 0x12E, 0x130, 0x13A, 0x13E, 0x136, 0x138, 0x13C];
    private static readonly ushort[] EcFans = [0x140, 0x142, 0x144, 0x146, 0x148, 0x14A, 0x14C, 0x14E, 0x150, 0x152, 0x154, 0x156, 0x158, 0x15A, 0x15C, 0x15E, 0x852];
    private static readonly ushort[] EcDrFans = [0x140, 0x142, 0x144, 0x146, 0x148, 0x14A, 0x14C, 0x14E, 0x150, 0x152, 0x15E, 0x15C, 0x15A, 0x158, 0x156, 0x154];
    private static readonly ushort[] EcDrPwm = [0x160, 0x161, 0x162, 0x163, 0x164, 0x165, 0x166, 0x167,
        0xFFF, 0xC93, 0xE05, 0xE04, 0xE03, 0xE02, 0xE01, 0xE00];
    private static readonly ushort[] FanCounters = [0x4B0, 0x4B2, 0x4B4, 0x4B6, 0x4B8, 0x4BA, 0x4CC];
    private static readonly ushort[] DefaultPwm = [0x001, 0x003, 0x011, 0x013, 0x015, 0x017, 0x029];
    private static readonly ushort[] NewPwm = [0x001, 0x003, 0x011, 0x013, 0x015, 0xA09, 0xB09];

    public SuperIoDevice Device => device;
    public double?[] Voltages { get; private set; } = new double?[device.Chip.Voltages];
    public double?[] Temperatures { get; private set; } = new double?[device.Chip.Temperatures];
    public double?[] Fans { get; private set; } = new double?[device.Chip.Fans];
    public double?[] Controls { get; private set; } = new double?[device.Chip.Controls];

    // Чипы, у которых BIOS может закрыть доступ к регистрам мониторинга (бит 4 регистра конфигурации 0x28);
    // LHM снимает блокировку перед чтением. Состояние регистра общее на всю систему: если параллельно
    // работает другая программа (например, LHM), она могла уже снять его — без неё надо снимать самим.
    private static readonly HashSet<string> LockableIo = new(StringComparer.Ordinal)
    {
        "nct6791d", "nct6792d", "nct6792da", "nct6793d", "nct6795d", "nct6796d", "nct6796dr", "nct6796ds",
        "nct6797d", "nct6798d", "nct6799d", "nct5585d"
    };
    private const int NuvotonVendorId = 0x5CA3;

    private bool IsNuvotonVendor() =>
        device.Chip.Ec || device.Chip.Id == "nct6701d" || ((Read(0x804F) << 8) | Read(0x004F)) == NuvotonVendorId;

    private void DisableIoSpaceLock()
    {
        if (!LockableIo.Contains(device.Chip.Id) || IsNuvotonVendor()) return;
        ushort config = device.Slot == 0 ? (ushort)0x2E : (ushort)0x4E;
        bus.SelectSlot(device.Slot);
        bus.WritePort(config, 0x87);
        bus.WritePort(config, 0x87);
        try
        {
            byte options = bus.ReadRegister(0x28);
            if ((options & 0x10) != 0) bus.WriteRegister(0x28, (byte)(options & ~0x10));
        }
        finally { bus.WritePort(config, 0xAA); }
    }

    public void Update()
    {
        DisableIoSpaceLock();
        var v = new double?[Voltages.Length];
        var t = new double?[Temperatures.Length];
        var f = new double?[Fans.Length];
        var c = new double?[Controls.Length];
        for (int i = 0; i < v.Length; i++)
        {
            if (device.Chip.Ec)
            {
                double value = (16 * Read(EcVoltages[i]) + (Read((ushort)(EcVoltages[i] + 1)) >> 4)) / 1000.0;
                v[i] = value * (i switch { 0 => 12, 1 => 5, 4 => 2, _ => 1 });
            }
            else
            {
                ushort reg = VoltageRegister(i);
                double value = Read(reg) * 0.008;
                v[i] = value > 0 && (reg != BatteryRegister() || (Read(BatteryEnableRegister()) & 1) != 0) ? value : null;
            }
        }

        if (device.Chip.Ec)
        {
            for (int i = 0; i < t.Length; i++)
                t[i] = (sbyte)Read((ushort)(0x100 + i * 2)) + ((Read((ushort)(0x101 + i * 2)) >> 7) & 1) * 0.5;
        }
        else if (device.Chip.Id == "nct610xd")
        {
            ushort[] whole = [0x06B, 0x010, 0x011, 0x012, 0x013, 0x014, 0x015];
            ushort[] halves = [0, 0x016, 0x01B, 0x01B, 0x016, 0x01B, 0x01B];
            int[] bits = [0, 0, 1, 2, 3, 4, 5];
            for (int i = 0; i < t.Length; i++)
                t[i] = (sbyte)Read(whole[i]) + (i == 0 ? 0 : ((Read(halves[i]) >> bits[i]) & 1) * 0.5);
        }
        else if (device.Chip.Id is "nct6771f" or "nct6776f")
        {
            ushort[] whole = [0x027, 0x073, 0x075, 0x077];
            ushort[] half = [0, 0x074, 0x076, 0x078];
            for (int i = 0; i < t.Length; i++)
                t[i] = (sbyte)Read(whole[i]) + (i == 0 ? 0 : ((Read(half[i]) >> 7) & 1) * 0.5);
        }
        else ReadMappedTemperatures(t);

        for (int i = 0; i < f.Length; i++)
        {
            if (device.Chip.Ec)
            {
                ushort reg = device.Chip.Id == "nct6687dr" ? EcDrFans[i] : EcFans[i];
                byte high = Read(reg), low = Read((ushort)(reg + 1));
                int count = (high << 8) | low;
                f[i] = device.Chip.Id != "nct6687dr" && i == 16 ? DecodeCounter(high, low) : count;
            }
            else if (device.Chip.Id is "nct610xd" or "nct6771f" or "nct6776f")
            {
                ushort reg = device.Chip.Id == "nct610xd" ? (ushort)(0x030 + i * 2) : (ushort)(0x656 + i * 2);
                int rpm = (Read(reg) << 8) | Read((ushort)(reg + 1));
                f[i] = rpm > (device.Chip.Id == "nct6771f" ? 20 : 164) ? rpm : 0;
            }
            else f[i] = DecodeCounter(Read(FanCounters[i]), Read((ushort)(FanCounters[i] + 1)));
        }

        for (int i = 0; i < c.Length; i++)
        {
            ushort reg = device.Chip.Id == "nct6687dr" ? EcDrPwm[i] :
                device.Chip.Ec ? (ushort)(0x160 + i) : device.Chip.Id == "nct610xd" ? (ushort)(0x04A + i) :
                device.Chip.Id is "nct6797d" or "nct6798d" or "nct6799d" or "nct6796ds" or "nct5585d" ? NewPwm[i] : DefaultPwm[i];
            double value = Read(reg) / 2.55;
            c[i] = device.Chip.Ec ? Math.Round(value) : value;
        }

        Voltages = v; Temperatures = t; Fans = f; Controls = c;
    }

    private ushort VoltageRegister(int i) => device.Chip.Id switch
    {
        "nct610xd" => (ushort)(i < 6 ? 0x300 + i : 0x307 + i - 6),
        "nct6771f" or "nct6776f" => (ushort)(i < 7 ? 0x020 + i : 0x550 + i - 7),
        _ => (ushort)(0x480 + i)
    };
    private ushort BatteryRegister() => device.Chip.Id switch { "nct610xd" => 0x308, "nct6771f" or "nct6776f" => 0x551, _ => 0x488 };
    private ushort BatteryEnableRegister() => device.Chip.Id == "nct610xd" ? (ushort)0x318 : (ushort)0x05D;

    private static double? DecodeCounter(byte high, byte low)
    {
        int count = (high << 5) | (low & 0x1F);
        return count >= 0x1FFF ? 0 : count < 0x15 ? null : 1_350_000.0 / count;
    }

    private readonly record struct TempMap(int Source, ushort Register, ushort Half = 0, int Bit = -1, ushort SourceRegister = 0, ushort Alternate = 0);

    private void ReadMappedTemperatures(double?[] output)
    {
        if (device.Chip.Id == "nct6701d") { Read6701Temperatures(output); return; }
        TempMap[] map = device.Chip.Id is "nct6796d" or "nct6796dr" or "nct6797d" or "nct6798d" or "nct6799d"
            ? NewTemperatureMap(device.Chip.Id is "nct6798d" or "nct6799d") :
            device.Chip.Id == "nct6796ds" ? DsTemperatureMap() :
            device.Chip.Id == "nct5585d" ? Nct5585TemperatureMap() :
            device.Chip.Id is "nct6791d" or "nct6792d" or "nct6793d" or "nct6795d" ?
            GroupATemperatureMap() : OldTemperatureMap();
        ulong seen = 0;
        for (int i = 0; i < Math.Min(map.Length, output.Length); i++)
        {
            var m = map[i];
            if (m.Register == 0) continue;
            int raw = (sbyte)Read(m.Register) << 1;
            if (m.Bit >= 0) raw |= (Read(m.Half) >> m.Bit) & 1;
            int source = m.SourceRegister == 0 ? m.Source : Read(m.SourceRegister) & 0x1F;
            if (source >= 64 || (seen & (1UL << source)) != 0) continue;
            double value = raw * 0.5;
            if (value is < -55 or > 125) continue;
            seen |= 1UL << source;
            for (int j = 0; j < Math.Min(map.Length, output.Length); j++)
                if (map[j].Source == source) output[j] = value;
        }
        for (int i = 0; i < Math.Min(map.Length, output.Length); i++)
        {
            var m = map[i];
            if (m.Alternate == 0 || (seen & (1UL << m.Source)) != 0) continue;
            double value = (sbyte)Read(m.Alternate);
            if (value is > 0 and <= 125) output[i] = value;
        }
    }

    private static TempMap[] OldTemperatureMap() =>
    [
        new(16, 0x027, SourceRegister: 0x621), new(2, 0x073, 0x074, 7, 0x100, 0x491),
        new(1, 0x075, 0x076, 7, 0x200, 0x490), new(3, 0x077, 0x078, 7, 0x300, 0x492),
        new(4, 0x079, 0x07A, 7, 0x800, 0x493), new(5, 0x07B, 0x07C, 7, 0x900, 0x494),
        new(6, 0x150, 0x151, 7, 0x622, 0x495)
    ];

    private static TempMap[] GroupATemperatureMap() =>
    [
        new(16, 0x073, 0x074, 7, 0x100), new(2, 0x075, 0x076, 7, 0x200, 0x491),
        new(1, 0x077, 0x078, 7, 0x300, 0x490), new(3, 0x079, 0x07A, 7, 0x800, 0x492),
        new(4, 0x07B, 0x07C, 7, 0x900, 0x493), new(5, 0x07D, 0x07E, 7, 0xA00, 0x494),
        new(6, 0x4A0, 0x49E, 6, 0xB00, 0x495), new(7, 0x027, SourceRegister: 0x621),
        new(17, 0x672, SourceRegister: 0xC27), new(18, 0x674, SourceRegister: 0xC28, Alternate: 0x400),
        new(19, 0x676, SourceRegister: 0xC29, Alternate: 0x401), new(20, 0x678, SourceRegister: 0xC2A, Alternate: 0x402),
        new(21, 0x67A, SourceRegister: 0xC2B, Alternate: 0x404), new(22, 0x405), new(23, 0x406),
        new(24, 0x407), new(25, 0x408), new(8, 0x150, 0x151, 7, 0x622),
        new(9, 0x670, SourceRegister: 0xC26), new(26, 0x419), new(27, 0x41A),
        new(28, 0x4F4), new(29, 0x4F5), new(31, 0), new(32, 0), new(33, 0)
    ];

    private static TempMap[] DsTemperatureMap() =>
    [
        new(2, 0x073, 0x074, 7, 0x100, 0x491), new(1, 0x075, 0x076, 7, 0x200, 0x490),
        new(3, 0x077, 0x078, 7, 0x300, 0x492), new(4, 0x079, 0x07A, 7, 0x800, 0x493),
        new(5, 0x07B, 0x07C, 7, 0x900, 0x494), new(6, 0x07D, 0x07E, 7, 0xA00, 0x495),
        new(7, 0x027, 0, 4, 0xC16, 0x496), new(34, 0x449, 0, 4, 0x100, 0x4A2),
        new(8, 0x150, 0x151, 7, 0x622), new(16, 0x720), new(31, 0)
    ];

    private static TempMap[] Nct5585TemperatureMap() =>
    [
        new(16, 0x720, SourceRegister: 0x100), new(2, 0x075, 0x076, 7, 0, 0x073),
        new(4, 0x07B, 0x07C, 7, 0x900, 0x493), new(6, 0x4A0, 0x49E, 6, 0xB00, 0x495)
    ];

    private void Read6701Temperatures(double?[] output)
    {
        TempMap[] map =
        [
            new(16, 0x073, SourceRegister: 0x100), new(2, 0x491), new(1, 0x490),
            new(3, 0x492), new(4, 0x493), new(5, 0x494), new(6, 0x495),
            new(7, 0x027, SourceRegister: 0x621), new(17, 0x672, SourceRegister: 0xC27),
            new(18, 0x674, SourceRegister: 0xC28, Alternate: 0x400),
            new(19, 0x676, SourceRegister: 0xC29, Alternate: 0x401),
            new(20, 0x678, SourceRegister: 0xC2A, Alternate: 0x402),
            new(21, 0x67A, SourceRegister: 0xC2B, Alternate: 0x404),
            new(22, 0x405), new(23, 0x406), new(24, 0x407), new(25, 0x408),
            new(8, 0x150, SourceRegister: 0x622), new(9, 0x670, SourceRegister: 0xC26),
            new(26, 0x419), new(27, 0x41A), new(28, 0x4F4), new(29, 0x4F5),
            new(31, 0), new(32, 0x07B, SourceRegister: 0x900), new(33, 0),
            new(-1, 0x409), new(-1, 0x4A2)
        ];
        ulong seen = 0;
        for (int i = 0; i < output.Length && i < map.Length; i++)
        {
            var m = map[i];
            if (m.Register == 0) continue;
            int source = m.SourceRegister == 0 ? m.Source : Read(m.SourceRegister);
            if (m.Source < 0)
            {
                output[i] = Decode(Read(m.Register));
                continue;
            }
            if (!map.Any(x => x.Source == source) || source >= 64 || (seen & (1UL << source)) != 0) continue;
            var value = Decode(Read(m.Register));
            if (!value.HasValue) continue;
            seen |= 1UL << source;
            for (int j = 0; j < output.Length && j < map.Length; j++)
                if (map[j].Source == source) output[j] = value;
        }
        for (int i = 0; i < output.Length && i < map.Length; i++)
        {
            var m = map[i];
            if (m.Alternate == 0 || m.Source < 0 || (seen & (1UL << m.Source)) != 0) continue;
            double value = (sbyte)Read(m.Alternate);
            if (value is > 0 and <= 125) output[i] = value;
        }

        static double? Decode(byte raw) => raw is 0x00 or 0xA0 or (>= 0x7E and <= 0x80) ? null : (sbyte)raw;
    }

    private static TempMap[] NewTemperatureMap(bool sensor)
    {
        TempMap[] standard =
        [
        new(16, 0x073, 0x074, 7, 0x100), new(2, 0x075, 0x076, 7, 0x200, 0x491),
        new(1, 0x077, 0x078, 7, 0x300, 0x490), new(3, 0x079, 0x07A, 7, 0x800, 0x492),
        new(4, 0x07B, 0x07C, 7, 0x900, 0x493), new(5, 0x07D, 0x07E, 7, 0xA00, 0x494),
        new(6, 0x4A0, 0x49E, 6, 0xB00, 0x495), new(7, 0x027, SourceRegister: 0x621),
        new(8, 0x150, 0x151, 7, 0x622), new(9, 0x670, SourceRegister: 0xC26),
        new(17, 0x672, SourceRegister: 0xC27), new(18, 0x674, SourceRegister: 0xC28, Alternate: 0x400),
        new(19, 0x676, SourceRegister: 0xC29, Alternate: 0x401), new(20, 0x678, SourceRegister: 0xC2A, Alternate: 0x402),
        new(21, 0x67A, SourceRegister: 0xC2B, Alternate: 0x404), new(22, 0x405), new(23, 0x406),
        new(24, 0x407), new(25, 0x408), new(26, 0x419), new(27, 0x41A),
        new(28, 0x4F4), new(29, 0x4F5), new(31, 0), new(32, 0), new(33, 0)
        ];
        if (!sensor) return standard;
        var withSensor = standard.ToList();
        withSensor.Insert(8, new(10, 0x4A2, 0x4A1, 7, 0xC00, 0x496));
        return withSensor.ToArray();
    }

    private byte Read(ushort address)
    {
        ushort port = device.BasePort;
        if (!device.Chip.Ec)
        {
            bus.WritePort((ushort)(port + 5), 0x4E);
            bus.WritePort((ushort)(port + 6), (byte)(address >> 8));
            bus.WritePort((ushort)(port + 5), (byte)address);
            return bus.ReadPort((ushort)(port + 6));
        }

        // У EC запись только выбирает страницу и адрес; значение датчика не меняется.
        byte access = bus.ReadPort((ushort)(port + 4));
        if (access != 0xFF)
        {
            var timer = System.Diagnostics.Stopwatch.StartNew();
            while (access != 0xFF && timer.ElapsedMilliseconds < 10)
            {
                Thread.Sleep(1);
                access = bus.ReadPort((ushort)(port + 4));
            }
            if (access != 0xFF) throw new IOException("Nuvoton EC page is busy");
        }
        bus.WritePort((ushort)(port + 4), (byte)(address >> 8));
        try
        {
            bus.WritePort((ushort)(port + 5), (byte)address);
            return bus.ReadPort((ushort)(port + 6));
        }
        finally { bus.WritePort((ushort)(port + 4), 0xFF); }
    }
}
