using System.Net.Http.Json;
using System.Text.Json;
using SystemMonitor;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace SystemMonitor.Tests;

/// Boots the real Program (minimal hosting) against an in-memory TestServer
/// with the mock hardware source.
public sealed class AppFactory : WebApplicationFactory<Program>
{
    static AppFactory()
    {
        Environment.SetEnvironmentVariable("SM_SOURCE", "mock");
        Environment.SetEnvironmentVariable("SM_REFRESH_MS", "60");
        Environment.SetEnvironmentVariable("SM_NO_ELEVATE", "1");
        Environment.SetEnvironmentVariable("SM_NO_BROWSER", "1");
        // без трея и окна: иначе тестовый хост поднимает настоящее окно, WebView2 в нём не стартует, и запасной
        // путь открывает дашборд в системном браузере пользователя (по три вкладки 127.0.0.1:8080 за прогон)
        Environment.SetEnvironmentVariable("SM_NO_TRAY", "1");
    }

    public static readonly JsonSerializerOptions Snake = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true
    };
}

public class ApiTests : IClassFixture<AppFactory>
{
    private readonly AppFactory _f;

    public ApiTests(AppFactory f) => _f = f;

    [Fact]
    public async Task Sensors_ReportsSourcesModulesAndDiagnostics()
    {
        var client = _f.CreateClient();
        var doc = JsonDocument.Parse(await client.GetStringAsync("/api/sensors"));
        var root = doc.RootElement;
        Assert.Equal("mock", root.GetProperty("source").GetString());
        // стандартные источники всегда в списке, нестандартный текущий ("mock") добавляется
        var sources = root.GetProperty("sources").EnumerateArray().Select(x => x.GetProperty("id").GetString()).ToList();
        Assert.Contains("auto", sources);
        Assert.Contains("pawn", sources);
        Assert.Contains("native", sources);
        Assert.Contains("mock", sources);
        var modules = root.GetProperty("modules").EnumerateArray().ToList();
        Assert.Contains(modules, m => m.GetProperty("id").GetString() == "gpu-nvidia");
        Assert.All(modules, m => Assert.False(string.IsNullOrWhiteSpace(m.GetProperty("title").GetString())));
        // источник pawn не запущен — модули «не используются», а не «не найдены»
        Assert.All(modules, m => Assert.Equal("idle", m.GetProperty("status").GetString()));
        Assert.True(root.GetProperty("min_interval_ms").GetInt32() < root.GetProperty("max_interval_ms").GetInt32());
        Assert.True(root.TryGetProperty("pawnio_driver", out _));
    }

