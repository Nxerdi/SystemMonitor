using SystemMonitor.Hardware.Native.Pawn;
using SystemMonitor.Hardware.Native.Pawn.SuperIo;
using Xunit;

namespace SystemMonitor.Tests;

public sealed class PawnSuperIoIteTests
{
    private sealed class FakeBus(ushort id, ushort address = 0x290, byte version = 8) : ISuperIoBus
    {
        private readonly Dictionary<byte, byte> _registers = new() { [0x58] = 0x90, [0x00] = 0x10, [0x0C] = 0xFF };
        private byte _index;
        public int Slot { get; private set; }
        public int RuntimeDataWrites { get; private set; }
        public bool WrongReadback { get; set; }
        public List<(ushort Port, byte Value)> Writes { get; } = [];
        public void Set(byte register, byte value) => _registers[register] = value;
        public void SelectSlot(int slot) => Slot = slot;
        public void FindBars() { }
        public byte ReadPort(ushort port) => port == address + 5 ? WrongReadback ? (byte)0 : _index :
            port == address + 6 ? _registers.GetValueOrDefault(_index) : (byte)0;
        public void WritePort(ushort port, byte value)
        {
            Writes.Add((port, value));
            if (port == address + 5) _index = value;
            else if (port == address + 6) { RuntimeDataWrites++; _registers[_index] = value; }
        }
        public byte ReadRegister(byte register) => register switch
        {
            0x20 => (byte)(id >> 8), 0x21 => (byte)id, 0x22 => version, _ => 0
        };
        public ushort ReadWord(byte register) => register switch
        {
            0x20 => id, 0x60 => address, 0x62 => 0x300, _ => 0
        };
        public void WriteRegister(byte register, byte value) => Assert.Equal((byte)0x07, register);
        public void Dispose() { }
    }

    private static readonly ushort[] ChipIds = [0x8613, 0x8620, 0x8625, 0x8628, 0x8631, 0x8638, 0x8655,
        0x8665, 0x8686, 0x8688, 0x8689, 0x8696, 0x8705, 0x8712, 0x8716, 0x8718, 0x8720, 0x8721,
        0x8726, 0x8728, 0x8771, 0x8772, 0x8790, 0x8733, 0x8695];

    [Fact]
    public void EveryLhmIteIdIsIdentifiedAndDetected()
    {
        Assert.Equal(25, ChipIds.Length);
        foreach (ushort id in ChipIds)
        {
            var chip = Assert.IsType<IteChip>(IteChip.Identify(id));
            Assert.StartsWith("ITE IT", chip.Name);
            var bus = new FakeBus(id);
            var device = Assert.IsType<IteDevice>(IteDetector.Detect(bus, 0));
            Assert.Equal(chip, device.Chip);
            Assert.Equal(0x290, device.BasePort);
            Assert.Equal(new byte[] { 0x87, 0x01, 0x55, 0x55 }, bus.Writes
                .Where(w => w.Port == 0x2E).TakeLast(5).Take(4).Select(w => w.Value));
        }
        Assert.Null(IteChip.Identify(0x8883));
    }

    [Theory]
    [InlineData(0x8705, 2, 0.016, 1350000.0 / (100 * 2))]
    [InlineData(0x8628, 8, 0.012, 1350000.0 / (0x164 * 2))]
    [InlineData(0x8688, 8, 0.012, 1350000.0 / (0x164 * 2))]
    [InlineData(0x8695, 8, 0.011, 1350000.0 / (0x164 * 2))]
    public void DecodesGenerationSpecificVoltageTemperatureFanAndDuty(ushort id, byte version, double gain, double rpm)
    {
        var bus = new FakeBus(id, version: version) { WrongReadback = id == 0x8688 };
        bus.Set(0x20, 100); bus.Set(0x29, 42);
        bus.Set(0x0D, id == 0x8705 ? (byte)100 : (byte)0x64);
        bus.Set(0x18, 0x01); bus.Set(0x0B, 0x01);
        bus.Set(0x15, 0x40); bus.Set(0x63, 0x80);
        var device = new IteDevice(0, 0x290, version, IteChip.Identify(id)!);
        var reader = new IteReader(bus, device);
        reader.Update();
        Assert.Equal(100 * gain, reader.Voltages[0]!.Value, 4);
        Assert.Equal(42, reader.Temperatures[0]);
        Assert.Equal(rpm, reader.Fans[0]!.Value, 1);
        Assert.Equal(50, reader.Controls[0]);
        Assert.Equal(0, bus.RuntimeDataWrites);
    }

    [Fact]
    public void InvalidAndAutomaticValuesStayUnavailable()
    {
        var bus = new FakeBus(0x8628);
        bus.Set(0x20, 0); bus.Set(0x29, 0x7F); bus.Set(0x0D, 0x3F); bus.Set(0x18, 0);
        bus.Set(0x15, 0x80);
        var reader = new IteReader(bus, new IteDevice(0, 0x290, 8, IteChip.Identify(0x8628)!));
        reader.Update();
        Assert.Null(reader.Voltages[0]);
        Assert.Null(reader.Temperatures[0]);
        Assert.Null(reader.Fans[0]);
        Assert.Null(reader.Controls[0]);
        bus.Set(0x0D, 0xFF); bus.Set(0x18, 0xFF);
        reader.Update();
        Assert.Equal(0, reader.Fans[0]);
    }

    [Fact]
    public void InvalidVendorExposesNoChannelsAndDoesNotSelectBank()
    {
        var bus = new FakeBus(0x8665);
        bus.Set(0x58, 0xFF);
        var reader = new IteReader(bus, new IteDevice(0, 0x290, 8, IteChip.Identify(0x8665)!));
        reader.Update();
        Assert.Empty(reader.Voltages);
        Assert.Empty(reader.Fans);
        Assert.Equal(0, bus.RuntimeDataWrites);
    }

