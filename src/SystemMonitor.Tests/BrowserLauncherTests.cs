using Xunit;

namespace SystemMonitor.Tests;

/// BrowserLauncher отдаёт ссылку в ShellExecute из процесса администратора: допустимы только http/https.
public class BrowserLauncherTests
{
    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData(@"file:///C:/Windows/System32/calc.exe", false)]
    [InlineData(@"ms-msdt:/id PCWDiagnostic", false)]
    [InlineData(@"javascript:alert(1)", false)]
    [InlineData(@"ftp://example.com/x", false)]
    [InlineData(@"C:\Windows\notepad.exe", false)]
    [InlineData(@"\\evil\share\a.exe", false)]
    [InlineData("foo/bar", false)]
    [InlineData("http://", false)]
    [InlineData("http://127.0.0.1:8080/", true)]
    [InlineData("https://example.com/a?b=1", true)]
    [InlineData("HTTP://LOCALHOST:8080/", true)]
    public void IsAllowedUrl(string? url, bool expected)
    {
        Assert.Equal(expected, BrowserLauncher.IsAllowedUrl(url));
    }
}
