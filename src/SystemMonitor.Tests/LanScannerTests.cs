using System.Net;
using System.Text;
using System.Text.Json;
using SystemMonitor.Hardware;
using SystemMonitor.Services;
using Xunit;

namespace SystemMonitor.Tests;

public class LanScannerPureTests
{
    private static IPAddress Ip(string s) => IPAddress.Parse(s);

    [Theory]
    [InlineData("10.1.2.3", true)]
    [InlineData("172.16.0.1", true)]
    [InlineData("172.31.255.254", true)]
    [InlineData("172.32.0.1", false)]
    [InlineData("172.15.255.255", false)]
    [InlineData("192.168.1.1", true)]
    [InlineData("192.169.0.1", false)]
    [InlineData("100.64.0.1", true)]
    [InlineData("100.127.255.254", true)]
    [InlineData("100.128.0.1", false)]
    [InlineData("100.63.255.255", false)]
    [InlineData("8.8.8.8", false)]
    [InlineData("169.254.1.1", false)]       // link-local не сканируем
    [InlineData("127.0.0.1", false)]
    [InlineData("224.0.0.1", false)]
    public void OnlyThePrivateRangesAreScannable(string ip, bool expected) =>
        Assert.Equal(expected, LanScanner.IsScannable(LanScanner.ToUInt(Ip(ip))));

    [Fact]
    public void AddressConversionRoundTrips()
    {
        Assert.Equal(0xC0A80232u, LanScanner.ToUInt(Ip("192.168.2.50")));
        Assert.Equal(Ip("10.0.255.1"), LanScanner.ToIp(LanScanner.ToUInt(Ip("10.0.255.1"))));
    }

    [Fact]
    public void BroadSubnetsShrinkToTheAddressesOwn24()
    {
        var ranges = LanScanner.LocalRanges([(Ip("192.168.2.50"), 16)]);
        Assert.Equal("192.168.2.0/24", Assert.Single(ranges).ToString());

        Assert.Equal("10.1.2.0/24", Assert.Single(LanScanner.LocalRanges([(Ip("10.1.2.3"), 8)])).ToString());
    }

    [Fact]
    public void SmallSubnetsAreKeptAsTheyAre()
    {
        Assert.Equal("192.168.2.64/26", Assert.Single(LanScanner.LocalRanges([(Ip("192.168.2.70"), 26)])).ToString());
        Assert.Equal("192.168.2.0/24", Assert.Single(LanScanner.LocalRanges([(Ip("192.168.2.70"), 24)])).ToString());
    }

    [Fact]
    public void PublicLinkLocalTinyAndNonIpv4InterfacesAreIgnored()
    {
        var ranges = LanScanner.LocalRanges(
        [
            (Ip("8.8.8.8"), 24), (Ip("169.254.10.1"), 16), (Ip("192.168.1.1"), 31), (Ip("192.168.1.2"), 32),
            (Ip("192.168.1.3"), 4), (Ip("fd00::1"), 64)
        ]);
        Assert.Empty(ranges);
    }

    [Fact]
    public void DuplicateAndOverlappingSubnetsAreMerged()
    {
        var twice = LanScanner.LocalRanges([(Ip("192.168.2.5"), 24), (Ip("192.168.2.77"), 24)]);
        Assert.Single(twice);

        var small = (Ip("192.168.2.70"), 26);
        var wide = (Ip("192.168.2.5"), 24);
        Assert.Equal("192.168.2.0/24", Assert.Single(LanScanner.LocalRanges([small, wide])).ToString());
        Assert.Equal("192.168.2.0/24", Assert.Single(LanScanner.LocalRanges([wide, small])).ToString());

        var two = LanScanner.LocalRanges([(Ip("192.168.2.5"), 24), (Ip("10.0.0.5"), 24)]);
        Assert.Equal(["10.0.0.0/24", "192.168.2.0/24"], two.Select(r => r.ToString()));
    }

    private static List<uint> Hosts(string cidr, IEnumerable<string>? exclude = null, int cap = LanScanner.MaxHosts)
    {
        Assert.True(LanScanner.TryParseRange(cidr, out var range, out _));
        return LanScanner.Hosts([range], (exclude ?? []).Select(e => LanScanner.ToUInt(Ip(e))).ToHashSet(), cap);
    }

