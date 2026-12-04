using System.Net;
using System.Text;
using System.Text.Json;
using SystemMonitor.Configuration;
using SystemMonitor.Hardware;
using SystemMonitor.Services;
using Xunit;

namespace SystemMonitor.Tests;

public class RemoteSmSourceTests
{
    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = new();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request);
            return Task.FromResult(respond(request));
        }
    }

    private static readonly DateTimeOffset Now = new(2026, 10, 5, 12, 0, 0, TimeSpan.Zero);

    private static string Tree(long collectedAt, int protocol = 1, double? value = 61.5)
    {
        var cpu = new HardwareDto { Identifier = "/intelcpu/0", Name = "Intel Core i9", Type = "cpu" };
        cpu.Sensors.Add(new SensorDto { Identifier = "/intelcpu/0/temperature/26", Parent = "/intelcpu/0", Name = "CPU Package", Type = "Temperature", Value = value });
        return JsonSerializer.Serialize(new SmTreeEnvelope
        {
            Protocol = protocol, Machine = "BOX", CollectedAt = collectedAt, Seq = 7, Hardware = [cpu]
        }, SmProtocol.Json);
    }

    private static HttpResponseMessage Json(string body, HttpStatusCode code = HttpStatusCode.OK) =>
        new(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static RemoteSmSource Source(StubHandler h, string token = "tok") =>
        new("Box", "http://10.0.0.8:8086/", token, h, () => Now);

    [Fact]
    public async Task FreshTreeMakesTheTabOnlineAndKeepsNamesAndValues()
    {
        var h = new StubHandler(_ => Json(Tree(Now.ToUnixTimeSeconds())));
        using var src = Source(h);

        await src.UpdateAsync(CancellationToken.None);

        Assert.True(src.Online);
        Assert.Null(src.LastError);
        var cpu = Assert.Single(src.EnumerateTree());
        Assert.Equal("cpu", cpu.Type);
        var sensor = Assert.Single(cpu.Sensors);
        Assert.Equal("CPU Package", sensor.Name);
        Assert.Equal(61.5, sensor.Value);
    }

    [Fact]
    public async Task RequestGoesToTheTreeEndpointWithTheBearerToken()
    {
        var h = new StubHandler(_ => Json(Tree(Now.ToUnixTimeSeconds())));
        using var src = Source(h, "secret-123");

        await src.UpdateAsync(CancellationToken.None);

        var req = Assert.Single(h.Requests);
        Assert.Equal("http://10.0.0.8:8086/api/v1/tree", req.RequestUri!.ToString());   // слэш в конце адреса не удваивается
        Assert.Equal("Bearer", req.Headers.Authorization!.Scheme);
        Assert.Equal("secret-123", req.Headers.Authorization.Parameter);
        Assert.Empty(req.RequestUri.Query);   // токен не попадает в адрес
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task WithoutAKeyNoAuthorizationHeaderIsSent(string token)
    {
        var h = new StubHandler(_ => Json(Tree(Now.ToUnixTimeSeconds())));
        using var src = Source(h, token);
        await src.UpdateAsync(CancellationToken.None);
        Assert.Null(Assert.Single(h.Requests).Headers.Authorization);
        Assert.True(src.Online);

        var probe = new StubHandler(_ => Json(JsonSerializer.Serialize(new SmInfo { Version = "1.1.0", Machine = "BOX" }, SmProtocol.Json)));
        Assert.True((await RemoteSmSource.ProbeAsync("http://h:8086", token, CancellationToken.None, probe)).Ok);
        Assert.Null(Assert.Single(probe.Requests).Headers.Authorization);
    }

    [Fact]
    public void ARefusalForAMissingKeyTellsTheUserWhereToTypeIt()
    {
        var text = RemoteSmSource.Describe(HttpStatusCode.Unauthorized);
        Assert.Contains("ключ", text);
        Assert.Contains("Ключ", text);               // имя поля в диалоге
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "токен")]
    [InlineData(HttpStatusCode.Forbidden, "сети")]
    [InlineData(HttpStatusCode.TooManyRequests, "блокирует")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "первые данные")]
    [InlineData(HttpStatusCode.InternalServerError, "500")]
    public async Task RefusalsTurnTheTabOfflineWithAnExplanationThatPointsAtTheCause(HttpStatusCode code, string expected)
    {
        using var src = Source(new StubHandler(_ => new HttpResponseMessage(code)));

        await src.UpdateAsync(CancellationToken.None);

        Assert.False(src.Online);
        Assert.Contains(expected, src.LastError);
    }

    private static string TreeSeq(long collectedAt, long seq) =>
        Tree(collectedAt).Replace("\"seq\":7", "\"seq\":" + seq);

    [Fact]
    public async Task ServerWhoseSnapshotStopsChangingIsNotShownAsAlive()
    {
        // порт отвечает, но сборщик на сервере завис: отдаёт один и тот же снимок
        var now = Now;
        var h = new StubHandler(_ => Json(Tree(Now.ToUnixTimeSeconds())));
        using var src = new RemoteSmSource("Box", "http://10.0.0.8:8086/", "tok", h, () => now);

        await src.UpdateAsync(CancellationToken.None);
        Assert.True(src.Online);                         // первый снимок всегда свежий
        now = now.AddSeconds(5);
        await src.UpdateAsync(CancellationToken.None);
        Assert.True(src.Online);                         // ещё в пределах окна
        now = now.AddSeconds(6);
        await src.UpdateAsync(CancellationToken.None);

        Assert.False(src.Online);
        Assert.Contains("не обновляются", src.LastError);
        Assert.Single(src.EnumerateTree());              // последние известные значения остаются на экране
    }

    [Fact]
    public async Task ServerClockBeingAnHourOffDoesNotMakeAHealthyServerLookDead()
    {
        // часы сервера отстают на час (нет NTP), но снимок обновляется каждую секунду
        var now = Now;
        long seq = 0;
        var h = new StubHandler(_ => Json(TreeSeq(Now.ToUnixTimeSeconds() - 3600, ++seq)));
        using var src = new RemoteSmSource("Box", "http://10.0.0.8:8086/", "tok", h, () => now);

        for (var i = 0; i < 6; i++)
        {
            await src.UpdateAsync(CancellationToken.None);
            now = now.AddSeconds(3);
        }

        Assert.True(src.Online);
        Assert.Null(src.LastError);
    }

    [Fact]
    public async Task ServerClockBeingAheadDoesNotHideAFrozenCollector()
    {
        var now = Now;
        var h = new StubHandler(_ => Json(TreeSeq(Now.ToUnixTimeSeconds() + 3600, 7)));
        using var src = new RemoteSmSource("Box", "http://10.0.0.8:8086/", "tok", h, () => now);

        await src.UpdateAsync(CancellationToken.None);
        now = now.AddSeconds(15);
        await src.UpdateAsync(CancellationToken.None);

        Assert.False(src.Online);
    }

    [Fact]
    public async Task DataJustInsideTheStalenessWindowIsStillFresh()
    {
        var now = Now;
        var h = new StubHandler(_ => Json(Tree(Now.ToUnixTimeSeconds())));
        using var src = new RemoteSmSource("Box", "http://10.0.0.8:8086/", "tok", h, () => now);
        await src.UpdateAsync(CancellationToken.None);
        now = now.AddSeconds(9);
        await src.UpdateAsync(CancellationToken.None);
        Assert.True(src.Online);
    }

    [Fact]
    public async Task UnknownProtocolVersionIsRefusedInsteadOfMisread()
    {
        using var src = Source(new StubHandler(_ => Json(Tree(Now.ToUnixTimeSeconds(), protocol: 2))));
        await src.UpdateAsync(CancellationToken.None);
        Assert.False(src.Online);
        Assert.Contains("v2", src.LastError);
        Assert.Empty(src.EnumerateTree());
    }

    [Fact]
    public async Task NetworkFailureThenRecoveryBringsTheTabBack()
    {
        var fail = true;
        var h = new StubHandler(_ => fail ? throw new HttpRequestException("нет маршрута") : Json(Tree(Now.ToUnixTimeSeconds())));
        using var src = Source(h);

        await src.UpdateAsync(CancellationToken.None);
        Assert.False(src.Online);
        Assert.Contains("нет маршрута", src.LastError);

        fail = false;
        await src.UpdateAsync(CancellationToken.None);
        Assert.True(src.Online);
        Assert.Null(src.LastError);
    }

    [Fact]
    public async Task GarbageBodyDoesNotThrowOutOfUpdate()
    {
        using var src = Source(new StubHandler(_ => Json("<html>captive portal</html>")));
        await src.UpdateAsync(CancellationToken.None);
        Assert.False(src.Online);
        Assert.NotNull(src.LastError);
    }

    [Fact]
    public async Task NaNAndInfinityFromTheServerBecomeNoValueSoTheUiNeverSeesThem()
    {
        const string body = """{"protocol":1,"machine":"B","collected_at":%T%,"seq":1,"hardware":[{"identifier":"/x","parent":"","name":"x","type":"cpu","sub_hardware":[],"sensors":[{"identifier":"/x/1","parent":"/x","name":"n","type":"Fan","value":"NaN"},{"identifier":"/x/2","parent":"/x","name":"m","type":"Fan","value":"Infinity"},{"identifier":"/x/3","parent":"/x","name":"k","type":"Fan","value":1200}],"meta":null}]}""";
        using var src = Source(new StubHandler(_ => Json(body.Replace("%T%", Now.ToUnixTimeSeconds().ToString()))));
        await src.UpdateAsync(CancellationToken.None);
        Assert.True(src.Online);
        var sensors = src.EnumerateTree()[0].Sensors;
        Assert.Null(sensors[0].Value);
        Assert.Null(sensors[1].Value);
        Assert.Equal(1200, sensors[2].Value);
    }

    [Fact]
    public async Task NullNodesListsAndNamesFromTheServerAreCleanedInsteadOfCrashingTheCollector()
    {
        const string body = """{"protocol":1,"machine":"B","collected_at":%T%,"seq":1,"hardware":[null,{"identifier":null,"parent":null,"name":null,"type":null,"sub_hardware":null,"sensors":null},{"identifier":"/y","name":"y","type":"cpu","sub_hardware":[null],"sensors":[null,{"identifier":null,"name":null,"type":null,"value":null}]}]}""";
        using var src = Source(new StubHandler(_ => Json(body.Replace("%T%", Now.ToUnixTimeSeconds().ToString()))));
        await src.UpdateAsync(CancellationToken.None);

        Assert.True(src.Online);
        var tree = src.EnumerateTree();
        Assert.Equal(2, tree.Count);                                   // null-узел отброшен
        Assert.All(tree, h => { Assert.NotNull(h.Identifier); Assert.NotNull(h.Sensors); Assert.NotNull(h.SubHardware); });
        Assert.Equal("", tree[0].Name);
        Assert.Single(tree[1].Sensors);                                // null-датчик отброшен
        Assert.Equal("", tree[1].Sensors[0].Name);
    }

    [Fact]
    public async Task ResponseDeclaredHugeIsRefusedWithoutReadingIt()
    {
        var content = new ByteArrayContent(new byte[16]);
        content.Headers.ContentLength = RemoteSmSource.MaxResponseBytes + 1L;
        using var src = Source(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = content }));

        await src.UpdateAsync(CancellationToken.None);

        Assert.False(src.Online);
        Assert.Contains("слишком большой", src.LastError);
    }

    [Fact]
    public async Task ResponseOfUnknownLengthIsCutOffAtTheLimit()
    {
        using var src = Source(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new EndlessContent() }));

        await src.UpdateAsync(CancellationToken.None);

        Assert.False(src.Online);
        Assert.Contains("больше допустимых", src.LastError);
    }

    /// <summary>Тело без заголовка Content-Length, которое никогда не кончается (враждебный или сломанный сервер).</summary>
    private sealed class EndlessContent : HttpContent
    {
        protected override async Task SerializeToStreamAsync(Stream stream, System.Net.TransportContext? context)
        {
            var chunk = new byte[64 * 1024];
            for (var i = 0; i < 1024; i++) await stream.WriteAsync(chunk);
        }

        protected override bool TryComputeLength(out long length) { length = -1; return false; }
    }

    [Fact]
    public async Task TooManySensorsAreRefused()
    {
        var sensors = string.Join(",", Enumerable.Range(0, RemoteSmSource.MaxSensors + 1)
            .Select(i => "{\"identifier\":\"/s/" + i + "\",\"parent\":\"/s\",\"name\":\"n\",\"type\":\"Load\",\"value\":1}"));
        var body = "{\"protocol\":1,\"machine\":\"B\",\"collected_at\":" + Now.ToUnixTimeSeconds() + ",\"seq\":1,\"hardware\":[{\"identifier\":\"/s\",\"parent\":\"\",\"name\":\"s\",\"type\":\"cpu\",\"sub_hardware\":[],\"sensors\":[" + sensors + "]}]}";
        using var src = Source(new StubHandler(_ => Json(body)));

        await src.UpdateAsync(CancellationToken.None);

        Assert.False(src.Online);
        Assert.Contains("датчиков", src.LastError);
    }

    [Fact]
    public async Task RedirectIsReportedNotFollowedSoTheTokenStaysWhereTheUserPutIt()
    {
        using var src = Source(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.Redirect)));

        await src.UpdateAsync(CancellationToken.None);

        Assert.False(src.Online);
        Assert.Contains("перенаправляет", src.LastError);
    }

    [Fact]
    public void RefusalsAskTheCollectorToBackOffInsteadOfHammeringTheServer()
    {
        // неверный токен: 5, 10, 20, 40, 60, 60 … секунд
        Assert.Equal(TimeSpan.FromSeconds(5), RemoteSmSource.BackoffFor(HttpStatusCode.Unauthorized, null, 1));
        Assert.Equal(TimeSpan.FromSeconds(10), RemoteSmSource.BackoffFor(HttpStatusCode.Unauthorized, null, 2));
        Assert.Equal(TimeSpan.FromSeconds(60), RemoteSmSource.BackoffFor(HttpStatusCode.Forbidden, null, 9));
        // блокировка: ждём столько, сколько просит сервер (в разумных пределах)
        Assert.Equal(TimeSpan.FromSeconds(60), RemoteSmSource.BackoffFor(HttpStatusCode.TooManyRequests, null, 1));
        Assert.Equal(TimeSpan.FromSeconds(30), RemoteSmSource.BackoffFor(HttpStatusCode.TooManyRequests, TimeSpan.FromSeconds(30), 1));
        Assert.Equal(TimeSpan.FromSeconds(120), RemoteSmSource.BackoffFor(HttpStatusCode.TooManyRequests, TimeSpan.FromHours(5), 1));
        // обрыв связи: первые попытки — как обычно, дальше реже, но не дольше 10 с
        Assert.Null(RemoteSmSource.BackoffFor(null, null, 1));
        Assert.Equal(TimeSpan.FromSeconds(10), RemoteSmSource.BackoffFor(null, null, 50));
    }

    [Fact]
    public async Task FailedPollsRaiseTheSuggestedDelayAndASuccessResetsIt()
    {
        var ok = false;
        var h = new StubHandler(_ => ok ? Json(Tree(Now.ToUnixTimeSeconds())) : new HttpResponseMessage(HttpStatusCode.Unauthorized));
        using var src = Source(h);

        await src.UpdateAsync(CancellationToken.None);
        Assert.Equal(TimeSpan.FromSeconds(5), src.RetryAfter);
        await src.UpdateAsync(CancellationToken.None);
        Assert.Equal(TimeSpan.FromSeconds(10), src.RetryAfter);
        ok = true;
        await src.UpdateAsync(CancellationToken.None);

        Assert.True(src.Online);
        Assert.Null(src.RetryAfter);
    }

    [Fact]
    public async Task ProbeRefusesAHugeInfoResponse()
    {
        var content = new ByteArrayContent(new byte[16]);
        content.Headers.ContentLength = RemoteSmSource.MaxInfoBytes + 1L;

        var res = await RemoteSmSource.ProbeAsync("http://h:8086", "tok", CancellationToken.None,
            new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = content }));

        Assert.False(res.Ok);
        Assert.Contains("слишком большой", res.Detail);
    }

    [Fact]
    public async Task ProbeReportsServerVersionAndMachine()
    {
        var info = JsonSerializer.Serialize(new SmInfo { Version = "1.0.0", Machine = "BOX" }, SmProtocol.Json);
        var res = await RemoteSmSource.ProbeAsync("http://h:8086", "tok", CancellationToken.None, new StubHandler(_ => Json(info)));
        Assert.True(res.Ok);
        Assert.Contains("1.0.0", res.Detail);
        Assert.Contains("BOX", res.Detail);
    }

    [Fact]
    public async Task ProbeExplainsWrongTokenAndForeignServices()
    {
        var unauthorized = await RemoteSmSource.ProbeAsync("http://h:8086", "bad", CancellationToken.None, new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized)));
        Assert.False(unauthorized.Ok);
        Assert.Contains("токен", unauthorized.Detail);

        var foreign = await RemoteSmSource.ProbeAsync("http://h:8086", "t", CancellationToken.None, new StubHandler(_ => Json("<html/>")));
        Assert.False(foreign.Ok);
        Assert.Contains("не похож", foreign.Detail);

        var wrongVersion = await RemoteSmSource.ProbeAsync("http://h:8086", "t", CancellationToken.None,
            new StubHandler(_ => Json(JsonSerializer.Serialize(new SmInfo { Protocol = 9 }, SmProtocol.Json))));
        Assert.False(wrongVersion.Ok);
        Assert.Contains("версия протокола", wrongVersion.Detail);
    }
}

