using SystemMonitor.Central;
using Xunit;

namespace SystemMonitor.Linux.Tests;

public sealed class TelegramSettingsTests
{
    [Fact]
    public void MigrationPreservesRecipientTokenAndDisabledStateAndBlankTokenKeepsSecret()
    {
        using var dir = new TempDir();
        string path = Path.Combine(dir.Path, "telegram.json"), token = Path.Combine(dir.Path, "telegram.token");
        const string secret = "123456:abcdefghijklmnopqrstuvwxyz123456";
        File.WriteAllText(token, secret + "\n");
        var settings = new TelegramSettings(path, token, new CentralSettings { ChatId = -1001234567890, TelegramEnabled = false });
        Assert.False(settings.Value.Enabled); Assert.Equal(secret, settings.Value.Token); Assert.Equal(-1001234567890, settings.Value.ChatId);
        settings.Update(new(true, 123456, "{host}: {message}", "{status}: {ip}", "{id}", ""));
        var restarted = new TelegramSettings(path, token, new CentralSettings());
        Assert.Equal(settings.Value, restarted.Value);
        Assert.DoesNotContain(secret, System.Text.Json.JsonSerializer.Serialize(settings.Public()));
        Assert.Throws<ArgumentException>(() => settings.Update(new(true, 0, "{message}", "{message}", "{message}")));
        Assert.Equal(settings.Value, restarted.Value);
    }

    [Theory]
    [InlineData("open", "custom h {ip} old")]
    [InlineData("resolve", "Исправлено 7")]
    [InlineData("reminder:10", "10.0.0.1")]
    public void TemplatesUseIncidentMetadataWithoutRecursiveSubstitution(string kind, string expected)
    {
        var config = new TelegramConfig(true, "", 1, "custom {host} {message}", "{status} {id}", "{ip}");
        Assert.Equal(expected, TelegramSettings.Render(config, new DeliveryRow(1, "old", 0, kind, 7, "h {ip}", "10.0.0.1", "title")));
    }

    [Fact]
    public void ExistingQueueGetsCurrentTemplateAndKeepsOriginalTextByDefault()
    {
        using var dir = new TempDir();
        var store = new IncidentStore(Path.Combine(dir.Path, "incidents.db"));
        store.Sample("host:offline", "Test host", "10.0.0.1", "Offline", "unavailable", 1, .5, 0, 0, 0, 100);
        store.Sample("host:offline", "Test host", "10.0.0.1", "Offline", "unavailable", 1, .5, 0, 0, 0, 101);
        var row = Assert.IsType<DeliveryRow>(store.Next(102));
        Assert.Equal("Test host", row.Host);
        Assert.Equal(row.Text, TelegramSettings.Render(new(true, "", 1), row));
        Assert.Equal("Test host / 1", TelegramSettings.Render(new(true, "", 1, "{host} / {id}"), row));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{unknown}")]
    [InlineData("{message")]
    public void InvalidTemplatesAreRejected(string text) => Assert.Throws<ArgumentException>(() => TelegramSettings.ValidateTemplate(text));
}
