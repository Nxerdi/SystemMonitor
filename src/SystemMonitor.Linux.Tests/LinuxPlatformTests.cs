using SystemMonitor.Services;
using Xunit;

namespace SystemMonitor.Linux.Tests;

/// <summary>Окружение процесса меняют несколько тестов, поэтому они идут по очереди.</summary>
[CollectionDefinition("env", DisableParallelization = true)]
public sealed class EnvCollection { }

internal sealed class EnvScope : IDisposable
{
    private readonly Dictionary<string, string?> _saved = new();

    public EnvScope Set(string name, string? value)
    {
        if (!_saved.ContainsKey(name)) _saved[name] = Environment.GetEnvironmentVariable(name);
        Environment.SetEnvironmentVariable(name, value);
        return this;
    }

    public void Dispose()
    {
        foreach (var (k, v) in _saved) Environment.SetEnvironmentVariable(k, v);
    }
}

internal sealed class TempDir : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "smlinux-" + Guid.NewGuid().ToString("N")[..8]);
    public TempDir() => Directory.CreateDirectory(Path);
    public string Touch(string name)
    {
        var full = System.IO.Path.Combine(Path, name);
        File.WriteAllText(full, "");
        return full;
    }
    public void Dispose() { try { Directory.Delete(Path, true); } catch { } }
}

[Collection("env")]
public class LinuxPathsTests
{
    [Fact]
    public void ConfigAndLogsFollowXdgDirectories()
    {
        using var tmp = new TempDir();
        using var env = new EnvScope().Set("XDG_CONFIG_HOME", System.IO.Path.Combine(tmp.Path, "cfg")).Set("XDG_STATE_HOME", System.IO.Path.Combine(tmp.Path, "state"));

        var p = LinuxPaths.Resolve();

        Assert.Equal(System.IO.Path.Combine(tmp.Path, "cfg", "systemmonitor", "config.json"), p.Config);
        Assert.Equal(System.IO.Path.Combine(tmp.Path, "state", "systemmonitor", "logs"), p.LogDir);
    }

    [Fact]
    public void WithoutXdgTheDefaultsLiveUnderHome()
    {
        using var tmp = new TempDir();
        using var env = new EnvScope().Set("XDG_CONFIG_HOME", null).Set("XDG_STATE_HOME", null).Set("HOME", tmp.Path);

        var p = LinuxPaths.Resolve();

        Assert.Equal(System.IO.Path.Combine(tmp.Path, ".config", "systemmonitor", "config.json"), p.Config);
        Assert.Equal(System.IO.Path.Combine(tmp.Path, ".local", "state", "systemmonitor", "logs"), p.LogDir);
    }

    [Fact]
    public void RelativeXdgValueIsIgnoredAsTheSpecDemands()
    {
        using var tmp = new TempDir();
        using var env = new EnvScope().Set("XDG_CONFIG_HOME", "relative/dir").Set("HOME", tmp.Path);

        Assert.StartsWith(tmp.Path, LinuxPaths.Resolve().Config);
    }

    [Fact]
    public void ExplicitConfigPathWins()
    {
        Assert.Equal("/tmp/x/config.json", LinuxPaths.Resolve("/tmp/x/config.json").Config);
    }
}

[Collection("env")]
public class AutoStartTests
{
    [Fact]
    public void EnableWritesAnXdgDesktopFileThatQueryReadsBack()
    {
        using var tmp = new TempDir();
        var exe = System.IO.Path.Combine(tmp.Path, "systemmonitor");

        var (status, error) = AutoStart.Enable(tmp.Path, exe);

        Assert.Null(error);
        Assert.True(status.Enabled);
        Assert.Equal(AutoStartMode.Desktop, status.Mode);
        Assert.Equal(exe, status.RegisteredPath);
        var file = File.ReadAllText(System.IO.Path.Combine(tmp.Path, "autostart", "systemmonitor.desktop"));
        Assert.Contains("[Desktop Entry]", file);
        Assert.Contains("--no-browser", file);   // при входе в систему окно не выскакивает
        Assert.DoesNotContain("\r", file);
    }

    [Fact]
    public void DisableRemovesTheFileAndIsHarmlessTwice()
    {
        using var tmp = new TempDir();
        AutoStart.Enable(tmp.Path, "/opt/systemmonitor/systemmonitor");

        Assert.False(AutoStart.Disable(tmp.Path).Enabled);
        Assert.False(AutoStart.Disable(tmp.Path).Enabled);
    }

    [Theory]
    [InlineData("/opt/systemmonitor/systemmonitor")]
    [InlineData("/home/user/My Apps/system monitor/systemmonitor")]
    [InlineData("/opt/we\"ird$name`/sm")]
    public void ExecLineSurvivesSpacesAndSpecialCharacters(string exe)
    {
        var parsed = AutoStart.ParseExec(AutoStart.BuildDesktopFile(exe));

        Assert.Equal(exe, parsed);
    }

    [Fact]
    public void PathWithSpacesIsQuotedPerDesktopEntrySpec()
    {
        Assert.Equal("\"/a b/sm\"", AutoStart.QuoteExec("/a b/sm"));
        Assert.Equal("/opt/sm", AutoStart.QuoteExec("/opt/sm"));
    }

    [Fact]
    public void RunningThroughDotnetCannotBeRegistered()
    {
        using var tmp = new TempDir();

        var (status, error) = AutoStart.Enable(tmp.Path, "/usr/bin/dotnet");

        Assert.NotNull(error);
        Assert.False(status.Enabled);
    }