    [Fact]
    public void ASlash24HasTwoHundredFiftyFourHostsWithoutNetworkAndBroadcast()
    {
        var hosts = Hosts("192.168.2.0/24");
        Assert.Equal(254, hosts.Count);
        Assert.Equal("192.168.2.1", LanScanner.ToIp(hosts.First()).ToString());
        Assert.Equal("192.168.2.254", LanScanner.ToIp(hosts.Last()).ToString());
        Assert.DoesNotContain(LanScanner.ToUInt(Ip("192.168.2.0")), hosts);
        Assert.DoesNotContain(LanScanner.ToUInt(Ip("192.168.2.255")), hosts);
    }

    [Fact]
    public void OwnAddressesAreNotProbed() =>
        Assert.DoesNotContain(LanScanner.ToUInt(Ip("192.168.2.10")), Hosts("192.168.2.0/24", ["192.168.2.10"]));

    [Fact]
    public void TheHostCountIsCapped() => Assert.Equal(10, Hosts("192.168.2.0/24", cap: 10).Count);

    [Fact]
    public void ASlash22FitsExactlyUnderTheCap() => Assert.Equal(1022, Hosts("10.0.0.0/22").Count);

    [Fact]
    public void SingleHostAndPairRangesKeepAllTheirAddresses()
    {
        Assert.Equal(1, Hosts("10.0.0.5").Count);
        Assert.Equal(1, Hosts("10.0.0.5/32").Count);
        Assert.Equal(2, Hosts("10.0.0.4/31").Count);
        Assert.Equal(2, Hosts("10.0.0.4/30").Count);       // /30: .5 и .6, без адреса сети и широковещательного
    }

    [Fact]
    public void OverlappingRangesDoNotProbeAnAddressTwice()
    {
        Assert.True(LanScanner.TryParseRange("192.168.2.0/24", out var a, out _));
        Assert.True(LanScanner.TryParseRange("192.168.2.0/25", out var b, out _));
        Assert.Equal(254, LanScanner.Hosts([a, b], new HashSet<uint>()).Count);
    }

    [Theory]
    [InlineData("192.168.2.0/24", "192.168.2.0/24")]
    [InlineData("192.168.2.77/24", "192.168.2.0/24")]     // адрес внутри сети нормализуется
    [InlineData("  10.0.0.9  ", "10.0.0.9/32")]            // одиночный адрес
    [InlineData("172.16.4.0/22", "172.16.4.0/22")]
    [InlineData("100.100.1.0/24", "100.100.1.0/24")]
    public void ValidRangesAreAcceptedAndNormalized(string text, string expected)
    {
        Assert.True(LanScanner.TryParseRange(text, out var range, out var error), error);
        Assert.Equal(expected, range.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("abc")]
    [InlineData("192.168.1/24")]              // короткая запись IPAddress.TryParse принимает, нам она не нужна
    [InlineData("192.168.1.0/33")]
    [InlineData("192.168.1.0/x")]
    [InlineData("192.168.1.0/24/5")]
    [InlineData("::1")]
    [InlineData("fd00::/64")]
    [InlineData("192.168.0.0/21")]            // больше /22
    [InlineData("10.0.0.0/8")]
    [InlineData("0.0.0.0/0")]
    public void MalformedOrTooBigRangesAreRejectedWithAnExplanation(string? text)
    {
        Assert.False(LanScanner.TryParseRange(text, out _, out var error));
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Theory]
    [InlineData("8.8.8.0/24")]
    [InlineData("1.1.1.1")]
    [InlineData("169.254.1.0/24")]
    [InlineData("127.0.0.0/24")]
    [InlineData("172.32.0.0/24")]
    [InlineData("192.169.0.0/24")]
    [InlineData("100.128.0.0/24")]
    public void PublicRangesCanNeverBeScanned(string text)
    {
        Assert.False(LanScanner.TryParseRange(text, out _, out var error));
        Assert.Contains("частных", error);
    }

    [Theory]
    [InlineData(null, true, 8086)]
    [InlineData(9100, true, 9100)]
    [InlineData(1, true, 1)]
    [InlineData(65535, true, 65535)]
    [InlineData(0, false, 0)]
    [InlineData(65536, false, 65536)]
    [InlineData(-5, false, -5)]
    public void PortDefaultsTo8086AndIsValidated(int? port, bool ok, int expected)
    {
        Assert.Equal(ok, LanScanner.TryParsePort(port, out var value, out var error));
        Assert.Equal(expected, value);
        Assert.Equal(ok, error == "");
    }

    [Fact]
    public void ServerStringsAreCleanedBeforeTheyReachTheUi()
    {
        Assert.Equal("Example-Remote", LanScanner.Clean("  Example-Remote\r\n\t", 64));
        Assert.Equal("ab", LanScanner.Clean("a\u0000b\u001b", 64));
        Assert.Equal(64, LanScanner.Clean(new string('x', 500), 64).Length);
        Assert.Equal("", LanScanner.Clean(null, 64));
    }

    [Fact]
    public void TheDefaultHttpHandlerFollowsNoRedirectsAndIgnoresTheSystemProxy()
    {
        using var handler = new LanScanner.ScanEnvironment().CreateHandler();
        var sockets = Assert.IsType<SocketsHttpHandler>(handler);
        Assert.False(sockets.AllowAutoRedirect);
        Assert.False(sockets.UseProxy);
    }
}

// Gate у сканера один на процесс: поиски в тестах идут строго по очереди (xunit не запускает тесты одного класса параллельно)
public class LanScannerScanTests
{
    private static IPAddress Ip(string s) => IPAddress.Parse(s);

