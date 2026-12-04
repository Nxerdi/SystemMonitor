using SystemMonitor.Hardware.Linux;
using Xunit;

namespace SystemMonitor.Tests;

public class SmartctlTests
{
    private sealed class Runner(SmartctlResult result) : ISmartctlRunner
    {
        public string? Device;
        public SmartctlResult Run(string device) { Device = device; return result; }
    }

    private static string Sample(string name)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var file = Path.Combine(dir.FullName, "src", "SystemMonitor.Tests", "TestData", "smartctl", name + ".json");
            if (File.Exists(file)) return File.ReadAllText(file);
            dir = dir.Parent;
        }
        throw new FileNotFoundException(name);
    }

    [Theory]
    [InlineData("sata-ssd", "sda", 33, 1200, 92, false, 4)]
    [InlineData("hdd", "sdb", 41, 24000, 0, true, 3)]
    [InlineData("nvme", "nvme0n1", 39, 500, 93, false, 0)]
    public void ParsesSmartctl7Json(string sample, string device, double temp, double hours, double health, bool failure, int attrs)
    {
        var runner = new Runner(new SmartctlResult(true, failure ? 8 : 0, Sample(sample)));
        var report = new SmartctlProvider(runner).Read(device);
        Assert.Equal(device, runner.Device);
        Assert.Equal("smartctl", report.Source);
        Assert.True(report.FullSmartAvailable);
        Assert.Equal(temp, report.Temperature);
        Assert.Equal(hours, report.PowerOnHours);
        Assert.Equal(health < 0 ? null : health, report.HealthPct);
        Assert.Equal(failure, report.PredictFailure);
        Assert.Equal(attrs, report.Attributes.Count);
        Assert.Equal(sample == "sata-ssd" ? "SSD" : sample == "hdd" ? "HDD" : "NVMe", report.Media);
        Assert.NotEmpty(report.Model);
        Assert.NotNull(report.Serial);
        if (sample == "nvme") Assert.Contains(report.Sensors, s => s.Name == "Remaining Life" && s.Value == 93);
        if (sample == "hdd") Assert.Contains(report.Attributes, a => a.Id == 5 && a.Critical && a.Ok == false);
    }

    [Fact]
    public void MissingRightsAndMalformedOutputHaveNotes()
    {
        Assert.Contains("smartmontools", new SmartctlProvider(new Runner(new SmartctlResult(false, 0, ""))).Read("sda").Note);
        Assert.Contains("root", new SmartctlProvider(new Runner(new SmartctlResult(true, 2, "{}"))).Read("sda").Note);
        Assert.Contains("Некорректный", new SmartctlProvider(new Runner(new SmartctlResult(true, 0, "garbage"))).Read("sda").Note);
        var runner = new Runner(new SmartctlResult(true, 0, "{}"));
        Assert.Contains("Недопустимое", new SmartctlProvider(runner).Read("sda;whoami").Note);
        Assert.Null(runner.Device);
    }
}
