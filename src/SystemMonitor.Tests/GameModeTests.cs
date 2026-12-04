using SystemMonitor.Configuration;
using SystemMonitor.Hardware;
using SystemMonitor.Services;
using Xunit;

namespace SystemMonitor.Tests;

/// Игровой режим: обнаружение игры и выбор источника без кольцевого драйвера.
public class GameModeTests
{
    private static (GameModeService Svc, List<string> Running) Service(Action<GameModeConfig>? tune = null)
    {
        var cfg = new AppConfig();
        tune?.Invoke(cfg.GameMode);
        var running = new List<string>();
        // коллектора нет: проверяем решение, а не пересборку источника
        var svc = new GameModeService(cfg, null, () => running);
        return (svc, running);
    }

    [Fact]
    public void ModeStaysOffWhileNoGameIsRunning()
    {
        var (svc, running) = Service();
        running.AddRange(new[] { "explorer", "chrome", "steam" });

        svc.Reevaluate();

        Assert.False(svc.Active);
        Assert.Null(svc.Trigger);
    }

    [Fact]
    public void ModeTurnsOnWhenWatchedProcessAppearsAndOffWhenItLeaves()
    {
        var (svc, running) = Service();
        running.Add("steam");
        svc.Reevaluate();
        Assert.False(svc.Active);

        running.Add("dota2");
        svc.Reevaluate();
        Assert.True(svc.Active);
        Assert.Equal("dota2", svc.Trigger);

        running.Remove("dota2");
        svc.Reevaluate();
        Assert.False(svc.Active);
    }

    [Fact]
    public void ProcessNamesMatchCaseInsensitivelyAndIgnoreExeSuffix()
    {
        var (svc, running) = Service(gm => gm.Processes = new List<string> { "Dota2.exe" });
        running.Add("DOTA2");

        svc.Reevaluate();

        Assert.True(svc.Active);
    }

    [Fact]
    public void DisabledWatcherIgnoresRunningGames()
    {
        var (svc, running) = Service(gm => gm.Enabled = false);
        running.Add("dota2");

        svc.Reevaluate();

        Assert.False(svc.Active);
    }

    [Fact]
    public void ManualOverrideKeepsModeOnWithoutAnyGame()
    {
        var (svc, _) = Service();

        svc.SetManual(true);
        Assert.True(svc.Active);
        Assert.Equal("manual", svc.Trigger);

        svc.SetManual(false);
        Assert.False(svc.Active);
    }

    [Fact]
    public void DisabledProtectionStillDetectsDotaAndNotifiesOverlayOnStartAndExit()
    {
        var (svc, running) = Service(gm => gm.Enabled = false);
        var changes = 0;
        svc.Changed += () => changes++;
        svc.Reevaluate();
        Assert.Equal(0, changes);

        running.Add("DOTA2.exe");
        svc.Reevaluate();
        Assert.Equal("DOTA2", svc.DetectedGame);
        Assert.False(svc.Active);
        Assert.Null(svc.Trigger);
        Assert.Equal(1, changes);
        svc.Reevaluate();
        Assert.Equal(1, changes);

        running.Clear();
        svc.Reevaluate();
        Assert.Null(svc.DetectedGame);
        Assert.False(svc.Active);
        Assert.Equal(2, changes);
    }

    [Fact]
    public void ManualProtectionDoesNotPretendAGameIsRunning()
    {
        var (svc, running) = Service();
        svc.SetManual(true);
        Assert.True(svc.Active);
        Assert.Null(svc.DetectedGame);

        running.Add("dota2");
        svc.Reevaluate();
        Assert.Equal("dota2", svc.DetectedGame);
        running.Clear();
        svc.Reevaluate();
        Assert.Null(svc.DetectedGame);
        Assert.True(svc.Active);
    }

    [Theory]
    [InlineData("game-only", false, false)]
    [InlineData("game-only", true, true)]
    [InlineData("always", false, true)]
    [InlineData("off", true, false)]
    public async Task OverlayApiUsesGameDetectionWithProtectionDisabled(string mode, bool running, bool visible)
    {
        var cfg = new AppConfig();
        cfg.GameMode.Enabled = false;
        cfg.Overlay.DisplayMode = mode;
        var svc = new GameModeService(cfg, null, () => running ? new[] { "dota2" } : Array.Empty<string>());
        svc.Reevaluate();
        var builder = Microsoft.AspNetCore.Builder.WebApplication.CreateBuilder();
        Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions.AddSingleton(builder.Services, cfg);
        Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions.AddSingleton(builder.Services, svc);
        await using var app = builder.Build();
        var payload = System.Text.Json.JsonSerializer.SerializeToElement(SystemMonitor.Api.ApiEndpoints.OverlayPayload(app));
        Assert.Equal(visible, payload.GetProperty("visible_now").GetBoolean());
        Assert.False(svc.Active);
    }

    [Fact]
    public void EmptyProcessListNeverTriggers()
    {
        var (svc, running) = Service(gm => gm.Processes = new List<string>());
        running.Add("dota2");

        svc.Reevaluate();

        Assert.False(svc.Active);
    }

    [Theory]
    [InlineData("driver", "driver")]
    [InlineData("PAUSE", "pause")]
    [InlineData("off", "off")]
    [InlineData("ерунда", "driver")]
    [InlineData(null, "driver")]
    public void ActionIsNormalized(string? raw, string expected)
    {
        Assert.Equal(expected, GameModeAction.Normalize(raw));
    }

    // ---------- выбор источника ----------

    [Fact]
    public void WithoutKernelDriverCompositeNeverBuildsLibreHardwareSource()
    {
        var cfg = new AppConfig { Collector = { Source = "composite" } };

        using var source = SourceResolver.Create(cfg, elevated: true, allowKernelDriver: false);

        Assert.DoesNotContain("embedded", source.Kind);
        Assert.False(source.ElevatedRecommended, "источнику без драйвера админ не нужен");
    }

    [Fact]
    public void WithoutKernelDriverEmbeddedFallsBackToNative()
    {
        var cfg = new AppConfig { Collector = { Source = "embedded" } };

        using var source = SourceResolver.Create(cfg, elevated: true, allowKernelDriver: false);

        Assert.Equal("native", source.Kind);
    }

    [Fact]
    public void MockSourceIsUnaffectedByGameMode()
    {
        var cfg = new AppConfig { Collector = { Source = "mock" } };

        using var source = SourceResolver.Create(cfg, elevated: false, allowKernelDriver: false);

        Assert.Equal("mock", source.Kind);
    }

    [Fact]
    public void DefaultsWatchDota2()
    {
        var gm = new GameModeConfig();
        Assert.True(gm.Enabled);
        Assert.Equal(GameModeAction.Driver, gm.Action);
        Assert.Contains("dota2", gm.Processes);
    }
}