    [Fact]
    public void MovedApplicationIsReportedAsPathMismatch()
    {
        using var tmp = new TempDir();
        AutoStart.Enable(tmp.Path, "/old/place/systemmonitor");

        var st = AutoStart.Query(tmp.Path);

        Assert.True(st.Enabled);
        Assert.False(st.PathMatches);   // текущий процесс — не /old/place/systemmonitor
    }
}

[Collection("env")]
public class BrowserLauncherTests
{
    [Fact]
    public void ChromiumFamilyBrowserOpensInAppMode()
    {
        using var bin = new TempDir();
        bin.Touch("chromium");
        using var env = new EnvScope().Set("PATH", bin.Path).Set("HOME", bin.Path);

        var psi = BrowserLauncher.ChromiumAppStart("http://127.0.0.1:8080");

        Assert.NotNull(psi);
        Assert.Contains("--app=http://127.0.0.1:8080", psi!.ArgumentList);
        Assert.Contains(psi.ArgumentList, a => a.StartsWith("--user-data-dir=") && a.Contains("systemmonitor"));
    }

    [Fact]
    public void WithoutChromiumTheDefaultBrowserIsUsedThroughXdgOpen()
    {
        using var bin = new TempDir();
        bin.Touch("xdg-open");
        using var env = new EnvScope().Set("PATH", bin.Path);

        Assert.Null(BrowserLauncher.ChromiumAppStart("http://x"));
        var psi = BrowserLauncher.DefaultBrowserStart("http://127.0.0.1:8080");

        Assert.NotNull(psi);
        Assert.Equal(new[] { "http://127.0.0.1:8080" }, psi!.ArgumentList.ToArray());
    }

    [Fact]
    public void NoLauncherAtAllMeansNothingToStart()
    {
        using var bin = new TempDir();
        using var env = new EnvScope().Set("PATH", bin.Path);

        Assert.Null(BrowserLauncher.ChromiumAppStart("http://x"));
        Assert.Null(BrowserLauncher.DefaultBrowserStart("http://x"));
    }

    [Fact]
    public void UrlIsPassedAsASingleArgumentNeverThroughAShell()
    {
        using var bin = new TempDir();
        bin.Touch("xdg-open");
        using var env = new EnvScope().Set("PATH", bin.Path);

        var psi = BrowserLauncher.DefaultBrowserStart("http://127.0.0.1:8080/?a=1&b=$(rm -rf ~)")!;

        Assert.False(psi.UseShellExecute);
        Assert.Single(psi.ArgumentList);
    }

    [Theory]
    [InlineData(null, null, false)]
    [InlineData(":0", null, true)]
    [InlineData(null, "wayland-0", true)]
    public void BrowserIsOpenedOnlyWithAGraphicalSession(string? display, string? wayland, bool expected)
    {
        using var env = new EnvScope().Set("DISPLAY", display).Set("WAYLAND_DISPLAY", wayland);

        Assert.Equal(expected, BrowserLauncher.HasGraphicalSession());
    }
}

[Collection("env")]
public class AlertSoundTests
{
    [Fact]
    public void FirstAvailablePlayerIsChosenInPreferenceOrder()
    {
        using var bin = new TempDir();
        bin.Touch("aplay");
        bin.Touch("paplay");
        using var env = new EnvScope().Set("PATH", bin.Path);

        Assert.Equal(System.IO.Path.Combine(bin.Path, "paplay"), AlertSound.FindPlayer());
    }

    [Fact]
    public void NoPlayerMeansSoundIsNotSupported()
    {
        using var bin = new TempDir();
        using var env = new EnvScope().Set("PATH", bin.Path);

        Assert.False(AlertSound.Supported);
    }

    [Fact]
    public void CanberraGetsAFlagForTheFileOrTheThemeEvent()
    {
        Assert.Equal(new[] { "-f", "/x.wav" }, AlertSound.BuildArgs("/usr/bin/canberra-gtk-play", "/x.wav"));
        Assert.Equal(new[] { "-i", "dialog-warning" }, AlertSound.BuildArgs("/usr/bin/canberra-gtk-play", null));
        Assert.Equal(new[] { "/x.wav" }, AlertSound.BuildArgs("/usr/bin/paplay", "/x.wav"));
    }
}

public class CommandLineTests
{
    [Fact]
    public void KnownOptionsAreParsed()
    {
        var cli = Program.ParseArgs(new[] { "--config", "/c.json", "--port", "9000", "--source", "mock", "--no-browser", "--debug" });

        Assert.Equal("/c.json", cli.ConfigPath);
        Assert.Equal(9000, cli.Port);
        Assert.Equal("mock", cli.Source);
        Assert.True(cli.NoBrowser);
        Assert.True(cli.Debug);
    }

    [Fact]
    public void HeadlessIsAnAliasOfNoBrowser()
    {
        Assert.True(Program.ParseArgs(new[] { "--headless" }).NoBrowser);
    }

    [Fact]
    public void BadPortAndUnknownOptionsAreIgnoredNotFatal()
    {
        var cli = Program.ParseArgs(new[] { "--port", "abc", "--wat" });

        Assert.Null(cli.Port);
    }

    [Fact]
    public void HelpAndVersionAreRecognized()
    {
        Assert.True(Program.ParseArgs(new[] { "--help" }).Help);
        Assert.True(Program.ParseArgs(new[] { "-v" }).Version);
    }

    [Theory]
    [InlineData("--stop")]
    [InlineData("--quit")]
    public void StopOptionIsRecognized(string option)
    {
        Assert.True(Program.ParseArgs(new[] { option }).Stop);
    }
}
