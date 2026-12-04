using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using SystemMonitor.Hardware;
using Xunit;

namespace SystemMonitor.Server.Tests;

/// <summary>
/// Настоящий хост SM-server в памяти с поддельным (mock) источником датчиков. Путь к конфигу передаётся
/// переменной окружения, поэтому классы с такими тестами идут последовательно (коллекция "server").
/// </summary>
public sealed class ServerFactory : WebApplicationFactory<Program>
{
    public const string Token = "test-token-0123456789abcdef";

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "smsrv-ep-" + Guid.NewGuid().ToString("N"));
    private readonly string? _previousConfig = Environment.GetEnvironmentVariable("SM_SERVER_CONFIG");
    private readonly string? _previousSource = Environment.GetEnvironmentVariable("SM_SERVER_SOURCE");
    private readonly string? _previousInterval = Environment.GetEnvironmentVariable("SM_SERVER_INTERVAL");
    private readonly IPAddress? _clientIp;

    public ServerFactory() : this(null) { }

    /// requireToken=true — прежнее поведение (401/429); false — открытый режим по умолчанию. Токен в файле лежит всегда:
    /// в открытом режиме он обязан игнорироваться.
    internal ServerFactory(IPAddress? clientIp, bool requireToken = true)   // у фикстуры xUnit может быть только один публичный конструктор
    {
        _clientIp = clientIp;
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "server.json");
        File.WriteAllText(path, JsonSerializer.Serialize(new { token = Token, requireToken, port = 18086 }));
        Environment.SetEnvironmentVariable("SM_SERVER_CONFIG", path);
        Environment.SetEnvironmentVariable("SM_SERVER_SOURCE", "mock");
        Environment.SetEnvironmentVariable("SM_SERVER_INTERVAL", "250");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        if (_clientIp != null)
            builder.ConfigureServices(s => s.AddSingleton<Microsoft.AspNetCore.Hosting.IStartupFilter>(new FakeClientIp(_clientIp)));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        Environment.SetEnvironmentVariable("SM_SERVER_CONFIG", _previousConfig);
        Environment.SetEnvironmentVariable("SM_SERVER_SOURCE", _previousSource);
        Environment.SetEnvironmentVariable("SM_SERVER_INTERVAL", _previousInterval);
        try { Directory.Delete(_dir, true); } catch { /* не важно */ }
    }

    public HttpClient Authorized()
    {
        var c = CreateClient();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        return c;
    }

    /// <summary>Ждёт первого опроса датчиков (пока его нет, сервер отвечает 503).</summary>
    public async Task<string> WaitForTreeAsync(HttpClient client)
    {
        for (var i = 0; i < 100; i++)
        {
            var res = await client.GetAsync("/api/v1/tree");
            if (res.StatusCode == HttpStatusCode.OK) return await res.Content.ReadAsStringAsync();
            await Task.Delay(100);
        }
        throw new TimeoutException("сервер так и не отдал дерево датчиков");
    }

    private sealed class FakeClientIp(IPAddress ip) : Microsoft.AspNetCore.Hosting.IStartupFilter
    {
        public Action<Microsoft.AspNetCore.Builder.IApplicationBuilder> Configure(Action<Microsoft.AspNetCore.Builder.IApplicationBuilder> next) =>
            app =>
            {
                app.Use(async (ctx, n) => { ctx.Connection.RemoteIpAddress = ip; await n(); });
                next(app);
            };
    }
}

[CollectionDefinition("server")]
public sealed class ServerCollection : ICollectionFixture<ServerFactory> { }

