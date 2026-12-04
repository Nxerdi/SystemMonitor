using SystemMonitor.Configuration;
using Xunit;

namespace SystemMonitor.Tests;

/// Окно приложения (WebView2): настройки и разбор аргументов.
public class WindowTests
{
    [Fact]
    public void WindowIsEnabledByDefaultAndClosesToTray()
    {
        var w = new AppConfig().Window;
        Assert.True(w.Enabled);
        Assert.True(w.ShowOnStart);
        Assert.True(w.CloseToTray);      // крестик прячет в трей, как в Discord
        Assert.Equal(1.0, w.Zoom);
        Assert.Null(w.X);                // без сохранённой позиции — по центру экрана
    }

    [Fact]
    public void NoWindowFlagIsParsed()
    {
        Assert.True(Program.ParseArgs(new[] { "--no-window" }).NoWindow);
        Assert.False(Program.ParseArgs(new[] { "--no-tray" }).NoWindow);
        Assert.False(Program.ParseArgs(System.Array.Empty<string>()).NoWindow);
    }

    [Fact]
    public void WindowSectionSurvivesConfigRoundTrip()
    {
        var path = Path.Combine(Path.GetTempPath(), $"sm-window-{Guid.NewGuid():N}.json");
        try
        {
            var cfg = new AppConfig();
            cfg.Window.Width = 1234;
            cfg.Window.Height = 777;
            cfg.Window.X = 40;
            cfg.Window.Y = 50;
            cfg.Window.Zoom = 1.25;
            cfg.Window.Maximized = true;
            ConfigService.Save(path, cfg);

            var loaded = ConfigService.Load(path);
            Assert.Equal(1234, loaded.Window.Width);
            Assert.Equal(777, loaded.Window.Height);
            Assert.Equal(40, loaded.Window.X);
            Assert.Equal(50, loaded.Window.Y);
            Assert.Equal(1.25, loaded.Window.Zoom);
            Assert.True(loaded.Window.Maximized);
        }
        finally
        {
            try { File.Delete(path); } catch { /* не важно */ }
        }
    }

    [Fact]
    public void OldConfigWithoutWindowSectionGetsDefaults()
    {
        var path = Path.Combine(Path.GetTempPath(), $"sm-old-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, "{ \"server\": { \"port\": 8080 } }");
            var loaded = ConfigService.Load(path);
            Assert.True(loaded.Window.Enabled);
            Assert.Equal(1440, loaded.Window.Width);
        }
        finally
        {
            try { File.Delete(path); } catch { /* не важно */ }
        }
    }
}
