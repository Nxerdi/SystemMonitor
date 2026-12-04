using System.Text.RegularExpressions;
using SystemMonitor.Hardware;
using SystemMonitor.Monitoring;
using SystemMonitor.Tests.Fixtures;
using Xunit;

namespace SystemMonitor.Tests;

public class TreeScannerTests
{
    [Fact]
    public void Scan_FlattensSubhardware_WithChainText()
    {
        var tree = new List<HardwareDto>
        {
            TreeFactory.MotherboardWithSuperIo(
                temps: Array.Empty<(string, double?)>(),
                fans: new[] { ("Fan #1", (double?)1000) })
        };

        var flat = TreeScanner.Scan(tree);
        Assert.Single(flat);
        Assert.Equal("Fan #1", flat[0].Name);
        Assert.Equal("Test Board X570 / Nuvoton NCT6798D", flat[0].ChainText);
        Assert.Equal("motherboard", flat[0].Root.Type);
        Assert.Equal("superio", flat[0].Owner.Type);
    }

    [Fact]
    public void Scan_HandlesEmptyTree()
    {
        var flat = TreeScanner.Scan(Array.Empty<HardwareDto>());
        Assert.Empty(flat);
    }

    [Fact]
    public void DebugTree_ContainsHardwareSubhardwareSensors()
    {
        var tree = new List<HardwareDto>
        {
            TreeFactory.MotherboardWithSuperIo(
                temps: new[] { ("CPU", (double?)45.5) },
                fans: Array.Empty<(string, double?)>())
        };
        var json = System.Text.Json.JsonSerializer.Serialize(TreeScanner.ToDebugTree(tree));
        Assert.Contains("\"hardware\"", json);
        Assert.Contains("\"subhardware\"", json);
        Assert.Contains("Nuvoton", json);
        Assert.Contains("\"value\":45.5", json);
    }
}

public class SensorTypeFilteringTests
{
    [Fact]
    public void SameName_DifferentTypes_AreMatchedSeparately()
    {
        var gpu = TreeFactory.GpuNvidia(sensors:
            new[]
            {
                TreeFactory.S("/gpu/0/temperature/0", "GPU Core", "Temperature", 55),
                TreeFactory.S("/gpu/0/load/0", "GPU Core", "Load", 88),
                TreeFactory.S("/gpu/0/clock/0", "GPU Core", "Clock", 1900)
            });
        var flat = TreeScanner.Scan(new[] { gpu });

        var rx = new Regex("^gpu core$", RegexOptions.IgnoreCase);
        var temps = flat.Where(s => s.Is("Temperature", rx)).ToList();
        var loads = flat.Where(s => s.Is("Load", rx)).ToList();
        var clocks = flat.Where(s => s.Is("Clock", rx)).ToList();

        Assert.Single(temps);
        Assert.Single(loads);
        Assert.Single(clocks);
        Assert.Equal(55, temps[0].Value);
        Assert.Equal(88, loads[0].Value);
        Assert.Equal(1900, clocks[0].Value);
    }
}