public class RemoteKindAndConfigTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"sm-kind-{Guid.NewGuid():N}.json");
    public void Dispose() { try { File.Delete(_path); } catch { /* не важно */ } }

    [Theory]
    [InlineData("sm", "sm")]
    [InlineData("SM", "sm")]
    [InlineData(" Sm ", "sm")]
    [InlineData("lhm", "lhm")]
    [InlineData("", "lhm")]
    [InlineData(null, "lhm")]
    [InlineData("garbage", "lhm")]
    public void KindIsNormalizedAndUnknownMeansTheOldFormat(string? raw, string expected) =>
        Assert.Equal(expected, RemoteKinds.Normalize(raw));

    [Fact]
    public void KindAndTokenSurviveSaveAndLoad()
    {
        var cfg = new AppConfig();
        cfg.Remotes.Add(new RemoteConfig { Id = "remote-1", Name = "Сервер", Url = "http://10.0.0.8:8086", Kind = "sm", Token = "tok-123" });
        ConfigService.Save(_path, cfg);

        var loaded = ConfigService.Load(_path).Remotes.Single();
        Assert.Equal("sm", loaded.Kind);
        Assert.Equal("tok-123", loaded.Token);
    }

    [Fact]
    public void ConfigFromAnOlderVersionWithoutKindIsReadAsLhm()
    {
        File.WriteAllText(_path, """{ "remotes": [ { "id": "remote-1", "name": "Old", "url": "http://10.0.0.8:8085" } ] }""");

        var loaded = ConfigService.Load(_path).Remotes.Single();

        Assert.Equal("lhm", RemoteKinds.Normalize(loaded.Kind));
        Assert.Equal("", loaded.Token);
    }
}

