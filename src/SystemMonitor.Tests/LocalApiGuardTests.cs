using Microsoft.AspNetCore.Http;
using SystemMonitor.Api;
using Xunit;

namespace SystemMonitor.Tests;

/// <summary>Защита локального API от чужих страниц: DNS-ребиндинг (чужой Host) и кросс-сайтовые запросы (чужой Origin).</summary>
public class LocalApiGuardTests
{
    [Theory]
    [InlineData("localhost:8080")]
    [InlineData("LOCALHOST:8080")]
    [InlineData("127.0.0.1:8080")]
    [InlineData("[::1]:8080")]
    [InlineData("app.localhost:8080")]
    public void LocalAddressesAreAcceptedWhenListeningOnLoopback(string host)
    {
        Assert.True(LocalApiGuard.Check(new HostString(host), "", allowAnyIpLiteral: false).Ok);
    }

    [Theory]
    [InlineData("evil.example.com")]
    [InlineData("evil.example.com:8080")]
    [InlineData("127.0.0.1.evil.example.com")]      // имя, начинающееся как адрес
    [InlineData("localhost.evil.example.com")]
    [InlineData("192.168.1.5:8080")]                // чужой IP, пока приложение слушает только loopback
    [InlineData("")]
    public void ForeignHostsAreRefusedWhenListeningOnLoopback(string host)
    {
        Assert.False(LocalApiGuard.Check(new HostString(host), "", allowAnyIpLiteral: false).Ok);
    }

    [Fact]
    public void WhenListeningOnTheNetworkIpAddressesAndTheMachineNameAreAcceptedButNotOtherNames()
    {
        Assert.True(LocalApiGuard.Check(new HostString("192.168.1.5:8080"), "", allowAnyIpLiteral: true).Ok);
        Assert.True(LocalApiGuard.Check(new HostString(Environment.MachineName + ":8080"), "", allowAnyIpLiteral: true).Ok);
        // ребиндинг возможен только через имя: произвольное имя не принимаем и здесь
        Assert.False(LocalApiGuard.Check(new HostString("evil.example.com:8080"), "", allowAnyIpLiteral: true).Ok);
    }

    [Theory]
    [InlineData("http://127.0.0.1:8080", "127.0.0.1:8080", true)]
    [InlineData("http://localhost:8080", "localhost:8080", true)]
    [InlineData("http://localhost", "localhost", true)]                       // порт по умолчанию
    [InlineData("http://evil.example.com", "127.0.0.1:8080", false)]
    [InlineData("http://127.0.0.1:9999", "127.0.0.1:8080", false)]            // другой порт — другой источник
    [InlineData("http://localhost:8080", "127.0.0.1:8080", false)]            // localhost и 127.0.0.1 — разные источники
    [InlineData("null", "127.0.0.1:8080", false)]                             // песочница/файл
    [InlineData("file:///x", "127.0.0.1:8080", false)]
    public void OriginMustMatchHost(string origin, string host, bool expected)
    {
        Assert.Equal(expected, LocalApiGuard.Check(new HostString(host), origin, allowAnyIpLiteral: false).Ok);
    }

    [Fact]
    public void RequestsWithoutOriginPass()
    {
        // curl, тесты и обычные GET самого фронтенда не несут Origin; подделать такой запрос из страницы нельзя
        Assert.True(LocalApiGuard.Check(new HostString("127.0.0.1:8080"), "", allowAnyIpLiteral: false).Ok);
    }
}