[Collection("server")]
public class EndpointTests(ServerFactory f)
{
    [Fact]
    public async Task Health_IsOpenWithoutToken_AndSaysNothingElse()
    {
        var res = await f.CreateClient().GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("ok", await res.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("/api/v1/tree")]
    [InlineData("/api/v1/info")]
    [InlineData("/")]
    [InlineData("/api/anything")]
    public async Task EverythingExceptHealthRequiresAToken_EvenUnknownPaths(string path)
    {
        // неизвестные пути тоже отвечают 401, а не 404: по ответам нельзя выяснить, какие маршруты существуют
        var res = await f.CreateClient().GetAsync(path);
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
        Assert.Contains("Bearer", res.Headers.WwwAuthenticate.ToString());
    }

    [Fact]
    public async Task WrongTokenAndWrongSchemeAreRejected()
    {
        var wrong = f.CreateClient();
        wrong.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "not-the-token");
        Assert.Equal(HttpStatusCode.Unauthorized, (await wrong.GetAsync("/api/v1/info")).StatusCode);

        var basic = f.CreateClient();
        basic.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String("u:p"u8.ToArray()));
        Assert.Equal(HttpStatusCode.Unauthorized, (await basic.GetAsync("/api/v1/info")).StatusCode);

        // токен в адресной строке не принимается: он осел бы в журналах прокси и истории браузера
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await f.CreateClient().GetAsync($"/api/v1/info?token={ServerFactory.Token}")).StatusCode);
    }

    [Fact]
    public async Task Tree_ReturnsTheProtocolEnvelopeWithNumericValues()
    {
        var client = f.Authorized();
        var json = await f.WaitForTreeAsync(client);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        Assert.Equal(1, root.GetProperty("protocol").GetInt32());
        Assert.Equal(Environment.MachineName, root.GetProperty("machine").GetString());
        Assert.True(root.GetProperty("seq").GetInt64() > 0);
        var age = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - root.GetProperty("collected_at").GetInt64();
        Assert.InRange(age, -5, 30);

        var hardware = root.GetProperty("hardware").EnumerateArray().ToList();
        Assert.NotEmpty(hardware);
        Assert.Contains(hardware, h => h.GetProperty("type").GetString() == "cpu");
        var sensors = hardware.SelectMany(Flatten).ToList();
        Assert.NotEmpty(sensors);
        // значения — числа (или null), а не строки «49.0 °C», как у LHM Web Server
        Assert.All(sensors, s => Assert.True(
            s.GetProperty("value").ValueKind is JsonValueKind.Number or JsonValueKind.Null or JsonValueKind.String /* NaN */,
            s.GetProperty("identifier").GetString()));
        Assert.Contains(sensors, s => s.GetProperty("value").ValueKind == JsonValueKind.Number);
        Assert.True(hardware[0].TryGetProperty("sub_hardware", out _));   // snake_case, как во всём API
    }

    private static IEnumerable<JsonElement> Flatten(JsonElement hw)
    {
        foreach (var s in hw.GetProperty("sensors").EnumerateArray()) yield return s;
        foreach (var sub in hw.GetProperty("sub_hardware").EnumerateArray())
            foreach (var s in Flatten(sub)) yield return s;
    }

    [Fact]
    public async Task Tree_DeserializesIntoTheClientTypesWithoutLosingSensors()
    {
        var client = f.Authorized();
        var json = await f.WaitForTreeAsync(client);

        var env = JsonSerializer.Deserialize<SmTreeEnvelope>(json, SmProtocol.Json)!;
        using var doc = JsonDocument.Parse(json);
        var expected = doc.RootElement.GetProperty("hardware").EnumerateArray().SelectMany(Flatten).Count();

        Assert.Equal(SmProtocol.Version, env.Protocol);
        Assert.Equal(expected, env.Hardware.Sum(Count));
        static int Count(HardwareDto h) => h.Sensors.Count + h.SubHardware.Sum(Count);
    }

    [Fact]
    public async Task Tree_IsRefreshedOnEveryCollectorTick()
    {
        var client = f.Authorized();
        await f.WaitForTreeAsync(client);
        long Seq(string j) { using var d = JsonDocument.Parse(j); return d.RootElement.GetProperty("seq").GetInt64(); }

        var first = Seq(await client.GetStringAsync("/api/v1/tree"));
        await Task.Delay(900);                                        // интервал в тестах — 250 мс
        var second = Seq(await client.GetStringAsync("/api/v1/tree"));
        Assert.True(second > first, $"{first} -> {second}");
    }

    [Fact]
    public async Task Info_DescribesTheServer()
    {
        var client = f.Authorized();
        await f.WaitForTreeAsync(client);
        var info = JsonSerializer.Deserialize<SmInfo>(await client.GetStringAsync("/api/v1/info"), SmProtocol.Json)!;

        Assert.Equal(1, info.Protocol);
        Assert.Equal("SystemMonitor.Server", info.Server);
        Assert.Equal(Environment.MachineName, info.Machine);
        Assert.Equal("mock", info.Source);
        Assert.Equal(250, info.IntervalMs);
        Assert.False(string.IsNullOrWhiteSpace(info.Version));
        Assert.Contains("Windows", info.Os);
        Assert.True(info.CollectedAt > 0);
    }

    [Theory]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("DELETE")]
    [InlineData("PATCH")]
    public async Task ServerIsReadOnly_EveryWritingMethodIsRefusedBeforeAuthentication(string method)
    {
        // 405 отдаётся и без токена: даже верный токен не открывает ничего, что меняло бы состояние
        var anonymous = await f.CreateClient().SendAsync(new HttpRequestMessage(new HttpMethod(method), "/api/v1/tree"));
        var authorized = await f.Authorized().SendAsync(new HttpRequestMessage(new HttpMethod(method), "/api/v1/tree"));
        Assert.Equal(HttpStatusCode.MethodNotAllowed, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, authorized.StatusCode);
        Assert.Contains("GET", authorized.Content.Headers.Allow.Concat(authorized.Headers.TryGetValues("Allow", out var v) ? v : []));
    }

    [Fact]
    public async Task HeadIsAllowed_ForLightweightChecks()
    {
        var res = await f.Authorized().SendAsync(new HttpRequestMessage(HttpMethod.Head, "/health"));
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
    }

    [Fact]
    public async Task ResponsesAreNotCachedAndCarryNoServerBanner()
    {
        var client = f.Authorized();
        await f.WaitForTreeAsync(client);
        var res = await client.GetAsync("/api/v1/tree");
        Assert.Contains("no-store", res.Headers.CacheControl?.ToString());
        Assert.Contains("nosniff", res.Headers.GetValues("X-Content-Type-Options"));
        Assert.False(res.Headers.Contains("Server"));
        Assert.StartsWith("application/json", res.Content.Headers.ContentType?.ToString());
    }
}