public sealed class RemoteManagerSmTests : IDisposable
{
    private readonly string _cfgPath = Path.Combine(Path.GetTempPath(), $"sm-test-{Guid.NewGuid():N}.json");
    private readonly AppConfig _cfg = new();
    private readonly TabRegistry _tabs;
    private readonly RemoteManagerService _mgr;
    private readonly List<(string Url, string Token)> _smProbes = new();
    private int _lhmProbes;
    private bool _tokenAccepted = true;

    public RemoteManagerSmTests()
    {
        _tabs = new TabRegistry(_cfg);
        _ = _tabs.GetOrCreateLocal();
        var broadcast = new BroadcastService(_tabs, () => new object());
        var runtime = new RuntimeInfo { Elevated = false, ConfigPath = _cfgPath };
        _mgr = new RemoteManagerService(_cfg, _tabs, broadcast, runtime,
            (_, _) => { _lhmProbes++; return Task.FromResult(new ProbeResult(true, "lhm ok")); },
            (url, token, _) =>
            {
                _smProbes.Add((url, token));
                return Task.FromResult(_tokenAccepted ? new ProbeResult(true, "SM ok") : new ProbeResult(false, "сервер отверг токен"));
            });
    }

    public void Dispose() { try { File.Delete(_cfgPath); } catch { /* не важно */ } }

