using SystemMonitor.Hardware.Native.Pawn;
using SystemMonitor.Hardware.Native.Pawn.SuperIo;
using Xunit;

namespace SystemMonitor.Tests;

public sealed class PawnSuperIoWinbondFintekTests
{
    private sealed class FakeBus(params (byte Id, byte Revision)[] chips) : ISuperIoBus
    {
        private readonly Dictionary<(int Slot, int Bank, int Register), byte> _runtime = [];
        private byte _bank, _register;
        private bool _bankNext;
        public int Slot { get; private set; }
        public int RuntimeWrites { get; private set; }
        public byte LastLdn { get; private set; }
        public void Set(int bank, int register, byte value, int slot = 0) => _runtime[(slot, bank, register)] = value;
        public void Vendor(int slot = 0) { Set(0x80, 0x4F, 0x5C, slot); Set(0, 0x4F, 0xA3, slot); }
        public void SelectSlot(int slot) => Slot = slot;
        public void FindBars() { }
        public byte ReadPort(ushort port) => port == 0x296 ? _runtime.GetValueOrDefault((Slot, _bank, _register)) : (byte)0;
        public void WritePort(ushort port, byte value)
        {
            if (port == 0x295) { if (value == 0x4E) _bankNext = true; else _register = value; }
            else if (port == 0x296)
            {
                if (_bankNext) { _bank = value; _bankNext = false; }
                else RuntimeWrites++;
            }
        }
        public byte ReadRegister(byte register) => register switch
        {
            0x20 => chips[Slot].Id, 0x21 => chips[Slot].Revision, _ => 0
        };
        public ushort ReadWord(byte register) => register switch
        {
            0x60 => 0x290, 0x23 => 0x1934, _ => 0
        };
        public void WriteRegister(byte register, byte value)
        {
            Assert.Equal((byte)0x07, register);
            LastLdn = value;
        }
        public void Dispose() { }
    }

    [Theory]
    [InlineData(0xA0, 0x20, "w83627dhg")]
    [InlineData(0xB0, 0x70, "w83627dhgp")]
    [InlineData(0x88, 0x50, "w83627ehf")]
    [InlineData(0x52, 0x17, "w83627hf")]
    [InlineData(0x82, 0x80, "w83627thf")]
    [InlineData(0xA5, 0x10, "w83667hg")]
    [InlineData(0xB3, 0x50, "w83667hgb")]
    [InlineData(0x85, 0x41, "w83687thf")]
    public void DetectsEveryWinbond(int id, int revision, string expected)
    {
        var bus = new FakeBus(((byte)id, (byte)revision));
        var (winbond, fintek) = WinbondFintekDetector.Detect(bus, 0);
        Assert.Equal(expected, winbond?.Chip.Id);
        Assert.Null(fintek);
        Assert.Equal(0x0B, bus.LastLdn);
    }

    [Theory]
    [InlineData(0x09, 0x01, "f71808e")]
    [InlineData(0x05, 0x07, "f71858")]
    [InlineData(0x06, 0x01, "f71862")]
    [InlineData(0x08, 0x14, "f71869")]
    [InlineData(0x10, 0x07, "f71869a")]
    [InlineData(0x05, 0x41, "f71882")]
    [InlineData(0x10, 0x05, "f71889ad")]
    [InlineData(0x09, 0x09, "f71889ed")]
    [InlineData(0x07, 0x23, "f71889f")]
    public void DetectsEveryFintek(int id, int revision, string expected)
    {
        var bus = new FakeBus(((byte)id, (byte)revision));
        var (winbond, fintek) = WinbondFintekDetector.Detect(bus, 0);
        Assert.Null(winbond);
        Assert.Equal(expected, fintek?.Chip.Id);
        Assert.Equal(expected == "f71858" ? 0x02 : 0x04, bus.LastLdn);
    }

    [Fact]
    public void NuvotonIdRemainsNuvoton()
    {
        Assert.Null(WinbondChip.Identify(0xD4, 0x23));
        Assert.Null(FintekChip.Identify(0xD4, 0x23));
        Assert.Equal("nct6796d", NuvotonChip.Identify(0xD4, 0x23)?.Id);
    }

    [Theory]
    [InlineData(0x52, 0x17, 1.178, 37.5)] // W83627HF, VRM9: 0.00488*100+0.69 (формула W836XX.cs LHM)
    [InlineData(0xA0, 0x20, 0.8, 37.5)]
    [InlineData(0xA5, 0x10, 0.8, 37.5)]
    public void WinbondReadsGenerationSpecificValues(int id, int revision, double volts, double temperature)
    {
        var bus = new FakeBus(((byte)id, (byte)revision));
        bus.Vendor(); bus.Set(0, 0x20, 100); bus.Set(0, 0x18, 1);
        bus.Set(1, 0x50, 37); bus.Set(1, 0x51, 0x80);
        bus.Set(0, 0x28, 100); bus.Set(0, 0x01, 128); bus.Set(0, 0x5A, 128);
        var chip = WinbondChip.Identify((byte)id, (byte)revision)!;
        var reader = new WinbondReader(bus, new WinbondDevice(0, 0x290, (byte)revision, chip));
        reader.Update();
        Assert.Equal(volts, reader.Voltages[0]!.Value, 3);
        Assert.Equal(temperature, reader.Temperatures[0]);
        Assert.Equal(13500, reader.Fans[0]);
        Assert.Equal(50, reader.Controls[0]);
        Assert.Equal(0, bus.RuntimeWrites);
    }

