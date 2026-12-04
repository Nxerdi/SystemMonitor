using System.Net;
using Xunit;

namespace SystemMonitor.Server.Tests;

public class NetworkFilterTests
{
    private static NetworkFilter Default() => new(NetworkFilter.PrivateNetworks);

    [Theory]
    [InlineData("10.1.2.3")]
    [InlineData("172.16.0.1")]
    [InlineData("172.31.255.255")]
    [InlineData("192.168.50.7")]
    [InlineData("169.254.10.10")]
    [InlineData("100.64.0.5")]       // Tailscale / CGNAT
    [InlineData("100.127.255.255")]
    [InlineData("fd12:3456::1")]     // ULA
    [InlineData("fe80::1")]          // link-local
    public void PrivateAddressesAreAllowedByDefault(string ip) =>
        Assert.True(Default().IsAllowed(IPAddress.Parse(ip)), ip);

    [Theory]
    [InlineData("8.8.8.8")]
    [InlineData("1.1.1.1")]
    [InlineData("172.32.0.1")]       // сразу за 172.16.0.0/12
    [InlineData("100.128.0.1")]      // сразу за 100.64.0.0/10
    [InlineData("192.169.0.1")]
    [InlineData("2001:4860:4860::8888")]
    public void PublicAddressesAreRejectedEvenIfTheTokenWouldBeRight(string ip) =>
        Assert.False(Default().IsAllowed(IPAddress.Parse(ip)), ip);

    [Fact]
    public void LoopbackAndUnknownAddressAreAlwaysAllowed()
    {
        var empty = new NetworkFilter(Array.Empty<string>());
        Assert.True(empty.IsAllowed(IPAddress.Loopback));
        Assert.True(empty.IsAllowed(IPAddress.IPv6Loopback));
        Assert.True(empty.IsAllowed(null));     // тестовый хост не знает адреса клиента
        Assert.False(empty.IsAllowed(IPAddress.Parse("192.168.1.1")));
    }

    [Fact]
    public void Ipv4MappedIpv6AddressesAreJudgedAsIpv4()
    {
        // Kestrel на двухстековом сокете отдаёт IPv4-клиента как ::ffff:a.b.c.d
        Assert.True(Default().IsAllowed(IPAddress.Parse("::ffff:192.168.1.20")));
        Assert.False(Default().IsAllowed(IPAddress.Parse("::ffff:8.8.8.8")));
    }

    [Fact]
    public void SingleHostAndCustomPrefixAreSupported()
    {
        var f = new NetworkFilter(["203.0.113.7", "198.51.100.0/24"]);
        Assert.True(f.IsAllowed(IPAddress.Parse("203.0.113.7")));
        Assert.False(f.IsAllowed(IPAddress.Parse("203.0.113.8")));
        Assert.True(f.IsAllowed(IPAddress.Parse("198.51.100.200")));
        Assert.False(f.IsAllowed(IPAddress.Parse("198.51.101.1")));
    }

    [Fact]
    public void NonByteAlignedPrefixesAreExact()
    {
        var f = new NetworkFilter(["10.0.0.0/9"]);       // 10.0.0.0 – 10.127.255.255
        Assert.True(f.IsAllowed(IPAddress.Parse("10.127.255.255")));
        Assert.False(f.IsAllowed(IPAddress.Parse("10.128.0.0")));
    }

    [Fact]
    public void TyposInTheConfigAreReportedInsteadOfSilentlyClosingAccess()
    {
        var bad = NetworkFilter.Invalid(["192.168.0.0/16", "192.168.0.0/33", "not-an-ip", "10.0.0.0/x", "", "fd00::/129"]);
        Assert.Equal(new[] { "192.168.0.0/33", "not-an-ip", "10.0.0.0/x", "", "fd00::/129" }, bad);
    }
}