    [Theory]
    [InlineData("{\"source\":\"lhm-turbo\"}", "источник")]
    [InlineData("{\"disabled_modules\":[\"no-such-module\"]}", "модул")]
    [InlineData("{\"refresh_interval_ms\":10}", "интервал")]
    [InlineData("{\"refresh_interval_ms\":999999}", "интервал")]
    public async Task Sensors_RejectsInvalidSettingsWithoutChangingAnything(string body, string expectedInError)
    {
        var client = _f.CreateClient();
        var before = await client.GetStringAsync("/api/sensors");
        var res = await client.PostAsync("/api/sensors", new StringContent(body, System.Text.Encoding.UTF8, "application/json"));

        Assert.Equal(System.Net.HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Contains(expectedInError, await res.Content.ReadAsStringAsync());
        Assert.Equal(before, await client.GetStringAsync("/api/sensors"));
    }

    [Fact]
    public async Task Sensors_PostWithUnchangedValuesIsAcceptedAndDoesNotReload()
    {
        var client = _f.CreateClient();
        var res = await client.PostAsync("/api/sensors", new StringContent("{\"source\":\"mock\",\"disabled_modules\":[]}", System.Text.Encoding.UTF8, "application/json"));
        Assert.True(res.IsSuccessStatusCode);
        var root = JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement;
        Assert.False(root.GetProperty("reloading").GetBoolean());
        Assert.Equal("mock", root.GetProperty("source").GetString());
    }

    [Fact]
    public async Task Health_ReturnsOk()
    {
        var client = _f.CreateClient();
        var res = await client.GetStringAsync("/health");
        Assert.Equal("ok", res);
    }

    [Fact]
    public async Task Config_ExposesThresholdsAndSource()
    {
        var client = _f.CreateClient();
        var cfg = await client.GetFromJsonAsync<JsonConfig>("/api/config", AppFactory.Snake);
        Assert.NotNull(cfg);
        Assert.Equal(60, cfg!.Thresholds.Temperature.Warning);
        Assert.Equal(80, cfg.Thresholds.Temperature.Critical);
        Assert.Equal(70, cfg.Thresholds.Load.Warning);
        Assert.Equal("mock", cfg.Collector.Source);
    }

    [Fact]
    public async Task System_EndpointReturnsLiveSnapshot()
    {
        var client = _f.CreateClient();
        var deadline = DateTime.UtcNow.AddSeconds(15);
        JsonSystem? sys = null;
        while (DateTime.UtcNow < deadline)
        {
            sys = await client.GetFromJsonAsync<JsonSystem>("/api/system", AppFactory.Snake);
            if (sys?.Cpu?.Load != null) break;
            await Task.Delay(200);
        }
        Assert.NotNull(sys);
        Assert.NotNull(sys!.Cpu);
        Assert.True(sys.Cpu.Load > 0, $"cpu.load={sys.Cpu.Load}");
        Assert.True(sys.Gpus.Count >= 2);
        Assert.Equal(2, sys.Storage.Count);
    }

    [Fact]
    public async Task Cpu_Gpu_Memory_Storage_Fans_SlicesWork()
    {
        var client = _f.CreateClient();
        await WaitUntilData(client);

        var cpu = await client.GetFromJsonAsync<JsonSystem.JsonCpu>("/api/cpu", AppFactory.Snake);
        Assert.NotNull(cpu?.PCoreLoad);

        var gpu = await client.GetFromJsonAsync<List<JsonSystem.JsonGpu>>("/api/gpu", AppFactory.Snake);
        Assert.NotEmpty(gpu!);

        var mem = await client.GetFromJsonAsync<JsonSystem.JsonMemory>("/api/memory", AppFactory.Snake);
        Assert.NotNull(mem?.TotalGb);

        var storage = await client.GetFromJsonAsync<List<JsonSystem.JsonStorage>>("/api/storage", AppFactory.Snake);
        Assert.Equal(2, storage!.Count);

        var fans = await client.GetFromJsonAsync<List<JsonSystem.JsonFan>>("/api/fans", AppFactory.Snake);
        Assert.NotEmpty(fans!);
    }

    [Fact]
    public async Task History_Bounded_AndHasKey()
    {
        var client = _f.CreateClient();
        await WaitUntilData(client);
        await Task.Delay(500);

        var res = await client.GetFromJsonAsync<JsonHistory>("/api/history?key=cpu.load&minutes=5", AppFactory.Snake);
        Assert.NotNull(res);
        Assert.Single(res!.Series);
        Assert.Equal("cpu.load", res.Series[0].Key);
        Assert.NotEmpty(res.Series[0].Points);
        foreach (var p in res.Series[0].Points)
        {
            long ts = ((System.Text.Json.JsonElement)p[0]).GetInt64();
            Assert.True(ts >= DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 5 * 60 - 5,
                $"history contains point older than window: {ts}");
        }
    }

    [Fact]
    public async Task DebugSensors_ListsFlatRows()
    {
        var client = _f.CreateClient();
        await WaitUntilData(client);
        var rows = await client.GetFromJsonAsync<List<JsonDebugRow>>("/api/debug/sensors", AppFactory.Snake);
        Assert.NotNull(rows);
        Assert.NotEmpty(rows!);
        Assert.Contains(rows!, r => r.Name.StartsWith("P-Core"));
        Assert.Contains(rows!, r => r.Type == "Temperature" && r.Unit == "\u00B0C");
    }

    [Fact]
    public async Task AutoStart_StatusIsReadOnlyAndConsistent()
    {
        var client = _f.CreateClient();
        var st = await client.GetFromJsonAsync<JsonAutoStart>("/api/autostart", AppFactory.Snake);
        Assert.NotNull(st);
        Assert.True(st!.Supported);                                  // тесты идут только на Windows
        Assert.Contains(st.Mode, new[] { "none", "task", "registry" });
        if (!st.Enabled)
        {
            Assert.Equal("none", st.Mode);
            Assert.Null(st.Path);
        }
        // повторный GET не меняет состояние системы
        var again = await client.GetFromJsonAsync<JsonAutoStart>("/api/autostart", AppFactory.Snake);
        Assert.Equal(st.Enabled, again!.Enabled);
        Assert.Equal(st.Mode, again.Mode);
    }

    [Fact]
    public async Task Alerts_ListRulesAndMetricsOfActiveTab()
    {
        var client = _f.CreateClient();
        await WaitUntilData(client);

        var alerts = await client.GetFromJsonAsync<JsonAlerts>("/api/alerts", AppFactory.Snake);
        Assert.NotNull(alerts);
        Assert.True(alerts!.Enabled);
        Assert.Equal("local", alerts.Tab);
        // каталог метрик собран из живого снапшота — им наполняется выпадающий список правила
        Assert.Contains(alerts.Metrics, m => m.Key == "cpu.temperature");
    }

    [Fact]
    public async Task Alerts_RuleCanBeCreatedEditedAndDeleted()
    {
        var client = _f.CreateClient();

        var created = await client.PostAsJsonAsync("/api/alerts/rules", new
        {
            metric = "cpu.load",
            name = "Тестовое правило",
            threshold = 99.0,
            condition = "above",
            for_seconds = 7
        }, AppFactory.Snake);
        Assert.True(created.IsSuccessStatusCode);

        var alerts = await client.GetFromJsonAsync<JsonAlerts>("/api/alerts", AppFactory.Snake);
        var rule = Assert.Single(alerts!.Rules, r => r.Name == "Тестовое правило");
        Assert.Equal("cpu.load", rule.Metric);
        Assert.Equal(99, rule.Threshold);
        Assert.Equal(7, rule.ForSeconds);   // snake_case тела запроса дошёл до модели

        var edited = await client.PostAsJsonAsync("/api/alerts/rules", new
        {
            id = rule.Id,
            metric = "cpu.load",
            name = "Тестовое правило",
            threshold = 80.0,
            condition = "above"
        }, AppFactory.Snake);
        Assert.True(edited.IsSuccessStatusCode);

        alerts = await client.GetFromJsonAsync<JsonAlerts>("/api/alerts", AppFactory.Snake);
        Assert.Equal(80, alerts!.Rules.Single(r => r.Id == rule.Id).Threshold);

        var deleted = await client.DeleteAsync($"/api/alerts/rules/{rule.Id}");
        Assert.True(deleted.IsSuccessStatusCode);

        alerts = await client.GetFromJsonAsync<JsonAlerts>("/api/alerts", AppFactory.Snake);
        Assert.DoesNotContain(alerts!.Rules, r => r.Id == rule.Id);

        var missing = await client.DeleteAsync($"/api/alerts/rules/{rule.Id}");
        Assert.Equal(System.Net.HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Alerts_RuleWithoutMetricIsRejected()
    {
        var client = _f.CreateClient();
        var res = await client.PostAsJsonAsync("/api/alerts/rules", new { metric = "", threshold = 1.0 }, AppFactory.Snake);
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task Alerts_SoundCanBeMutedAndRestored()
    {
        var client = _f.CreateClient();
        var muted = await client.PostAsJsonAsync("/api/alerts/settings", new { sound = false }, AppFactory.Snake);
        var body = await muted.Content.ReadFromJsonAsync<JsonAlerts>(AppFactory.Snake);
        Assert.False(body!.Sound);
        Assert.True(body.Enabled);     // mute не выключает сами правила

        var back = await client.PostAsJsonAsync("/api/alerts/settings", new { sound = true }, AppFactory.Snake);
        var restored = await back.Content.ReadFromJsonAsync<JsonAlerts>(AppFactory.Snake);
        Assert.True(restored!.Sound);
    }

    private static async Task WaitUntilData(HttpClient client)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (DateTime.UtcNow < deadline)
        {
            var sys = await client.GetFromJsonAsync<JsonSystem>("/api/system", AppFactory.Snake);
            if (sys?.Cpu?.Load != null) return;
            await Task.Delay(150);
        }
        throw new TimeoutException("mock collector did not produce data in time");
    }

    // --- wire DTO mirrors (snake_case handled by serializer options server-side) ---

    public sealed class JsonConfig
    {
        public Threshold Thresholds { get; set; } = new();
        public JsonCollector Collector { get; set; } = new();

        public sealed class Threshold
        {
            public Range Temperature { get; set; } = new();
            public Range Load { get; set; } = new();
        }
        public sealed class Range { public double Warning { get; set; } public double Critical { get; set; } }
        public sealed class JsonCollector { public string Source { get; set; } = ""; }
    }

    public sealed class JsonSystem
    {
        public long Timestamp { get; set; }
        public JsonCpu? Cpu { get; set; }
        public List<JsonGpu> Gpus { get; set; } = new();
        public JsonMemory? Memory { get; set; }
        public List<JsonStorage> Storage { get; set; } = new();
        public List<JsonFan> Fans { get; set; } = new();

        public sealed class JsonCpu
        {
            public double? Load { get; set; }
            public double? Temperature { get; set; }
            public double? PCoreLoad { get; set; }
            public double? ECoreLoad { get; set; }
            public int? PCount { get; set; }
            public int? ECount { get; set; }
        }
        public sealed class JsonGpu
        {
            public int Index { get; set; }
            public string Name { get; set; } = "";
            public double? Hotspot { get; set; }
        }
        public sealed class JsonMemory
        {
            public double? Load { get; set; }
            public double? TotalGb { get; set; }
        }
        public sealed class JsonStorage
        {
            public string Id { get; set; } = "";
            public string Model { get; set; } = "";
        }
        public sealed class JsonFan
        {
            public string Name { get; set; } = "";
            public double? Rpm { get; set; }
        }
    }

    public sealed class JsonHistory
    {
        public int Minutes { get; set; }
        public List<JsonSeries> Series { get; set; } = new();
        public sealed class JsonSeries
        {
            public string Key { get; set; } = "";
            public string Unit { get; set; } = "";
            public List<object[]> Points { get; set; } = new();
        }
    }

    public sealed class JsonAutoStart
    {
        public bool Supported { get; set; }
        public bool Enabled { get; set; }
        public string Mode { get; set; } = "";
        public string? Path { get; set; }
        public string ExePath { get; set; } = "";
        public bool PathMatches { get; set; }
    }

    public sealed class JsonAlerts
    {
        public bool Enabled { get; set; }
        public bool Sound { get; set; }
        public string Tab { get; set; } = "";
        public List<JsonAlertRule> Rules { get; set; } = new();
        public List<JsonMetric> Metrics { get; set; } = new();
    }

    public sealed class JsonAlertRule
    {
        public string Id { get; set; } = "";
        public bool Enabled { get; set; }
        public string Name { get; set; } = "";
        public string Metric { get; set; } = "";
        public string Condition { get; set; } = "";
        public double Threshold { get; set; }
        public int ForSeconds { get; set; }
        public bool Active { get; set; }
    }

    public sealed class JsonMetric
    {
        public string Key { get; set; } = "";
        public string Label { get; set; } = "";
        public string Unit { get; set; } = "";
    }

    public sealed class JsonDebugRow
    {
        public string Name { get; set; } = "";
        public string Type { get; set; } = "";
        public string Unit { get; set; } = "";
    }
}