    [Fact]
    public async Task SmTabIsProbedWithItsTokenAndSavedWithKindAndToken()
    {
        var (remote, err) = await _mgr.AddAsync("Srv", "10.0.0.8:8086", "sm", "  tok-123  ");

        Assert.Null(err);
        Assert.Equal("sm", remote!.Kind);
        Assert.Equal("tok-123", remote.Token);                          // пробелы по краям срезаны
        Assert.Equal(("http://10.0.0.8:8086", "tok-123"), Assert.Single(_smProbes));
        Assert.Equal(0, _lhmProbes);                                      // LHM-проверка для SM не вызывается
        Assert.Equal("sm", _mgr.KindOf(remote.Id));

        var saved = ConfigService.Load(_cfgPath).Remotes.Single();
        Assert.Equal("sm", saved.Kind);
        Assert.Equal("tok-123", saved.Token);
    }

    [Theory]
    [InlineData("   ")]
    [InlineData("")]
    [InlineData(null)]
    public async Task SmTabWithoutAKeyIsAddedWhenTheServerDoesNotNeedOne(string? token)
    {
        var (remote, err) = await _mgr.AddAsync("Srv", "http://10.0.0.8:8086", "sm", token);

        Assert.Null(err);
        Assert.Equal("sm", remote!.Kind);
        Assert.Equal("", remote.Token);
        Assert.Equal(("http://10.0.0.8:8086", ""), Assert.Single(_smProbes));      // проверка идёт без ключа
        Assert.Equal("", ConfigService.Load(_cfgPath).Remotes.Single().Token);
    }