    [Fact]
    public void SecondaryIteUsesExistingConfigurationState()
    {
        var bus = new FakeBus(0x8695);
        Assert.NotNull(IteDetector.Detect(bus, 1));
        Assert.Equal(1, bus.Slot);
        Assert.DoesNotContain(bus.Writes, w => w.Port is 0x4E or 0x4F);
    }

    private static SuperIoLayout Layout(ushort id, string maker, string product) =>
        SuperIoLayout.For(IteChip.Identify(id)!, new BoardIdentity(maker, product, maker, product));
    private static string[] V(SuperIoLayout l) => l.Voltages.Select(x => FormattableString.Invariant($"{x.Name}|{x.Index}|{Math.Round(x.Ri, 3)}|{Math.Round(x.Rf, 3)}")).ToArray();
    private static string[] T(SuperIoLayout l) => l.Temperatures.Select(x => $"{x.Name}|{x.Index}").ToArray();
    private static string[] F(SuperIoLayout l) => l.Fans.Select(x => $"{x.Name}|{x.Index}").ToArray();

    [Fact]
    public void GigabyteBoardsFollowLhmChannelTables()
    {
        var ep45 = Layout(0x8718, "Gigabyte", "EP45-DS3R");
        Assert.Contains("+12V|7|24.3|8.2", V(ep45));
        Assert.Equal(new[] { "System|0", "CPU|1" }, T(ep45));
        Assert.Equal(new[] { "CPU Fan|0", "System Fan #2|1", "Power Fan|2", "System Fan #1|3" }, F(ep45));

        var p55 = Layout(0x8720, "Gigabyte", "P55-UD4");
        Assert.Contains("+12V|5|24.3|8.2", V(p55));
        Assert.Equal(new[] { "System|0", "CPU|2" }, T(p55));
        Assert.Equal(new[] { "CPU Fan|0", "System Fan #2|1", "Power Fan|2", "System Fan #1|3" }, F(p55));

        var b75 = Layout(0x8728, "Gigabyte", "B75M-D3H");
        Assert.Contains("+12V|2|10|2", V(b75));
        Assert.Equal(new[] { "System|0", "CPU|2" }, T(b75));
        Assert.Equal(new[] { "CPU Fan|0", "System Fan|1" }, F(b75));

        var x570 = Layout(0x8688, "Gigabyte", "X570 AORUS MASTER");
        Assert.Contains("+12V|2|10|2", V(x570));
        Assert.Contains("CPU|2", T(x570));
        Assert.Contains("CPU Fan|0", F(x570));

        var z690 = Layout(0x8695, "Gigabyte", "Z690 AORUS MASTER");
        Assert.Contains("Chipset +0.82V|2|0|1", V(z690));
        Assert.Equal(new[] { "PCIe x4|0", "External #2|1", "System #2|2" }, T(z690));
        Assert.Equal(new[] { "System Fan #5 / Pump|0", "System Fan #6 / Pump|1", "System Fan #4|2" }, F(z690));
    }

    [Fact]
    public void AsusAsrockAndMsiUseTheirLhmBranches()
    {
        var m2n = Layout(0x8720, "ASUSTeK COMPUTER INC.", "M2N-SLI Deluxe");
        Assert.Contains("+12V|4|30|10", V(m2n));
        Assert.Equal(new[] { "CPU|0", "Motherboard|1" }, T(m2n));
        Assert.Equal(new[] { "CPU Fan|0", "Chassis Fan #1|1", "Power Fan|2" }, F(m2n));

        var prime = Layout(0x8665, "ASUS", "PRIME X370-PRO");
        Assert.Contains("+12V|2|5|1", V(prime));
        Assert.Contains("VRM|2", T(prime));
        Assert.Contains("AIO Pump|3", F(prime));

        var asrock = Layout(0x8720, "ASRock", "P55 Deluxe");
        Assert.Contains("+12V|4|30|10", V(asrock));
        Assert.Equal(new[] { "CPU|0", "Motherboard|1" }, T(asrock));
        Assert.Equal(new[] { "CPU Fan|0", "Chassis Fan #1|1" }, F(asrock));

        // В LHM нет веток MSI для ITE: обе платы получают общую конфигурацию B.
        foreach (string model in new[] { "MSI 970 GAMING", "MSI Z77A-G43" })
        {
            var msi = Layout(0x8628, "MSI", model);
            Assert.Equal("Voltage #1|0|0|1", V(msi)[0]);
            Assert.Equal("+3V Standby|7|10|10", V(msi)[7]);
            Assert.Equal("Temperature #1|0", T(msi)[0]);
            Assert.Equal("Fan #1|0", F(msi)[0]);
        }
    }

    [Fact]
    public void IteAndNuvotonOnDifferentSlotsProduceSeparateNodes()
    {
        var ite = new FakeBus(0x8686);
        var nuvoton = new FakeBus(0xD42A);
        int next = 0;
        using var module = new SuperIoModule(() => next++ == 0 ? ite : nuvoton,
            new BoardIdentity("Gigabyte", "AX370-Gaming K7", "", ""));
        Assert.True(module.TryOpen());
        var nodes = Assert.Single(module.Snapshot()).SubHardware;
        Assert.Equal(new[] { "ITE IT8686E", "Nuvoton NCT6796D-R" }, nodes.Select(n => n.Name));
        Assert.Equal(new[] { "/lpc/it8686e/0", "/lpc/nct6796dr/0" }, nodes.Select(n => n.Identifier));
    }
}