[Collection("server")]
public class DiscoverAndOpenModeTests
{
    [Fact]
    public async Task Discover_IsOpenWhenAKeyIsRequired_AndSaysSo()
    {
        using var keyed = new ServerFactory();
        var res = await keyed.CreateClient().GetAsync(SmProtocol.DiscoverPath);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var d = JsonSerializer.Deserialize<SmDiscover>(await res.Content.ReadAsStringAsync(), SmProtocol.Json)!;

        Assert.Equal(SmProtocol.Version, d.Protocol);
        Assert.True(SmProtocol.IsServerId(d.Server));
        Assert.Equal(Environment.MachineName, d.Machine);
        Assert.False(string.IsNullOrWhiteSpace(d.Version));
        Assert.True(d.AuthRequired);
        Assert.Contains("no-store", res.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task OpenMode_ServesTheDataWithoutAnyKey_AndReportsIt()
    {
        using var open = new ServerFactory(null, requireToken: false);
        var client = open.CreateClient();

        var d = JsonSerializer.Deserialize<SmDiscover>(await client.GetStringAsync(SmProtocol.DiscoverPath), SmProtocol.Json)!;
        Assert.False(d.AuthRequired);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/info")).StatusCode);
        Assert.NotEmpty(await open.WaitForTreeAsync(client));
    }

    [Fact]
    public async Task OpenMode_IgnoresAWrongKeyAndNeverThrottles()
    {
        using var open = new ServerFactory(IPAddress.Parse("192.168.1.90"), requireToken: false);
        var client = open.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "not-the-token");

        // втрое больше лимита неверных ключей: открытому режиму всё равно, 429 быть не может
        for (var i = 0; i < 30; i++)
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/info")).StatusCode);
    }

    [Theory]
    [InlineData("POST")]
    [InlineData("DELETE")]
    public async Task OpenMode_IsStillReadOnly(string method)
    {
        using var open = new ServerFactory(null, requireToken: false);
        var res = await open.CreateClient().SendAsync(new HttpRequestMessage(new HttpMethod(method), SmProtocol.DiscoverPath));
        Assert.Equal(HttpStatusCode.MethodNotAllowed, res.StatusCode);
    }

    [Fact]
    public async Task OpenMode_StillRefusesPublicAddresses_IncludingDiscover()
    {
        using var open = new ServerFactory(IPAddress.Parse("8.8.8.8"), requireToken: false);
        var client = open.CreateClient();
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(SmProtocol.DiscoverPath)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/tree")).StatusCode);
    }

    [Theory]
    [InlineData("/health", true, false)]
    [InlineData("/api/v1/discover", true, false)]
    [InlineData("/api/v1/info", true, true)]
    [InlineData("/api/v1/tree", true, true)]
    [InlineData("/", true, true)]
    [InlineData("/api/v1/discover/", true, true)]      // не тот же путь: открыт ровно один адрес
    [InlineData("/health", false, false)]
    [InlineData("/api/v1/info", false, false)]
    [InlineData("/api/v1/tree", false, false)]
    public void NeedsKey_OnlyWhenSwitchedOn_AndNeverForTheOpenPaths(string path, bool requireToken, bool expected) =>
        Assert.Equal(expected, ServerApp.NeedsKey(path, new ServerConfig { RequireToken = requireToken }));

    [Fact]
    public void NeedsKey_ToleratesAMissingPath() =>
        Assert.True(ServerApp.NeedsKey(null, new ServerConfig { RequireToken = true }));
}

[Collection("server")]
public class NetworkRestrictionTests
{
    [Theory]
    [InlineData("8.8.8.8", HttpStatusCode.Forbidden)]
    [InlineData("203.0.113.5", HttpStatusCode.Forbidden)]
    [InlineData("192.168.1.50", HttpStatusCode.OK)]
    [InlineData("10.20.30.40", HttpStatusCode.OK)]
    [InlineData("100.100.1.1", HttpStatusCode.OK)]
    public async Task ClientsOutsideThePrivateNetworksGetForbiddenEvenWithTheRightToken(string ip, HttpStatusCode expected)
    {
        using var factory = new ServerFactory(IPAddress.Parse(ip));
        var res = await factory.Authorized().GetAsync("/api/v1/info");
        Assert.Equal(expected, res.StatusCode);
    }

    [Fact]
    public async Task ForbiddenNetworkCannotEvenProbeHealth()
    {
        using var factory = new ServerFactory(IPAddress.Parse("8.8.8.8"));
        Assert.Equal(HttpStatusCode.Forbidden, (await factory.CreateClient().GetAsync("/health")).StatusCode);
    }
}

[Collection("server")]
public class BruteForceProtectionTests
{
    [Fact]
    public async Task TenWrongTokensBlockTheAddressEvenForTheRightToken_HealthStaysAvailable()
    {
        using var factory = new ServerFactory(IPAddress.Parse("192.168.1.77"));
        var attacker = factory.CreateClient();
        attacker.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "guess");

        for (var i = 0; i < 10; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await attacker.GetAsync("/api/v1/info")).StatusCode);

        var blocked = await attacker.GetAsync("/api/v1/info");
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        Assert.Equal("60", blocked.Headers.RetryAfter?.Delta?.TotalSeconds.ToString());
        Assert.Equal(HttpStatusCode.TooManyRequests, (await factory.Authorized().GetAsync("/api/v1/info")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await factory.CreateClient().GetAsync("/health")).StatusCode);
    }
}
