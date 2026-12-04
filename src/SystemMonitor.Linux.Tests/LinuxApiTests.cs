using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace SystemMonitor.Linux.Tests;

/// <summary>Настоящий Program Linux-сборки на TestServer с синтетическим источником датчиков.</summary>
public class LinuxAppFactory : WebApplicationFactory<Program>
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "smlinux-api-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly EnvScope _centralEnv = new();

    public LinuxAppFactory() : this(false) { }
    protected LinuxAppFactory(bool authenticated)
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "central.json"), "{\"enabled\":false,\"telegram_enabled\":true,\"chat_id\":123456789}");
        _centralEnv.Set("SM_CENTRAL_CONFIG", Path.Combine(_dir, "central.json"))
            .Set("SM_INCIDENT_DB", Path.Combine(_dir, "incidents.db"))
            .Set("SM_TELEGRAM_TOKEN_FILE", Path.Combine(_dir, "absent-token"))
            .Set("SM_CENTRAL_AUTH_FILE", Path.Combine(_dir, "web-auth.json"))
            .Set("SM_CENTRAL_AUTH_KEYS", Path.Combine(_dir, "auth-keys"));
        if (authenticated)
        {
            byte[] salt = System.Security.Cryptography.RandomNumberGenerator.GetBytes(16);
            byte[] hash = System.Security.Cryptography.Rfc2898DeriveBytes.Pbkdf2("test-password", salt, 100_000, System.Security.Cryptography.HashAlgorithmName.SHA256, 32);
            File.WriteAllText(Path.Combine(_dir, "web-auth.json"), JsonSerializer.Serialize(new SystemMonitor.Central.WebCredential("tester", Convert.ToBase64String(salt), Convert.ToBase64String(hash), 100_000)));
        }
        Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", Path.Combine(_dir, "config"));
        Environment.SetEnvironmentVariable("XDG_STATE_HOME", Path.Combine(_dir, "state"));
        Environment.SetEnvironmentVariable("SM_SOURCE", "mock");
        Environment.SetEnvironmentVariable("SM_REFRESH_MS", "60");
        Environment.SetEnvironmentVariable("SM_NO_BROWSER", "1");
        Environment.SetEnvironmentVariable("SM_NO_SINGLE_INSTANCE", "1");
        Environment.SetEnvironmentVariable("SM_PORT", "18097");
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        _centralEnv.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_dir, true); } catch { }
    }
}

[Collection("env")]
public class LinuxApiTests : IClassFixture<LinuxAppFactory>
{
    private readonly LinuxAppFactory _f;

    public LinuxApiTests(LinuxAppFactory f) => _f = f;

    [Fact]
    public async Task CentralApiExposesHistoryAndPublicSettingsWithoutSecrets()
    {
        var client = _f.CreateClient();
        var text = await client.GetStringAsync("/api/central");
        using var json = JsonDocument.Parse(text);
        Assert.Equal(1_000_000_000, json.RootElement.GetProperty("settings").GetProperty("wan_capacity_bps").GetInt64());
        Assert.False(json.RootElement.GetProperty("telegram").GetProperty("configured").GetBoolean());
        Assert.DoesNotContain("router_key", text);
        Assert.Equal("[]", await client.GetStringAsync("/api/central/history?limit=2000"));
        Assert.Equal("[]", await client.GetStringAsync("/api/central/ports/wan"));
    }

    [Fact]
    public async Task CentralSettingsRejectInvalidValuesAndPersistAcceptedChanges()
    {
        var client = _f.CreateClient();
        var invalid = await client.PostAsJsonAsync("/api/central/settings", new { cpu_temperature = 10, gpu_temperature = 80, cpu_load = 80, network_load = 70, telegram_enabled = false });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        var valid = await client.PostAsJsonAsync("/api/central/settings", new { cpu_temperature = 81, gpu_temperature = 82, cpu_load = 83, network_load = 71, telegram_enabled = false });
        valid.EnsureSuccessStatusCode();
        var loaded = new SystemMonitor.Central.CentralSettingsStore();
        Assert.Equal(81, loaded.Value.CpuTemperature); Assert.Equal(71, loaded.Value.NetworkLoad);
        Assert.False(loaded.Value.TelegramEnabled);
    }

