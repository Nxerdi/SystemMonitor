using SystemMonitor.Configuration;
using SystemMonitor.UI;
using Xunit;

namespace SystemMonitor.Tests;

public sealed class OverlayTests
{
    [Theory]
    [InlineData("Shift+B", 0x4004u, 0x42u)]
    [InlineData("Ctrl+Alt+O", 0x4003u, 0x4Fu)]
    [InlineData("Control+5", 0x4002u, 0x35u)]
    [InlineData("Win+B", 0x4008u, 0x42u)]
    [InlineData("F9", 0x4000u, 0x78u)]
    [InlineData("Ctrl+F12", 0x4002u, 0x7Bu)]
    [InlineData("Alt+PageDown", 0x4001u, 0x22u)]
    [InlineData("f9", 0x4000u, 0x78u)]
    [InlineData("Ctrl+Alt+Shift+Win+F24", 0x400Fu, 0x87u)]
    [InlineData("Alt+Insert", 0x4001u, 0x2Du)]
    [InlineData("Alt+Delete", 0x4001u, 0x2Eu)]
    [InlineData("Alt+Home", 0x4001u, 0x24u)]
    [InlineData("Alt+End", 0x4001u, 0x23u)]
    [InlineData("Alt+PageUp", 0x4001u, 0x21u)]
    public void ParseHotkey_Valid(string spec, uint mods, uint vk)
    {
        var result = OverlayNative.ParseHotkey(spec);
        Assert.True(result.HasValue);
        Assert.Equal((mods, vk), result.Value);
    }

    [Theory]
    [InlineData("B")]
    [InlineData("5")]
    [InlineData("Foo+B")]
    [InlineData("Shift+")]
    [InlineData("+B")]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("Shift+Shift")]
    [InlineData("Ctrl+AB")]
    [InlineData("F25")]
    [InlineData("F0")]
    [InlineData("Shift+Banana")]
    [InlineData("Ctrl++B")]
    public void ParseHotkey_Invalid(string? spec) => Assert.True(OverlayNative.ParseHotkey(spec) == null);

    [Theory]
    [InlineData(null, "always")]
    [InlineData("", "always")]
    [InlineData("unknown", "always")]
    [InlineData(" ALWAYS ", "always")]
    [InlineData(" GAME-ONLY ", "game-only")]
    [InlineData(" OFF ", "off")]
    public void Normalize(string? input, string expected) => Assert.Equal(expected, OverlayDisplayMode.Normalize(input));

    [Theory]
    [InlineData("always", false, true)]
    [InlineData("always", true, true)]
    [InlineData("game-only", false, false)]
    [InlineData("game-only", true, true)]
    [InlineData("off", false, false)]
    [InlineData("off", true, false)]
    [InlineData(null, false, true)]
    [InlineData(" GAME-ONLY ", true, true)]
    public void ShouldShow(string? mode, bool gameDetected, bool expected)
        => Assert.Equal(expected, OverlayDisplayMode.ShouldShow(mode, gameDetected));

    [Theory]
    [InlineData(@"\\.\DISPLAY2", "Монитор 2")]
    [InlineData(@"\\.\DISPLAY12", "Монитор 12")]
    [InlineData("unknown", "unknown")]
    public void MonitorName(string device, string expected) => Assert.Equal(expected, OverlayMonitors.MonitorName(device));

    private static readonly MonitorInfo First = new(@"\\.\DISPLAY1", "Монитор 1", 1920, 1080, false);
    private static readonly MonitorInfo Primary = new(@"\\.\DISPLAY2", "Монитор 2", 3440, 1440, true);
    private static readonly MonitorInfo[] Monitors = [First, Primary];

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("primary", true)]
    [InlineData("PRIMARY", true)]
    [InlineData(@"\\.\DISPLAY1", true)]
    [InlineData(@"\\.\display2", true)]
    [InlineData(@"\\.\DISPLAY3", false)]
    public void IsValidSetting(string? setting, bool expected)
        => Assert.Equal(expected, OverlayMonitors.IsValidSetting(setting, Monitors));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("primary")]
    [InlineData(@"\\.\display2")]
    [InlineData(@"\\.\DISPLAY3")]
    public void Resolve_PrimaryOrFallback(string? setting) => Assert.Equal(Primary, OverlayMonitors.Resolve(setting, Monitors));

    [Fact]
    public void Resolve_SpecificAndMissingPrimary()
    {
        Assert.Equal(First, OverlayMonitors.Resolve(@"\\.\display1", Monitors));
        Assert.Equal(First, OverlayMonitors.Resolve("primary", [First, Primary with { Primary = false }]));
        Assert.True(OverlayMonitors.Resolve("primary", []) == null);
    }
}