public class TokenAuthTests
{
    [Fact]
    public void OnlyTheExactTokenMatches()
    {
        Assert.True(TokenAuth.Matches("abc-123", "abc-123"));
        Assert.False(TokenAuth.Matches("abc-124", "abc-123"));
        Assert.False(TokenAuth.Matches("abc-12", "abc-123"));
        Assert.False(TokenAuth.Matches("ABC-123", "abc-123"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void EmptyProvidedTokenNeverMatches(string? provided) => Assert.False(TokenAuth.Matches(provided, "abc"));

    [Fact]
    public void EmptyExpectedTokenNeverMatchesAnything()
    {
        // сервер без токена не должен пускать «пустой токен» как верный
        Assert.False(TokenAuth.Matches("", ""));
        Assert.False(TokenAuth.Matches("x", ""));
    }

    [Theory]
    [InlineData("Bearer tok", "tok")]
    [InlineData("bearer tok", "tok")]
    [InlineData("BEARER   tok  ", "tok")]
    [InlineData("Basic dXNlcjpwYXNz", null)]
    [InlineData("tok", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void BearerHeaderIsParsedCaseInsensitively(string? header, string? expected) =>
        Assert.Equal(expected, TokenAuth.ParseBearer(header));
}

public class AuthThrottleTests
{
    private sealed class Clock { public DateTimeOffset Now = new(2026, 10, 5, 12, 0, 0, TimeSpan.Zero); }

    [Fact]
    public void BlocksAfterTheLimitAndUnblocksWhenTheWindowPasses()
    {
        var clock = new Clock();
        var t = new AuthThrottle(maxFailures: 3, window: TimeSpan.FromMinutes(1), clock: () => clock.Now);
        for (var i = 0; i < 2; i++) t.Failure("1.2.3.4");
        Assert.False(t.IsBlocked("1.2.3.4"));
        t.Failure("1.2.3.4");
        Assert.True(t.IsBlocked("1.2.3.4"));

        clock.Now += TimeSpan.FromSeconds(61);
        Assert.False(t.IsBlocked("1.2.3.4"));
    }

    [Fact]
    public void AddressesAreIndependent()
    {
        var t = new AuthThrottle(maxFailures: 2);
        t.Failure("a"); t.Failure("a");
        Assert.True(t.IsBlocked("a"));
        Assert.False(t.IsBlocked("b"));
    }

    [Fact]
    public void AttemptIsReservedBeforeTheTokenIsCheckedSoParallelGuessesCannotExceedTheLimit()
    {
        var t = new AuthThrottle(maxFailures: 3);

        // N «одновременных» запросов: каждый резервирует попытку ДО проверки токена, четвёртый уже не проходит
        Assert.True(t.TryBegin("a"));
        Assert.True(t.TryBegin("a"));
        Assert.True(t.TryBegin("a"));
        Assert.False(t.TryBegin("a"));
        Assert.True(t.IsBlocked("a"));
    }

    [Fact]
    public void SuccessReleasesOnlyItsOwnAttemptAndDoesNotWipeEarlierFailures()
    {
        var t = new AuthThrottle(maxFailures: 3);
        t.Failure("nat"); t.Failure("nat");           // сосед по NAT подбирает токен
        Assert.True(t.TryBegin("nat"));              // настоящий клиент с верным токеном: резерв…
        t.Success("nat");                            // …снят, но два чужих промаха остались

        Assert.False(t.IsBlocked("nat"));
        Assert.True(t.TryBegin("nat"));              // третья неудача — и адрес заблокирован
        Assert.True(t.IsBlocked("nat"));
    }

    [Fact]
    public void ClientWithAValidTokenNeverAccumulatesFailures()
    {
        var t = new AuthThrottle(maxFailures: 3);
        for (var i = 0; i < 50; i++)
        {
            Assert.True(t.TryBegin("ok"));
            t.Success("ok");
        }
        Assert.False(t.IsBlocked("ok"));
        Assert.Equal(0, t.Count);                    // запись адреса не копится
    }

    [Theory]
    [InlineData("203.0.113.7", "203.0.113.7")]
    [InlineData("::ffff:203.0.113.7", "203.0.113.7")]
    [InlineData("fe80::1:2:3:4", "fe80::/64")]
    [InlineData("fe80::aaaa:bbbb:cccc:dddd", "fe80::/64")]
    [InlineData("fd12:3456:789a:1::5", "fd12:3456:789a:1::/64")]
    public void KeysCollapseIpv6IntoItsOwnPrefixAndUnwrapMappedIpv4(string ip, string expected)
    {
        var key = AuthThrottle.KeyFor(System.Net.IPAddress.Parse(ip));
        Assert.Equal(expected, key);
    }

    [Fact]
    public void AddressesFromOneIpv6PrefixShareTheSameLimit()
    {
        var t = new AuthThrottle(maxFailures: 2);
        var a = AuthThrottle.KeyFor(System.Net.IPAddress.Parse("fd00:1:2:3::1"));
        var b = AuthThrottle.KeyFor(System.Net.IPAddress.Parse("fd00:1:2:3:ffff::99"));

        t.Failure(a); t.Failure(b);

        Assert.True(t.IsBlocked(a));
        Assert.True(t.IsBlocked(b));                 // смена адреса внутри /64 не обнуляет счётчик
    }

    [Fact]
    public void UnknownAddressHasItsOwnKey()
    {
        Assert.Equal("local", AuthThrottle.KeyFor(null));
    }

    [Fact]
    public void MemoryIsBoundedWhenManyDistinctAddressesTryTheToken()
    {
        var t = new AuthThrottle(maxFailures: 10);
        for (var i = 0; i < AuthThrottle.MaxKeys + 700; i++) t.Failure("10.1." + (i / 256) + "." + (i % 256) + "#" + i);

        Assert.True(t.Count <= AuthThrottle.MaxKeys);
    }

    [Fact]
    public void OldFailuresSlideOutOfTheWindowOneByOne()
    {
        var clock = new Clock();
        var t = new AuthThrottle(maxFailures: 3, window: TimeSpan.FromSeconds(60), clock: () => clock.Now);
        t.Failure("x");                       // 0 с
        clock.Now += TimeSpan.FromSeconds(40);
        t.Failure("x"); t.Failure("x");       // 40 с
        Assert.True(t.IsBlocked("x"));
        clock.Now += TimeSpan.FromSeconds(30); // 70 с: первая неудача вышла из окна
        Assert.False(t.IsBlocked("x"));
    }
}