    private sealed class Net : HttpMessageHandler
    {
        public Dictionary<string, Func<HttpResponseMessage>> Hosts { get; } = new();
        public List<Uri> Requests { get; } = new();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            lock (Requests) Requests.Add(request.RequestUri!);
            if (Hosts.TryGetValue(request.RequestUri!.Host, out var make)) return Task.FromResult(make());
            return Task.FromException<HttpResponseMessage>(new HttpRequestException("нет маршрута"));
        }
    }

    private static HttpResponseMessage Discover(string machine, bool auth = false, string server = "SystemMonitor.Server",
        int protocol = 1, string version = "1.1.0") =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(
                new SmDiscover { Protocol = protocol, Server = server, Version = version, Machine = machine, AuthRequired = auth }, SmProtocol.Json),
                Encoding.UTF8, "application/json")
        };

    private static LanScanner.ScanEnvironment Env(Net net, IEnumerable<string> open, string own = "192.168.2.10",
        Func<IPAddress, int, CancellationToken, Task<bool>>? tcp = null, TimeSpan? deadline = null, int concurrency = 64,
        (string, int)[]? interfaces = null)
    {
        var openSet = open.Select(Ip).ToHashSet();
        return new LanScanner.ScanEnvironment
        {
            LocalInterfaces = () => (interfaces ?? [(own, 24)]).Select(i => (Ip(i.Item1), i.Item2)).ToList(),
            TcpProbe = tcp ?? ((ip, _, _) => Task.FromResult(openSet.Contains(ip))),
            CreateHandler = () => net,
            Deadline = deadline ?? TimeSpan.FromSeconds(20),
            MaxConcurrency = concurrency
        };
    }

    [Fact]
    public async Task FindsTheServersOfTheLocalSubnetSortedByAddress()
    {
        var net = new Net();
        net.Hosts["192.168.2.100"] = () => Discover("Example-Remote");
        net.Hosts["192.168.2.9"] = () => Discover("nas", auth: true, server: "sm-server-linux", version: "1.1.0");
        net.Hosts["192.168.2.60"] = () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>router</html>") };

        var res = await LanScanner.ScanAsync(null, null, CancellationToken.None,
            Env(net, ["192.168.2.100", "192.168.2.9", "192.168.2.60", "192.168.2.200"]));

        Assert.Equal(["192.168.2.0/24"], res.Ranges);
        Assert.Equal(253, res.Scanned);                                            // 254 адресов минус свой
        Assert.False(res.TimedOut);
        Assert.Equal(["192.168.2.9", "192.168.2.100"], res.Found.Select(f => f.Host));   // 9 раньше 100: порядок числовой
        var nas = res.Found[0];
        Assert.Equal("http://192.168.2.9:8086", nas.Url);
        Assert.Equal(8086, nas.Port);
        Assert.Equal("nas", nas.Machine);
        Assert.Equal("sm-server-linux", nas.Server);
        Assert.True(nas.AuthRequired);
        Assert.False(res.Found[1].AuthRequired);
        Assert.Equal("Example-Remote", res.Found[1].Machine);
        Assert.DoesNotContain(res.Found, f => f.Host == "192.168.2.200");        // порт открыт, но SM-server там нет
    }

    [Fact]
    public async Task OnlyHostsWithAnOpenPortAreAskedForDiscover()
    {
        var net = new Net();
        net.Hosts["192.168.2.50"] = () => Discover("A");

        await LanScanner.ScanAsync(null, null, CancellationToken.None, Env(net, ["192.168.2.50"]));

        var request = Assert.Single(net.Requests);
        Assert.Equal("http://192.168.2.50:8086/api/v1/discover", request.ToString());
    }

    [Fact]
    public async Task TheRequestedPortIsUsedForBothTheProbeAndTheHttpRequest()
    {
        var net = new Net();
        net.Hosts["192.168.2.50"] = () => Discover("A");
        var ports = new List<int>();
        var env = Env(net, [], tcp: (ip, port, _) => { lock (ports) ports.Add(port); return Task.FromResult(ip.ToString() == "192.168.2.50"); });

        var res = await LanScanner.ScanAsync(9100, null, CancellationToken.None, env);

        Assert.All(ports, p => Assert.Equal(9100, p));
        Assert.Equal("http://192.168.2.50:9100", Assert.Single(res.Found).Url);
    }

    [Fact]
    public async Task ImpostorsAndBrokenAnswersAreIgnored()
    {
        var net = new Net();
        net.Hosts["192.168.2.11"] = () => Discover("wrong-protocol", protocol: 9);
        net.Hosts["192.168.2.12"] = () => Discover("nginx", server: "nginx");
        net.Hosts["192.168.2.13"] = () => new HttpResponseMessage(HttpStatusCode.InternalServerError);
        net.Hosts["192.168.2.14"] = () => new HttpResponseMessage(HttpStatusCode.Found) { Headers = { Location = new Uri("http://evil.example/") } };
        net.Hosts["192.168.2.15"] = () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{ не json") };
        net.Hosts["192.168.2.16"] = () => throw new InvalidOperationException("хост сломался");
        net.Hosts["192.168.2.17"] = () => Discover("good");
        var big = new ByteArrayContent(new byte[16]);
        big.Headers.ContentLength = LanScanner.MaxDiscoverBytes + 1L;
        net.Hosts["192.168.2.18"] = () => new HttpResponseMessage(HttpStatusCode.OK) { Content = big };

        var res = await LanScanner.ScanAsync(null, null, CancellationToken.None,
            Env(net, Enumerable.Range(11, 8).Select(i => "192.168.2." + i)));

        Assert.Equal("192.168.2.17", Assert.Single(res.Found).Host);
    }

    [Fact]
    public async Task AFailingProbeOfOneHostDoesNotStopTheScan()
    {
        var net = new Net();
        net.Hosts["192.168.2.50"] = () => Discover("ok");
        var env = Env(net, [], tcp: (ip, _, _) =>
            ip.ToString() switch
            {
                "192.168.2.20" => throw new System.Net.Sockets.SocketException(10061),
                "192.168.2.21" => throw new InvalidOperationException("странная ошибка"),
                "192.168.2.50" => Task.FromResult(true),
                _ => Task.FromResult(false)
            });

        var res = await LanScanner.ScanAsync(null, null, CancellationToken.None, env);

        Assert.Equal("192.168.2.50", Assert.Single(res.Found).Host);
    }

    [Fact]
    public async Task ServerTextIsSanitized()
    {
        var net = new Net();
        net.Hosts["192.168.2.50"] = () => Discover("PC\u0007\r\n" + new string('x', 200), version: "1.\u00001");

        var res = await LanScanner.ScanAsync(null, null, CancellationToken.None, Env(net, ["192.168.2.50"]));

        var found = Assert.Single(res.Found);
        Assert.Equal(64, found.Machine.Length);
        Assert.DoesNotContain(found.Machine, c => char.IsControl(c));
        Assert.Equal("1.1", found.Version);
    }

    [Fact]
    public async Task AnEmptyMachineNameFallsBackToTheAddress()
    {
        var net = new Net();
        net.Hosts["192.168.2.50"] = () => Discover("   ");
        var res = await LanScanner.ScanAsync(null, null, CancellationToken.None, Env(net, ["192.168.2.50"]));
        Assert.Equal("192.168.2.50", Assert.Single(res.Found).Machine);
    }

    [Fact]
    public async Task ACustomRangeReplacesTheInterfaceSubnetsAndNeverTouchesOtherAddresses()
    {
        var net = new Net();
        net.Hosts["10.5.5.1"] = () => Discover("far");
        var probed = new List<string>();
        var env = Env(net, [], tcp: (ip, _, _) => { lock (probed) probed.Add(ip.ToString()); return Task.FromResult(true); });

        var res = await LanScanner.ScanAsync(null, "10.5.5.0/30", CancellationToken.None, env);

        Assert.Equal(["10.5.5.0/30"], res.Ranges);
        Assert.Equal(["10.5.5.1", "10.5.5.2"], probed.OrderBy(p => p));
        Assert.Equal(2, res.Scanned);
        Assert.Equal("10.5.5.1", Assert.Single(res.Found).Host);
    }

    [Fact]
    public async Task AtMostTheConfiguredNumberOfProbesRunAtOnce()
    {
        var net = new Net();
        var current = 0;
        var peak = 0;
        var env = Env(net, [], concurrency: 4, tcp: async (_, _, ct) =>
        {
            var now = Interlocked.Increment(ref current);
            lock (net) peak = Math.Max(peak, now);
            await Task.Delay(5, ct);
            Interlocked.Decrement(ref current);
            return false;
        });

        await LanScanner.ScanAsync(null, "192.168.2.0/26", CancellationToken.None, env);

        Assert.InRange(peak, 2, 4);
    }

    [Fact]
    public async Task ADeadlineEndsTheScanWithWhatWasFoundSoFar()
    {
        var net = new Net();
        net.Hosts["192.168.2.50"] = () => Discover("quick");
        var env = Env(net, [], deadline: TimeSpan.FromMilliseconds(300), tcp: async (ip, _, ct) =>
        {
            if (ip.ToString() == "192.168.2.50") return true;
            await Task.Delay(Timeout.Infinite, ct);           // зависший хост
            return false;
        });

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var res = await LanScanner.ScanAsync(null, null, CancellationToken.None, env);

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), watch.Elapsed.ToString());
        Assert.True(res.TimedOut);
        Assert.Equal("192.168.2.50", Assert.Single(res.Found).Host);
    }

    [Fact]
    public async Task CancellationByTheCallerIsPropagated()
    {
        using var cts = new CancellationTokenSource();
        var env = Env(new Net(), [], tcp: async (_, _, ct) =>
        {
            cts.Cancel();
            await Task.Delay(Timeout.Infinite, ct);
            return false;
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => LanScanner.ScanAsync(null, null, cts.Token, env));
    }

    [Fact]
    public async Task OnlyOneScanRunsAtATime_AndTheGateIsReleasedAfterwards()
    {
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var env = Env(new Net(), [], tcp: async (_, _, _) =>
        {
            started.TrySetResult(true);
            await release.Task;
            return false;
        });

        var first = LanScanner.ScanAsync(null, "192.168.2.0/30", CancellationToken.None, env);
        await started.Task;

        await Assert.ThrowsAsync<ScanBusyException>(() =>
            LanScanner.ScanAsync(null, "192.168.2.0/30", CancellationToken.None, Env(new Net(), [])));

        release.SetResult(true);
        await first;
        // после окончания можно искать снова, в том числе после неудачного поиска
        await LanScanner.ScanAsync(null, "192.168.2.0/30", CancellationToken.None, Env(new Net(), []));
        await Assert.ThrowsAsync<ScanRequestException>(() => LanScanner.ScanAsync(0, null, CancellationToken.None, Env(new Net(), [])));
        await LanScanner.ScanAsync(null, "192.168.2.0/30", CancellationToken.None, Env(new Net(), []));
    }

    [Fact]
    public async Task BadArgumentsAreRefusedBeforeAnyNetworkAccess()
    {
        var touched = false;
        var env = Env(new Net(), [], tcp: (_, _, _) => { touched = true; return Task.FromResult(false); });

        var port = await Assert.ThrowsAsync<ScanRequestException>(() => LanScanner.ScanAsync(70000, null, CancellationToken.None, env));
        Assert.Contains("Порт", port.Message);
        var range = await Assert.ThrowsAsync<ScanRequestException>(() => LanScanner.ScanAsync(null, "8.8.8.0/24", CancellationToken.None, env));
        Assert.Contains("частных", range.Message);
        Assert.False(touched);
    }

    [Fact]
    public async Task WithoutAPrivateNetworkAndWithoutARangeTheUserIsToldWhatToDo()
    {
        var env = Env(new Net(), [], interfaces: [("8.8.4.4", 24), ("169.254.3.4", 16)]);

        var ex = await Assert.ThrowsAsync<ScanRequestException>(() => LanScanner.ScanAsync(null, null, CancellationToken.None, env));

        Assert.Contains("диапазон", ex.Message);
    }

    [Fact]
    public async Task SeveralInterfacesAreAllScanned()
    {
        var net = new Net();
        net.Hosts["10.0.0.7"] = () => Discover("wired");
        net.Hosts["192.168.50.3"] = () => Discover("wifi");

        var res = await LanScanner.ScanAsync(null, null, CancellationToken.None,
            Env(net, ["10.0.0.7", "192.168.50.3"], interfaces: [("10.0.0.20", 24), ("192.168.50.20", 24)]));

        Assert.Equal(["10.0.0.0/24", "192.168.50.0/24"], res.Ranges);
        Assert.Equal(["10.0.0.7", "192.168.50.3"], res.Found.Select(f => f.Host));
        Assert.Equal(2 * 253, res.Scanned);
    }
}