    [Fact]
    public async Task SmTabWithoutAKeyIsRefusedWhenTheServerRequiresOne()
    {
        _tokenAccepted = false;                       // сервер ответил 401
        var (remote, err) = await _mgr.AddAsync("Srv", "http://10.0.0.8:8086", "sm", "");
        Assert.Null(remote);
        Assert.NotNull(err);
        Assert.Empty(_cfg.Remotes);
    }

    [Fact]
    public async Task RejectedTokenMeansNothingIsAdded()
    {
        _tokenAccepted = false;
        var (remote, err) = await _mgr.AddAsync("Srv", "http://10.0.0.8:8086", "sm", "wrong");
        Assert.Null(remote);
        Assert.Contains("токен", err);
        Assert.Empty(_cfg.Remotes);
        Assert.Empty(ConfigService.Load(_cfgPath).Remotes);
    }

    [Fact]
    public async Task LhmTabsKeepWorkingExactlyAsBefore_AndStoreNoToken()
    {
        var (remote, err) = await _mgr.AddAsync("Old", "http://10.0.0.9:8085", "lhm", "ignored-token");
        Assert.Null(err);
        Assert.Equal("lhm", remote!.Kind);
        Assert.Equal("", remote.Token);        // токен чужому ПО не сохраняем
        Assert.Equal(1, _lhmProbes);
        Assert.Empty(_smProbes);
    }

