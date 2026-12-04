using SystemMonitor.Hardware.Native.Pawn;
using SystemMonitor.Hardware.Native.Pawn.SuperIo;
using Xunit;

namespace SystemMonitor.Tests;

public sealed class PawnSuperIoTests
{
    private sealed class FakeBus(byte id, byte revision, ushort address, bool ec = false) : ISuperIoBus
    {
        private readonly Dictionary<ushort, byte> _runtime = [];
        private byte _bank;
        private byte _register;
        private byte _page = 0xFF;
        private byte _index;
        private bool _bankNext;
        public bool FailReading { get; set; }
        public bool FailConfig { get; set; }
        public int Slot { get; private set; } = -1;
        public int RuntimeWrites { get; private set; }
        public bool IoLocked { get; set; }
        public List<(byte Register, byte Value)> ConfigWrites { get; } = [];
        public List<(ushort Port, byte Value)> ConfigPortWrites { get; } = [];
        public void Set(ushort register, byte value) => _runtime[register] = value;
        public void SelectSlot(int slot) => Slot = slot;
        public void FindBars() { }
        public byte ReadPort(ushort port)
        {
            if (FailReading) throw new IOException("fake I/O failure");
            if (ec && port == address + 4) return _page;
            if (port == address + 6 && IoLocked) return 0;
            if (port == address + 6) return _runtime.GetValueOrDefault(ec ? (ushort)((_page << 8) | _index) : (ushort)((_bank << 8) | _register));
            return 0;
        }
        public void WritePort(ushort port, byte value)
        {
            if (port is 0x2E or 0x4E) { ConfigPortWrites.Add((port, value)); return; }
            if (port == address + 4 && ec) { _page = value; return; }
            if (port == address + 5)
            {
                if (ec) _index = value;
                else if (value == 0x4E) _bankNext = true;
                else _register = value;
                return;
            }
            if (port == address + 6 && !ec && _bankNext) { _bank = value; _bankNext = false; return; }
            if (port == address + 6) RuntimeWrites++;
        }
        public byte ReadRegister(byte register) => FailConfig ? throw new IOException("fake config failure") :
            register switch { 0x20 => id, 0x21 => revision, 0x28 => (byte)(IoLocked ? 0x10 : 0), _ => (byte)0 };
        public ushort ReadWord(byte register) => FailConfig ? throw new IOException("fake config failure") :
            register == 0x60 ? address : (ushort)0;
        public void WriteRegister(byte register, byte value)
        {
            if (register == 0x28) { ConfigWrites.Add((register, value)); if ((value & 0x10) == 0) IoLocked = false; return; }
            Assert.Equal((byte)0x07, register);
            Assert.Equal((byte)0x0B, value);
        }
        public void Dispose() { }
    }

    [Theory]
    [InlineData(0xC4, 0x50, "nct610xd")]
    [InlineData(0xB4, 0x71, "nct6771f")]
    [InlineData(0xC9, 0x13, "nct6792da")]
    [InlineData(0xD4, 0x2A, "nct6796dr")]
    [InlineData(0xD4, 0x40, "nct6686d")]
    [InlineData(0xD8, 0x02, "nct6799d")]
    [InlineData(0xD5, 0x92, "nct6687d")]
    [InlineData(0xD8, 0x06, "nct6701d")]
    public void IdentifiesSupportedIds(int id, int revision, string expected) =>
        Assert.Equal(expected, NuvotonChip.Identify((byte)id, (byte)revision)?.Id);

    [Fact]
    public void MissingChipDoesNotOpen()
    {
        using var module = new SuperIoModule(() => new FakeBus(0xFF, 0xFF, 0x290), Board);
        Assert.False(module.TryOpen());
        Assert.Empty(module.Snapshot());
    }

    [Fact]
    public void ConfigurationReadErrorDoesNotOpen()
    {
        var bus = new FakeBus(0xD4, 0x40, 0xA00, true) { FailConfig = true };
        using var module = new SuperIoModule(() => bus, Board);
        Assert.False(module.TryOpen());
        Assert.Empty(module.Snapshot());
    }

    [Fact]
    public void DecodesEcHalfDegreesVoltagesRpmAndReadOnlyDuty()
    {
        var bus = new FakeBus(0xD4, 0x40, 0xA00, true);
        bus.Set(0x120, 0x64); bus.Set(0x121, 0xA0);
        bus.Set(0x100, 50); bus.Set(0x101, 0x80);
        bus.Set(0x140, 0x09); bus.Set(0x141, 0xC4);
        bus.Set(0x160, 0x80);
        var chip = NuvotonChip.Identify(0xD4, 0x40)!;
        var reader = new NuvotonReader(bus, new SuperIoDevice(0, 0xA00, chip));
        reader.Update();
        Assert.Equal(19.32, reader.Voltages[0]!.Value, 2);
        Assert.Equal(50.5, reader.Temperatures[0]);
        Assert.Equal(2500, reader.Fans[0]);
        Assert.Equal(50, reader.Controls[0]);
        Assert.Equal(0, bus.RuntimeWrites);
    }

