using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace SystemMonitor.Linux.Tests;

public sealed class AuthenticatedLinuxFactory() : LinuxAppFactory(true);

[Collection("env")]
public sealed class CentralWebAuthTests : IClassFixture<AuthenticatedLinuxFactory>
{
    private readonly AuthenticatedLinuxFactory _factory;
    public CentralWebAuthTests(AuthenticatedLinuxFactory factory) => _factory = factory;
    [Fact]
    public void RequiredAuthenticationFailsClosedWhenCredentialFileIsMissing()
    {
        using var dir = new TempDir();
        using var env = new EnvScope().Set("SM_CENTRAL_AUTH_REQUIRED", "1").Set("SM_CENTRAL_AUTH_FILE", Path.Combine(dir.Path, "missing.json"));
        Assert.Throws<FileNotFoundException>(() => SystemMonitor.Central.CentralWebAuth.Configure(new Microsoft.Extensions.DependencyInjection.ServiceCollection()));
    }
    [Fact]
    public async Task UnauthenticatedBrowserGetsVisibleLoginAndApisStayPrivate()
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var root = await client.GetAsync("/"); Assert.Equal(HttpStatusCode.Redirect, root.StatusCode); Assert.Equal("/login", root.Headers.Location!.ToString());
        var login = await client.GetAsync("/login"); Assert.Equal(HttpStatusCode.OK, login.StatusCode); Assert.Contains("Вход в панель", await login.Content.ReadAsStringAsync());
        Assert.Empty(login.Headers.WwwAuthenticate);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/central")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/central/telegram")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync("/api/central/telegram/check", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/config")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
    }
    [Fact]
    public async Task FormLoginSetsProtectedCookieAndLogoutRevokesItInBrowser()
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var invalid = await client.PostAsync("/auth/login", new FormUrlEncodedContent(new Dictionary<string, string> { ["username"] = "tester", ["password"] = "wrong" }));
        Assert.Equal(HttpStatusCode.Unauthorized, invalid.StatusCode); Assert.Contains("Неверный", await invalid.Content.ReadAsStringAsync());
        var good = await client.PostAsync("/auth/login", new FormUrlEncodedContent(new Dictionary<string, string> { ["username"] = "tester", ["password"] = "test-password", ["remember"] = "on" }));
        Assert.Equal(HttpStatusCode.Redirect, good.StatusCode);
        var cookie = good.Headers.GetValues("Set-Cookie").Single(); Assert.Contains("httponly", cookie); Assert.Contains("samesite=strict", cookie); Assert.Contains("expires=", cookie);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/central")).StatusCode);
        await client.PostAsync("/auth/logout", new StringContent(""));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/central")).StatusCode);
    }
}
