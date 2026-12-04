using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace SystemMonitor.Linux.Tests;

[Collection("env")]
public sealed class TelegramApiTests : IClassFixture<LinuxAppFactory>
{
    private readonly LinuxAppFactory _factory;
    public TelegramApiTests(LinuxAppFactory factory) => _factory = factory;

    [Fact]
    public async Task SaveAndReadNeverExposeTokenAndCrossSiteChangesAreRejected()
    {
        using var client = _factory.CreateClient();
        const string secret = "123456:abcdefghijklmnopqrstuvwxyz123456";
        var payload = new { enabled = false, chat_id = -1001234567890L, token = secret, problem_template = "{host}: {message}", recovery_template = "{message}", reminder_template = "{message}" };
        using var crossSite = new HttpRequestMessage(HttpMethod.Post, "/api/central/telegram") { Content = JsonContent.Create(payload) };
        crossSite.Headers.Add("Origin", "https://attacker.example");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(crossSite)).StatusCode);
        var response = await client.PostAsJsonAsync("/api/central/telegram", payload);
        response.EnsureSuccessStatusCode();
        Assert.DoesNotContain(secret, await response.Content.ReadAsStringAsync());
        string text = await client.GetStringAsync("/api/central/telegram");
        Assert.DoesNotContain(secret, text);
        using var json = JsonDocument.Parse(text);
        Assert.True(json.RootElement.GetProperty("configured").GetBoolean());
        Assert.Equal(payload.chat_id, json.RootElement.GetProperty("chat_id").GetInt64());
        var bad = await client.PostAsJsonAsync("/api/central/telegram", new { enabled = false, chat_id = 0, problem_template = "{message}", recovery_template = "{message}", reminder_template = "{message}" });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Equal(text, await client.GetStringAsync("/api/central/telegram"));
    }
}