    [Fact]
    public async Task ConfigReportsTheLinuxPlatformSoTheUiCanHideWindowsOnlySections()
    {
        using var doc = JsonDocument.Parse(await _f.CreateClient().GetStringAsync("/api/config"));

        Assert.Equal("linux", doc.RootElement.GetProperty("platform").GetString());
    }

    [Fact]
    public async Task DashboardDataFlowsFromTheLocalSource()
    {
        var client = _f.CreateClient();
        await Task.Delay(400);

        using var doc = JsonDocument.Parse(await client.GetStringAsync("/api/system"));

        Assert.True(doc.RootElement.GetProperty("cpu").GetProperty("load").GetDouble() > 0);
        Assert.NotEmpty(doc.RootElement.GetProperty("storage").EnumerateArray());
    }

    [Fact]
    public async Task WindowsOnlyFeaturesAnswerNotSupportedInsteadOf404()
    {
        var client = _f.CreateClient();

        using var tweaks = JsonDocument.Parse(await client.GetStringAsync("/api/os-tweaks"));
        using var fps = JsonDocument.Parse(await client.GetStringAsync("/api/fps"));
        using var overlay = JsonDocument.Parse(await client.GetStringAsync("/api/overlay"));
        var post = await client.PostAsync("/api/overlay", new StringContent("{}", Encoding.UTF8, "application/json"));

        Assert.False(tweaks.RootElement.GetProperty("supported").GetBoolean());
        Assert.False(fps.RootElement.GetProperty("supported").GetBoolean());
        Assert.False(overlay.RootElement.GetProperty("supported").GetBoolean());
        Assert.Equal(HttpStatusCode.BadRequest, post.StatusCode);
    }

    [Fact]
    public async Task SensorSourcesAreTheLinuxOnes()
    {
        using var doc = JsonDocument.Parse(await _f.CreateClient().GetStringAsync("/api/sensors"));

        var ids = doc.RootElement.GetProperty("sources").EnumerateArray().Select(x => x.GetProperty("id").GetString()).ToList();
        Assert.Contains("auto", ids);
        Assert.Contains("mock", ids);
        Assert.DoesNotContain("pawn", ids);
        Assert.False(doc.RootElement.GetProperty("pawnio_driver").GetBoolean());
    }

    [Fact]
    public async Task UnknownSensorSourceIsRejected()
    {
        var res = await _f.CreateClient().PostAsync("/api/sensors",
            new StringContent("{\"source\":\"lhm\"}", Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task AutostartEndpointIsSupportedOnLinux()
    {
        using var doc = JsonDocument.Parse(await _f.CreateClient().GetStringAsync("/api/autostart"));

        Assert.True(doc.RootElement.GetProperty("supported").GetBoolean());
    }

    [Fact]
    public async Task ForeignHostHeaderIsRefusedAgainstDnsRebinding()
    {
        var client = _f.CreateClient();
        var req = new HttpRequestMessage(HttpMethod.Get, "/api/config");
        req.Headers.Host = "evil.example.com";

        var res = await client.SendAsync(req);

        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
    }

    [Fact]
    public async Task CrossSitePostIsRefusedButSameOriginPostWorks()
    {
        var client = _f.CreateClient();
        HttpRequestMessage Post(string origin)
        {
            var r = new HttpRequestMessage(HttpMethod.Post, "/api/sensors") { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
            r.Headers.Add("Origin", origin);
            return r;
        }

        var evil = await client.SendAsync(Post("http://evil.example.com"));
        var same = await client.SendAsync(Post("http://localhost"));

        Assert.Equal(HttpStatusCode.Forbidden, evil.StatusCode);
        Assert.Equal(HttpStatusCode.OK, same.StatusCode);
    }

    [Fact]
    public async Task ShutdownIsRefusedForCallersThatAreNotOnThisMachine()
    {
        // у TestServer нет адреса клиента — для приложения это «не loopback»; настоящую остановку тест не запускает
        var res = await _f.CreateClient().PostAsync("/api/shutdown", null);

        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
    }

    [Fact]
    public async Task HealthAnswersOk()
    {
        Assert.Equal("ok", await _f.CreateClient().GetStringAsync("/health"));
    }
}