    [Fact]
    public async Task TokenCanBeReplacedAfterItWasChangedOnTheServer()
    {
        var (remote, _) = await _mgr.AddAsync("Srv", "http://10.0.0.8:8086", "sm", "old-token");
        _smProbes.Clear();

        var err = await _mgr.UpdateTokenAsync(remote!.Id, " new-token ");

        Assert.Null(err);
        Assert.Equal(("http://10.0.0.8:8086", "new-token"), Assert.Single(_smProbes));   // новый токен проверен до сохранения
        Assert.Equal("new-token", ConfigService.Load(_cfgPath).Remotes.Single().Token);
    }

    [Fact]
    public async Task WrongNewTokenKeepsTheOldOne()
    {
        var (remote, _) = await _mgr.AddAsync("Srv", "http://10.0.0.8:8086", "sm", "old-token");
        _tokenAccepted = false;

        var err = await _mgr.UpdateTokenAsync(remote!.Id, "typo");

        Assert.Contains("токен", err);
        Assert.Equal("old-token", ConfigService.Load(_cfgPath).Remotes.Single().Token);
    }

    [Fact]
    public async Task TokenCannotBeSetOnAThirdPartyLhmTabOrAnUnknownTab()
    {
        var (lhm, _) = await _mgr.AddAsync("Old", "http://10.0.0.9:8085");
        Assert.NotNull(await _mgr.UpdateTokenAsync(lhm!.Id, "x"));
        Assert.Equal("unknown tab", await _mgr.UpdateTokenAsync("remote-99", "x"));
        Assert.NotNull(await _mgr.UpdateTokenAsync(lhm.Id, "  "));
    }

