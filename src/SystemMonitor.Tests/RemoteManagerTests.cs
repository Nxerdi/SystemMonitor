using SystemMonitor;
using SystemMonitor.Configuration;
using SystemMonitor.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace SystemMonitor.Tests;

public sealed class RemoteManagerTests : IDisposable
{
    private readonly string _cfgPath;
    private readonly AppConfig _cfg;
    private readonly TabRegistry _tabs;
    private readonly BroadcastService _broadcast;
    private readonly RemoteManagerService _mgr;

    public RemoteManagerTests()
    {
        _cfgPath = Path.Combine(Path.GetTempPath(), $"sm-test-{Guid.NewGuid():N}.json");
        _cfg = new AppConfig();
        _tabs = new TabRegistry(_cfg);
        _ = _tabs.GetOrCreateLocal();
        _broadcast = new BroadcastService(_tabs, () => new object());
        var runtime = new RuntimeInfo { Elevated = false, ConfigPath = _cfgPath };
        // stub probe: everything containing "good" is reachable
        _mgr = new RemoteManagerService(_cfg, _tabs, _broadcast, runtime, (_, _) =>
            Task.FromResult(new ProbeResult(true, "ok")));
    }

    [Fact]
    public async Task Add_CreatesTab_Persists_AndAssignsId()
    {
        var (remote, err) = await _mgr.AddAsync("Box A", "http://10.0.0.8:8085");
        Assert.Null(err);
        Assert.NotNull(remote);
        Assert.Equal("remote-1", remote!.Id);
        Assert.NotNull(_tabs.Resolve("remote-1"));

        var saved = ConfigService.Load(_cfgPath);
        Assert.Single(saved.Remotes);
        Assert.Equal("Box A", saved.Remotes[0].Name);
        Assert.Equal("remote-1", saved.Remotes[0].Id);
    }

    [Fact]
    public async Task Add_Second_GetsIncrementedId()
    {
        await _mgr.AddAsync("A", "http://10.0.0.1:8085");
        var (b, err) = await _mgr.AddAsync("B", "http://10.0.0.2:8085");
        Assert.Null(err);
        Assert.Equal("remote-2", b!.Id);
    }

    [Fact]
    public async Task Remove_DeletesTab_AndPersists()
    {
        var (remote, _) = await _mgr.AddAsync("A", "http://10.0.0.1:8085");
        var ok = await _mgr.RemoveAsync(remote!.Id);
        Assert.True(ok);
        Assert.Null(_tabs.Resolve(remote.Id));
        Assert.Empty(_tabs.All().Where(t => t.Kind == "remote"));

        var saved = ConfigService.Load(_cfgPath);
        Assert.Empty(saved.Remotes);
    }

    [Fact]
    public async Task Rename_UpdatesTabAndConfig()
    {
        var (remote, _) = await _mgr.AddAsync("A", "http://10.0.0.1:8085");
        var err = await _mgr.RenameAsync(remote!.Id, "Renamed");
        Assert.Null(err);
        Assert.Equal("Renamed", _tabs.Resolve(remote.Id)!.Name);
        var saved = ConfigService.Load(_cfgPath);
        Assert.Equal("Renamed", saved.Remotes[0].Name);
    }

    [Fact]
    public void Reorder_ReordersRemotesAndTabs()
    {
        _cfg.Remotes.Add(new RemoteConfig { Id = "remote-1", Name = "A", Url = "http://10.0.0.1:8085" });
        _cfg.Remotes.Add(new RemoteConfig { Id = "remote-2", Name = "B", Url = "http://10.0.0.2:8085" });
        _mgr.StartAsync(CancellationToken.None).Wait();

        _mgr.Reorder(new[] { "remote-2", "remote-1" });

        Assert.Equal("remote-2", _cfg.Remotes[0].Id);
        Assert.Equal("remote-1", _cfg.Remotes[1].Id);
        var order = _tabs.All().Select(t => t.Id).ToList();
        Assert.Equal(new[] { "local", "remote-2", "remote-1" }, order);
    }

    [Fact]
    public void Reorder_UnknownIds_Ignored()
    {
        _cfg.Remotes.Add(new RemoteConfig { Id = "remote-1", Name = "A", Url = "http://x" });
        _mgr.StartAsync(CancellationToken.None).Wait();
        _mgr.Reorder(new[] { "remote-99", "remote-1" });
        Assert.Single(_cfg.Remotes);
        Assert.Equal("remote-1", _cfg.Remotes[0].Id);
    }

    [Theory]
    [InlineData("192.168.1.5:8085", "http://192.168.1.5:8085/")]
    [InlineData("http://host:8085", "http://host:8085/")]
    public void NormalizeUrl_AddsSchemeAndTrailingSlash(string input, string expected)
    {
        var norm = RemoteManagerService.NormalizeUrl(input, out var err);
        Assert.Equal("", err);
        // Uri.ToString keeps trailing slash; our normalize trims it back
        Assert.Equal(expected.TrimEnd('/'), norm);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("ftp://x")]
    [InlineData("http://")]
    public void NormalizeUrl_RejectsGarbage(string input)
    {
        var norm = RemoteManagerService.NormalizeUrl(input, out var err);
        Assert.Null(norm);
        Assert.NotEqual("", err);
    }

    [Fact]
    public async Task Probe_UnreachableUrl_FailsFast()
    {
        var res = await RemoteManagerService.ProbeAsync("http://127.0.0.1:9", CancellationToken.None);
        Assert.False(res.Ok);
        Assert.NotEqual("", res.Detail);
    }

    public void Dispose()
    {
        _mgr.StopAsync(CancellationToken.None).Wait(5000);
        try { File.Delete(_cfgPath); } catch { /* ignore */ }
    }
}

/// API-level checks through the real host (mock hardware, no network).
public class RemoteApiTests : IClassFixture<AppFactory>
{
    private readonly AppFactory _f;

    public RemoteApiTests(AppFactory f) => _f = f;

    [Fact]
    public async Task PostRemotes_InvalidUrl_Returns400()
    {
        var client = _f.CreateClient();
        var res = await client.PostAsync("/api/remotes",
            new StringContent("{\"name\":\"x\",\"url\":\":::\"}", System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task DeleteRemotes_Unknown_Returns404()
    {
        var client = _f.CreateClient();
        var res = await client.DeleteAsync("/api/remotes/remote-999");
        Assert.Equal(System.Net.HttpStatusCode.NotFound, res.StatusCode);
    }

    [Fact]
    public async Task PutOrder_Empty_Returns200()
    {
        var client = _f.CreateClient();
        var res = await client.PutAsync("/api/remotes/order",
            new StringContent("{\"ids\":[]}", System.Text.Encoding.UTF8, "application/json"));
        Assert.True(res.IsSuccessStatusCode);
    }

    [Fact]
    public async Task PostTest_Unreachable_ReturnsOkFalse()
    {
        var client = _f.CreateClient();
        var res = await client.PostAsync("/api/remotes/test",
            new StringContent("{\"name\":\"\",\"url\":\"http://127.0.0.1:9\"}", System.Text.Encoding.UTF8, "application/json"));
        res.EnsureSuccessStatusCode();
        var json = await System.Text.Json.JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync());
        Assert.False(json.RootElement.GetProperty("ok").GetBoolean());
    }
}
