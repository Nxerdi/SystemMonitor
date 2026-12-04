using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using SystemMonitor.Central;
using Xunit;

namespace SystemMonitor.Linux.Tests;

[Collection("env")]
public sealed class ApiV1Tests : IClassFixture<AuthenticatedLinuxFactory>
{
    private readonly AuthenticatedLinuxFactory _factory;
    public ApiV1Tests(AuthenticatedLinuxFactory factory) => _factory = factory;
    [Fact]
    public async Task ApiKeysStayInTheirScopesAndNeverAuthorizeLegacyControls()
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/status")).StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", new string('0', 64));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/status")).StatusCode);
        var keys = _factory.Services.GetRequiredService<ApiAccess>().Keys;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", keys.ReadKey);
        foreach (string endpoint in new[] { "status", "hosts", "incidents", "network", "mining", "proxmox", "openapi.json" })
        {
            var response = await client.GetAsync("/api/v1/" + endpoint);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            string body = await response.Content.ReadAsStringAsync();
            Assert.DoesNotContain(keys.WorkerKey, body); Assert.DoesNotContain(keys.ReadKey, body);
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/telegram/config")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/v1/telegram/next", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/control/settings")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/gpu-control", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/central/api-access/read-key", new { })).StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", keys.WorkerKey);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/control/settings")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/telegram/config")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/v1/hosts", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/v1/telegram/command", new { chat_id = 42, text = "/status" })).StatusCode);
        var telegram = _factory.Services.GetRequiredService<TelegramSettings>();
        var reply = await client.PostAsJsonAsync("/api/v1/telegram/command", new { chat_id = telegram.Value.ChatId, text = "/status", bot_id = telegram.Value.Token.Split(':')[0] });
        Assert.Contains("System Monitor", await reply.Content.ReadAsStringAsync());
    }
    [Fact]
    public async Task ControlKeyCanReadSettingsButCannotReadBotSecretOrBypassValidation()
    {
        using var client = _factory.CreateClient();
        var keys = _factory.Services.GetRequiredService<ApiAccess>().Keys;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", keys.ControlKey!);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/control/settings")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/status")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/telegram/config")).StatusCode);
        var before = await client.GetStringAsync("/api/v1/control/settings");
        foreach (var body in new object[] { new { cpu_temperature = 1000 }, new { unknown = 1 }, new { cpu_temperature = "hot" } })
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PatchAsJsonAsync("/api/v1/control/settings", body)).StatusCode);
        Assert.Equal(before, await client.GetStringAsync("/api/v1/control/settings"));
        var saved = await client.PatchAsJsonAsync("/api/v1/control/settings", new { cpu_temperature = 81 });
        saved.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await saved.Content.ReadAsStringAsync());
        Assert.Equal(81, json.RootElement.GetProperty("cpu_temperature").GetDouble());
    }
    [Fact]
    public void AddingControlKeyPreservesExistingReadAndWorkerCredentials()
    {
        using var directory = new TempDir();
        string path = Path.Combine(directory.Path, "keys.json");
        using var environment = new EnvScope().Set("SM_API_ACCESS_FILE", path);
        File.WriteAllText(path, "{\"read_key\":\"" + new string('a', 64) + "\",\"worker_key\":\"" + new string('b', 64) + "\"}");
        var migrated = new ApiAccess();
        Assert.Equal(new string('a', 64), migrated.Keys.ReadKey);
        Assert.Equal(new string('b', 64), migrated.Keys.WorkerKey);
        Assert.Equal(64, migrated.Keys.ControlKey!.Length);
        Assert.Equal(migrated.Keys, new ApiAccess().Keys);
        Assert.Equal("control", migrated.Scope("Bearer " + migrated.Keys.ControlKey));
    }
    [Fact]
    public void DeliveryLeaseSurvivesRestartRejectsOtherWorkersAndRetriesAfterExpiry()
    {
        using var dir = new TempDir();
        string path = Path.Combine(dir.Path, "incidents.db");
        var store = new IncidentStore(path);
        store.Sample("host:offline", "Test", "10.0.0.1", "Offline", "unavailable", 1, .5, 0, 0, 0, 100);
        store.Sample("host:offline", "Test", "10.0.0.1", "Offline", "unavailable", 1, .5, 0, 0, 0, 101);
        var first = store.Claim(102)!.Value;
        var restarted = new IncidentStore(path);
        Assert.Null(restarted.Claim(103));
        Assert.False(restarted.Acknowledge(first.Row.Id, "wrong", 104, 10, null, 0));
        var retry = restarted.Claim(163)!.Value;
        Assert.NotEqual(first.Lease, retry.Lease);
        Assert.False(restarted.Acknowledge(first.Row.Id, first.Lease, 164, 10, null, 0));
        Assert.True(restarted.Acknowledge(retry.Row.Id, retry.Lease, 164, 10, null, 0));
        Assert.False(restarted.Acknowledge(retry.Row.Id, retry.Lease, 165, 10, null, 0));
        Assert.Null(restarted.Claim(165));
        Assert.Equal(200, restarted.TelegramOffset("123", 200));
        Assert.Equal(200, restarted.TelegramOffset("123", 100));
        Assert.Equal(200, new IncidentStore(path).TelegramOffset("123"));
        Assert.Equal(0, restarted.TelegramOffset("456"));
    }
}