    [Fact]
    public async Task TestEndpointUsesTheKindItIsGiven()
    {
        var sm = await _mgr.TestAsync("http://10.0.0.8:8086", "sm", "tok");
        var lhm = await _mgr.TestAsync("http://10.0.0.9:8085", "lhm", "");
        var unknown = await _mgr.TestAsync("http://10.0.0.9:8085", null, null);

        Assert.Equal("SM ok", sm.Detail);
        Assert.Equal("lhm ok", lhm.Detail);
        Assert.Equal("lhm ok", unknown.Detail);       // без типа — старое поведение
    }

    [Fact]
    public async Task KindOfLocalOrUnknownTabIsNull()
    {
        Assert.Null(_mgr.KindOf("local"));
        Assert.Null(_mgr.KindOf("remote-42"));
        await Task.CompletedTask;
    }

    // ---------- смена адреса и токена ----------

    [Fact]
    public async Task ChangingTheAddressToAnotherServerNeverSendsTheStoredToken()
    {
        var (remote, _) = await _mgr.AddAsync("Srv", "10.0.0.8:8086", "sm", "secret-1");
        _smProbes.Clear();

        var err = await _mgr.UpdateUrlAsync(remote!.Id, "http://evil.example.com:8086");

        Assert.Null(err);
        Assert.Equal(("http://evil.example.com:8086", ""), Assert.Single(_smProbes));   // новый адрес проверен БЕЗ старого ключа
        Assert.Equal("http://evil.example.com:8086", _mgr.UrlOf(remote.Id));
        Assert.Equal("", _cfg.Remotes.Single().Token);                                  // старый ключ стёрт, а не унесён на другой сервер
        Assert.Equal("", ConfigService.Load(_cfgPath).Remotes.Single().Token);
    }

