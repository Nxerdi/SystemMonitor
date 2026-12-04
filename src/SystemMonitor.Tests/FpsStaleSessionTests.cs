using SystemMonitor.Services;
using Xunit;

namespace SystemMonitor.Tests;

/// Чистка «осиротевших» ETW-сессий FPS: только свои по имени, только умерших процессов, не собственная.
public class FpsStaleSessionTests
{
    [Fact]
    public void OnlyDeadProcessesAreReturned()
    {
        var names = new[] { "SM-Fps-100", "SM-Fps-200", "SM-Fps-300" };
        var result = FpsService.StaleSessionNames(names, pid => pid == 200);
        Assert.Equal(new[] { "SM-Fps-100", "SM-Fps-300" }, result);
    }

    [Fact]
    public void OwnSessionIsNeverReturned()
    {
        var names = new[] { $"SM-Fps-{Environment.ProcessId}" };
        var result = FpsService.StaleSessionNames(names, _ => false);
        Assert.Empty(result);
    }

    [Fact]
    public void UnrelatedNamesAreIgnored()
    {
        var names = new[] { "NT Kernel Logger", "SM-Fps-abc", "SM-Fps-", "sm-fps-100", "Other-Fps-100", "SM-Fps--5" };
        var result = FpsService.StaleSessionNames(names, _ => false);
        Assert.Empty(result);
    }

    [Fact]
    public void EmptyInputGivesEmptyResult()
    {
        Assert.Empty(FpsService.StaleSessionNames(Array.Empty<string>(), _ => false));
    }

    [Fact]
    public void NullElementIsSkipped()
    {
        var names = new string?[] { null, "SM-Fps-7" };
        var result = FpsService.StaleSessionNames(names, _ => false);
        Assert.Equal(new[] { "SM-Fps-7" }, result);
    }
}