    [Fact]
    public void DecodesBankedVoltageCounterAndDuty()
    {
        var bus = new FakeBus(0xD4, 0x2A, 0x290);
        bus.Set(0x480, 100); bus.Set(0x4B0, 0x1F); bus.Set(0x4B1, 0);
        bus.Set(0x001, 128);
        var chip = NuvotonChip.Identify(0xD4, 0x2A)!;
        var reader = new NuvotonReader(bus, new SuperIoDevice(0, 0x290, chip));
        reader.Update();
        Assert.Equal(0.8, reader.Voltages[0]!.Value, 3);
        Assert.Equal(1_350_000.0 / 992, reader.Fans[0]!.Value, 3);
        Assert.Equal(128 / 2.55, reader.Controls[0]!.Value, 3);
        Assert.Equal(0, bus.RuntimeWrites);
    }

    [Fact]
    public void BoardSpecificVariantsUseIdentificationRules()
    {
        Assert.Equal("nct6796ds", NuvotonChip.Identify(0xD8, 0x02,
            new BoardIdentity("ASRock", "B650M-HDV/M.2", "", ""))?.Id);
        Assert.Equal("nct5585d", NuvotonChip.Identify(0xD4, 0x2A,
            new BoardIdentity("ASRock", "X870E Nova WiFi", "", ""))?.Id);
        Assert.Equal("nct6687dr", NuvotonChip.Identify(0xD5, 0x92,
            new BoardIdentity("MSI", "MAG X870 TOMAHAWK WIFI", "", ""))?.Id);
    }

    [Fact]
    public void AsrockProductAliasesAndSmallSupermicroLayoutResolve()
    {
        var d = NuvotonChip.Identify(0xD4, 0x2A)!;
        var asrock = SuperIoLayout.For(d, new BoardIdentity("ASRock", "Z690 Steel Legend WiFi 6E", "", ""));
        Assert.Contains(asrock.Voltages, v => v.Name == "+12V");
        Assert.Contains(asrock.Fans, f => f.Name.Contains("Chassis", StringComparison.Ordinal));
        var small = SuperIoLayout.For(NuvotonChip.Identify(0xC4, 0x50)!,
            new BoardIdentity("Supermicro", "X11SWN-E", "", ""));
        Assert.Equal("System", small.Temperatures[0].Name);
        Assert.Equal("Fan #1", Assert.Single(small.Controls).Name);
    }

    [Fact]
    public void FailedReadingKeepsPreviousSnapshot()
    {
        var first = new FakeBus(0xD4, 0x40, 0xA00, true);
        int next = 0;
        using var module = new SuperIoModule(() => next++ == 0 ? first : null, Board);
        Assert.True(module.TryOpen());
        module.Update();
        var before = module.Snapshot()[0];
        first.FailReading = true;
        Assert.Throws<IOException>(module.Update);
        Assert.Same(before, module.Snapshot()[0]);
        Assert.Equal(0, first.RuntimeWrites);
    }