    [Fact]
    public async Task MovingToAServerThatRequiresAKeyKeepsTheOldTabUntouched()
    {
        var (remote, _) = await _mgr.AddAsync("Srv", "10.0.0.8:8086", "sm", "secret-1");
        _smProbes.Clear();
        _tokenAccepted = false;                                                         // новый сервер ответил 401

        var err = await _mgr.UpdateUrlAsync(remote!.Id, "http://10.0.0.9:8086");

        Assert.NotNull(err);
        Assert.Equal(("http://10.0.0.9:8086", ""), Assert.Single(_smProbes));           // старый токен туда не ушёл
        Assert.Equal("http://10.0.0.8:8086", _mgr.UrlOf(remote.Id));
        Assert.Equal("secret-1", _cfg.Remotes.Single().Token);
    }

    [Fact]
    public async Task ChangingTheAddressTogetherWithTheTokenProbesWithTheNewTokenAndSavesBoth()
    {
        var (remote, _) = await _mgr.AddAsync("Srv", "10.0.0.8:8086", "sm", "old-token");
        _smProbes.Clear();

        var err = await _mgr.UpdateConnectionAsync(remote!.Id, "10.0.0.9:8086", "  new-token ");

        Assert.Null(err);
        Assert.Equal(("http://10.0.0.9:8086", "new-token"), Assert.Single(_smProbes));   // старый токен не участвует
        Assert.Equal("http://10.0.0.9:8086", _mgr.UrlOf(remote.Id));
        Assert.Equal("new-token", ConfigService.Load(_cfgPath).Remotes.Single().Token);
    }

    [Fact]
    public async Task ChangingOnlyThePathOfTheSameServerKeepsTheToken()
    {
        var (remote, _) = await _mgr.AddAsync("Srv", "10.0.0.8:8086", "sm", "keep-me");
        _smProbes.Clear();

        var err = await _mgr.UpdateUrlAsync(remote!.Id, "http://10.0.0.8:8086/");

        Assert.Null(err);
        Assert.Equal(("http://10.0.0.8:8086", "keep-me"), Assert.Single(_smProbes));
    }

    [Fact]
    public async Task FailedProbeOfTheNewAddressLeavesTheTabUntouched()
    {
        var (remote, _) = await _mgr.AddAsync("Srv", "10.0.0.8:8086", "sm", "old-token");
        _tokenAccepted = false;

        var err = await _mgr.UpdateConnectionAsync(remote!.Id, "10.0.0.9:8086", "wrong");

        Assert.NotNull(err);
        Assert.Equal("http://10.0.0.8:8086", _mgr.UrlOf(remote.Id));
        Assert.Equal("old-token", _cfg.Remotes.Single().Token);
    }

    [Fact]
    public async Task EditModeTestUsesTheStoredTokenOnlyForTheSameServer()
    {
        var (remote, _) = await _mgr.AddAsync("Srv", "10.0.0.8:8086", "sm", "stored");
        _smProbes.Clear();

        await _mgr.TestAsync("10.0.0.8:8086", "sm", "", default, remote!.Id);           // тот же сервер, токен не введён
        await _mgr.TestAsync("10.0.0.99:8086", "sm", "", default, remote.Id);           // другой сервер, токен не введён

        Assert.Equal(("http://10.0.0.8:8086", "stored"), _smProbes[0]);
        Assert.Equal(("http://10.0.0.99:8086", ""), _smProbes[1]);                      // сохранённый токен туда не ушёл
    }

    [Theory]
    [InlineData("http://a:8086", "http://a:8086/x", true)]
    [InlineData("http://A:8086", "http://a:8086", true)]
    [InlineData("http://a:8086", "http://a:8087", false)]
    [InlineData("http://a:8086", "https://a:8086", false)]
    [InlineData("http://a:8086", "http://b:8086", false)]
    public void SameOriginComparesSchemeHostAndPort(string a, string b, bool expected)
    {
        Assert.Equal(expected, RemoteManagerService.SameOrigin(a, b));
    }
}
