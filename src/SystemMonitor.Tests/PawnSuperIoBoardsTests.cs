using SystemMonitor.Hardware.Native.Pawn;
using SystemMonitor.Hardware.Native.Pawn.SuperIo;
using Xunit;

namespace SystemMonitor.Tests;

// Ожидаемые значения выписаны вручную из SuperIOHardware.cs LHM (ветки ASUS/MSI в GetNuvotonConfigurationD),
// независимо от скрипта-генератора, которым собраны таблицы.
public class PawnSuperIoBoardsTests
{
    private static string[] V(SuperIoLayout l) => l.Voltages.Select(v => $"{v.Name}|{v.Index}|{v.Ri}|{v.Rf}|{(v.Hidden ? "h" : "")}").ToArray();
    private static string[] T(SuperIoLayout l) => l.Temperatures.Select(t => $"{t.Name}|{t.Index}").ToArray();
    private static string[] F(SuperIoLayout l) => l.Fans.Select(t => $"{t.Name}|{t.Index}").ToArray();
    private static string[] C(SuperIoLayout l) => l.Controls.Select(t => $"{t.Name}|{t.Index}").ToArray();

    private static SuperIoLayout For(byte id, byte rev, string manufacturer, string product)
    {
        var board = new BoardIdentity(manufacturer, product, manufacturer, product);
        return SuperIoLayout.For(NuvotonChip.Identify(id, rev, board)!, board);
    }

    [Fact]
    public void AsusPrimeB650PlusOnNct6799d()
    {
        var l = For(0xD8, 0x02, "ASUSTeK COMPUTER INC.", "PRIME B650-PLUS");
        Assert.Equal(new[]
        {
            "Vcore|0|0|1|", "+5V|1|4|1|", "AVSB|2|34|34|", "+3.3V|3|34|34|", "+12V|4|11|1|", "Voltage #6|5|0|1|h",
            "Voltage #7|6|0|1|h", "+3V Standby|7|34|34|", "CMOS Battery|8|34|34|", "CPU Termination|9|0|1|",
            "CPU VDDIO Memory|10|1|1|"
        }, V(l));
        Assert.Equal(new[] { "CPU|22", "Motherboard|2", "CPU Package|3" }, T(l));
        Assert.Equal(new[] { "CPU Fan|1", "CPU Optional Fan|4", "Chassis Fan #1|0", "Chassis Fan #2|2", "Chassis Fan #3|3", "AIO Pump|5" }, F(l));
        Assert.Equal(new[] { "CPU Fan|1", "Chassis Fan #1|0", "Chassis Fan #2|2", "Chassis Fan #3|3", "AIO Pump|5" }, C(l));
    }

    [Fact]
    public void MsiMpgX570GamingPlusOnNct6797d()
    {
        var l = For(0xD4, 0x51, "Micro-Star International Co., Ltd.", "MPG X570 GAMING PLUS (MS-7C37)");
        Assert.Equal(new[]
        {
            "Vcore|0|0|1|", "+5V|1|4|1|", "AVCC|2|34|34|", "+3.3V|3|34|34|", "+12V|4|11|1|", "VIN4|6|0|1|",
            "+3V Standby|7|34|34|", "CMOS Battery|8|34|34|", "CPU Termination|9|0|1|", "Voltage #11|11|0|1|",
            "CPU NB/SoC|12|0|1|", "DIMM|13|1|1|", "Voltage #14|14|0|1|"
        }, V(l));
        Assert.Equal(new[] { "System|2", "MOS|3", "Chipset|5", "CPU|9" }, T(l));
        Assert.Equal(new[]
        {
            "Pump Fan|0", "CPU Fan|1", "System Fan #1|2", "System Fan #2|3", "System Fan #3|4", "System Fan #4|5", "Chipset Fan|6"
        }, F(l));
        Assert.Equal(F(l), C(l));
    }

    [Fact]
    public void MsiB360mProVdhOnNct6797dSkipsCommentedOutChannels()
    {
        var l = For(0xD4, 0x51, "MSI", "B360M PRO-VDH (MS-7B24)");
        Assert.Equal(new[]
        {
            "Vcore|0|0|1|", "+5V|1|4|1|", "AVCC|2|34|34|", "+3.3V|3|34|34|", "+12V|4|11|1|", "CPU I/O|6|0|1|",
            "+3V Standby|7|34|34|", "CPU Termination|9|0|1|", "CPU System Agent|10|0|1|", "Northbridge/SoC|12|0|1|", "DIMM|13|1|1|"
        }, V(l));
        Assert.Equal(new[] { "CPU|0", "Auxiliary|1", "Motherboard|2", "Temperature #1|5" }, T(l));
        Assert.Equal(new[] { "CPU Fan|1", "System Fan #1|2", "System Fan #2|3" }, F(l));
        Assert.Equal(F(l), C(l));
    }

    [Fact]
    public void UnknownAsusBoardFallsBackToGenericNamesWithoutAsrockMultiplier()
    {
        var l = For(0xD8, 0x02, "ASUSTeK COMPUTER INC.", "SOME UNLISTED BOARD");
        Assert.Contains("Vcore|0|0|1|", V(l));          // ×2 только у ASRock-ветки по умолчанию
        Assert.Contains("CPU Core|0", T(l));
    }

    [Fact]
    public void ManufacturerSpellingsAreRecognized()
    {
        Assert.Contains("CPU Optional Fan|4", F(For(0xD8, 0x02, "ASUS", "PRIME B650-PLUS")));
        Assert.Contains("CPU Optional Fan|4", F(For(0xD8, 0x02, "ASUSTeK COMPUTER INC.", "prime b650-plus")));
        Assert.Contains("Chipset Fan|6", F(For(0xD4, 0x51, "MSI", "MPG X570 GAMING PLUS (MS-7C37)")));
    }
}