    [Theory]
    [InlineData(0x05, 0x07, 16.25)]
    [InlineData(0x05, 0x41, 42)]
    [InlineData(0x10, 0x05, 42)]
    public void FintekReadsGenerationSpecificValues(int id, int revision, double temperature)
    {
        var bus = new FakeBus(((byte)id, (byte)revision));
        bus.Set(0, 0x20, 100); bus.Set(0, 0x70, 16); bus.Set(0, 0x71, 0x40);
        bus.Set(0, 0x72, 42); bus.Set(0, 0xA0, 0x01); bus.Set(0, 0xA1, 0xF4);
        bus.Set(0, 0xA3, 128);
        var chip = FintekChip.Identify((byte)id, (byte)revision)!;
        var reader = new FintekReader(bus, new FintekDevice(0, 0x290, chip));
        reader.Update();
        Assert.Equal(0.8, reader.Voltages[0]!.Value, 3);
        Assert.Equal(temperature, reader.Temperatures[0]);
        Assert.Equal(3000, reader.Fans[0]);
        if (reader.Controls.Length > 0) Assert.Equal(128 * 100.0f / 255, reader.Controls[0]!.Value, 3);
        Assert.Equal(0, bus.RuntimeWrites);
    }

    [Fact]
    public void InvalidValuesAreUnavailable()
    {
        var w = new FakeBus((0xA0, 0x20)); w.Vendor();
        w.Set(0, 0x49, 0x07); w.Set(0, 0x28, 0);
        var wr = new WinbondReader(w, new WinbondDevice(0, 0x290, 0x20, WinbondChip.Identify(0xA0, 0x20)!));
        wr.Update();
        Assert.Null(wr.Voltages[0]); Assert.Null(wr.Temperatures[0]); Assert.Null(wr.Fans[0]);
        var f = new FakeBus((0x05, 0x07)); f.Set(0, 0x70, 0xBB);
        var fr = new FintekReader(f, new FintekDevice(0, 0x290, FintekChip.Identify(0x05, 0x07)!));
        fr.Update();
        Assert.Null(fr.Temperatures[0]); Assert.Null(fr.Fans[0]);
    }

    private static BoardIdentity Board(string maker, string product) => new(maker, product, maker, product);

    [Fact]
    public void WinbondBoardLayoutsMatchLhm()
    {
        var asrock = SuperIoLayout.For(WinbondChip.Identify(0x88, 0x50)!, Board("ASRock", "ASRock AOD790GX/128M"));
        Assert.Contains(asrock.Voltages, x => x.Name == "+12V" && x.Index == 6 && x.Ri == 28 && x.Rf == 5);
        Assert.Equal(new[] { "CPU", "Motherboard" }, asrock.Temperatures.Select(x => x.Name));
        var asrockHg = SuperIoLayout.For(WinbondChip.Identify(0xB0, 0x70)!, Board("ASRock", "880GMH/USB3"));
        Assert.Contains(asrockHg.Voltages, x => x.Name == "+12V" && x.Index == 6 && x.Ri == 56 && x.Rf == 10);
        Assert.Equal("Chassis Fan", asrockHg.Fans[0].Name);
        var asus = SuperIoLayout.For(WinbondChip.Identify(0xA5, 0x10)!, Board("ASUSTeK", "P6T"));
        Assert.Contains(asus.Voltages, x => x.Name == "+12V" && x.Index == 1 && x.Ri == 11.5 && x.Rf == 1.91);
        Assert.Equal("CPU Fan", asus.Fans[1].Name);
    }

    [Fact]
    public void FintekBoardLayoutsMatchLhm()
    {
        var evga = SuperIoLayout.For(FintekChip.Identify(0x05, 0x41)!, Board("EVGA", "132-BL-E758"));
        Assert.Contains(evga.Voltages, x => x.Name == "+12V" && x.Index == 6 && x.Ri == 56 && x.Rf == 6.8);
        Assert.Equal("Chipset Fan", evga.Fans[3].Name);
        var msi = SuperIoLayout.For(FintekChip.Identify(0x10, 0x05)!, Board("MSI", "Z77A-GD55"));
        Assert.Contains(msi.Voltages, x => x.Name == "+12V" && x.Index == 4 && x.Ri == 68 && x.Rf == 6.8);
        Assert.Equal("Probe", msi.Temperatures[1].Name);
        var dfi = SuperIoLayout.For(FintekChip.Identify(0x05, 0x41)!, Board("DFI", "Unknown"));
        Assert.Equal("VCC3V", dfi.Voltages[0].Name);
        Assert.Equal("Fan #4", dfi.Fans[3].Name);
    }

    [Fact]
    public void DifferentFamiliesCoexistOnTwoSlots()
    {
        var bus = new FakeBus((0xA0, 0x20), (0x05, 0x41));
        bus.Vendor(0); bus.Set(0, 0x20, 100, 0); bus.Set(0, 0x20, 100, 1);
        using var module = new SuperIoModule(() => bus, Board("ASRock", "Unknown"));
        Assert.True(module.TryOpen());
        module.Update();
        Assert.Equal(new[] { "/lpc/w83627dhg/0", "/lpc/f71882/0" },
            module.Snapshot()[0].SubHardware.Select(x => x.Identifier));
        Assert.Equal(0, bus.RuntimeWrites);
    }
}