    [Fact]
    public void AsrockZ690TaichiMatchesGoldenNamesIdentifiersAndOrder()
    {
        var ec = new FakeBus(0xD4, 0x40, 0xA00, true);
        var sio = new FakeBus(0xD4, 0x2A, 0x290);
        for (int i = 0; i < 16; i++) if (i != 9) sio.Set((ushort)(0x480 + i), 0x60);
        sio.Set(0x05D, 1);
        sio.Set(0x804F, 0x5C); sio.Set(0x004F, 0xA3);
        foreach (ushort reg in new ushort[] { 0x4B0, 0x4B2, 0x4B4, 0x4B6, 0x4B8, 0x4BA, 0x4CC })
        {
            sio.Set(reg, 0xFF); sio.Set((ushort)(reg + 1), 0xFF);
        }
        sio.Set(0x200, 2); sio.Set(0x300, 1); sio.Set(0x800, 3);
        sio.Set(0x900, 4); sio.Set(0xA00, 5); sio.Set(0xB00, 6);
        int next = 0;
        using var module = new SuperIoModule(() => next++ == 0 ? ec : sio, Board);
        Assert.True(module.TryOpen());
        module.Update();
        var board = Assert.Single(module.Snapshot());
        Assert.Equal("motherboard", board.Type);
        Assert.Equal("ASRock Z690 Taichi", board.Name);
        Assert.Equal(new[] { "Nuvoton NCT6686D", "Nuvoton NCT6796D-R" }, board.SubHardware.Select(h => h.Name));
        Assert.All(board.SubHardware, h => Assert.Equal("superio", h.Type));
        string[] actual = board.SubHardware.SelectMany(h => h.Sensors)
            .Select(s => $"{s.Identifier}\t{s.Type}\t{s.Name}").ToArray();
        var golden = File.ReadAllLines(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../Fixtures/golden-superio.tsv")))
            .Select(line => string.Join('\t', line.Split('\t').Take(3))).ToArray();
        Assert.Equal(golden, actual);
        Assert.Equal(0, ec.RuntimeWrites);
        Assert.Equal(0, sio.RuntimeWrites);
    }

    [Fact]
    public void AsrockDefaultBranchDoublesVcoreOnlyForNuvotonDChips()
    {
        // сверено вживую с LHM на Z690 Taichi: регистр 0x480 = 1,8 В, LHM показывает 3,6 В
        // (ASRock-ветка по умолчанию: Vcore Ri=10, Rf=10); у других производителей множителя нет
        var chip = NuvotonChip.Identify(0xD4, 0x2A)!;
        var asrock = SuperIoLayout.For(chip, Board).Voltages.First(v => v.Name == "Vcore");
        Assert.Equal((10d, 10d), (asrock.Ri, asrock.Rf));
        var other = SuperIoLayout.For(chip, new BoardIdentity("Acme", "X1", "", "")).Voltages.First(v => v.Name == "Vcore");
        Assert.Equal((0d, 1d), (other.Ri, other.Rf));
    }

    [Fact]
    public void Vcore1p8VoltsReadsAs3p6OnAsrockLikeLhm()
    {
        var ec = new FakeBus(0xD4, 0x40, 0xA00, true);
        var sio = new FakeBus(0xD4, 0x2A, 0x290);
        sio.Set(0x480, 225); // 225 * 0.008 = 1.8 В
        sio.Set(0x05D, 1);
        sio.Set(0x804F, 0x5C); sio.Set(0x004F, 0xA3);
        int next = 0;
        using var module = new SuperIoModule(() => next++ == 0 ? ec : sio, Board);
        Assert.True(module.TryOpen());
        module.Update();
        var vcore = module.Snapshot()[0].SubHardware[1].Sensors.First(s => s.Identifier == "/lpc/nct6796dr/0/voltage/0");
        Assert.Equal(3.6, vcore.Value!.Value, 3);
    }

    [Fact]
    public void LockedIoSpaceIsReleasedBeforeReadingLikeLhm()
    {
        // BIOS закрыл доступ (бит 4 регистра 0x28): без снятия блокировки значения не читаются
        var ec = new FakeBus(0xD4, 0x40, 0xA00, true);
        var sio = new FakeBus(0xD4, 0x2A, 0x290) { IoLocked = true };
        sio.Set(0x480, 225); sio.Set(0x05D, 1);
        sio.Set(0x804F, 0x5C); sio.Set(0x004F, 0xA3);
        int next = 0;
        using var module = new SuperIoModule(() => next++ == 0 ? ec : sio, Board);
        Assert.True(module.TryOpen());
        module.Update();

        Assert.Equal(new[] { ((byte)0x28, (byte)0x00) }, sio.ConfigWrites);
        // вход в режим конфигурации (дважды 0x87) и выход (0xAA) — для каждого обращения к конфигурации
        Assert.Equal(new[] { (ushort)0x4E, (ushort)0x4E, (ushort)0x4E }, sio.ConfigPortWrites.TakeLast(3).Select(w => w.Port));
        Assert.Equal((byte)0xAA, sio.ConfigPortWrites[^1].Value);
        var vcore = module.Snapshot()[0].SubHardware[1].Sensors.First(s => s.Identifier == "/lpc/nct6796dr/0/voltage/0");
        Assert.Equal(3.6, vcore.Value!.Value, 3);
    }

    [Fact]
    public void UnlockedChipIsNotTouchedAtRuntime()
    {
        var ec = new FakeBus(0xD4, 0x40, 0xA00, true);
        var sio = new FakeBus(0xD4, 0x2A, 0x290);
        sio.Set(0x804F, 0x5C); sio.Set(0x004F, 0xA3); sio.Set(0x05D, 1);
        int next = 0;
        using var module = new SuperIoModule(() => next++ == 0 ? ec : sio, Board);
        Assert.True(module.TryOpen());
        var portWritesAfterOpen = sio.ConfigPortWrites.Count;
        module.Update();
        module.Update();
        Assert.Empty(sio.ConfigWrites);
        Assert.Equal(portWritesAfterOpen, sio.ConfigPortWrites.Count);
    }

    private static readonly BoardIdentity Board = new("ASRock", "Z690 Taichi", "ASRock", "Z690 Taichi");
}
