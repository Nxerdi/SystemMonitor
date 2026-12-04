using SystemMonitor.Configuration;
using Xunit;

namespace SystemMonitor.Tests;

/// config.json хранит токены и список remote-вкладок: запись атомарная, битый файл не теряется.
public class ConfigServiceTests : IDisposable
{
    private readonly string _dir;
    private readonly string _path;

    public ConfigServiceTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "sm-cfg-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _path = Path.Combine(_dir, "config.json");
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    [Fact]
    public void SecondSaveKeepsPreviousVersionAsBak()
    {
        var c1 = new AppConfig();
        c1.Server.Port = 9001;
        ConfigService.Save(_path, c1);

        var c2 = new AppConfig();
        c2.Server.Port = 9002;
        ConfigService.Save(_path, c2);

        Assert.True(File.Exists(_path + ".bak"));
        Assert.Equal(9001, ConfigService.Load(_path + ".bak").Server.Port);
        Assert.Equal(9002, ConfigService.Load(_path).Server.Port);
    }

    [Fact]
    public void SaveLeavesNoTempFile()
    {
        ConfigService.Save(_path, new AppConfig());
        Assert.False(File.Exists(_path + ".tmp"));
    }

    [Fact]
    public void BrokenJsonIsKeptAsBadAndDefaultsAreReturned()
    {
        var broken = "{ \"server\": { \"port\": ";
        File.WriteAllText(_path, broken);

        var cfg = ConfigService.Load(_path);

        Assert.Equal(new AppConfig().Server.Port, cfg.Server.Port);
        Assert.Equal(broken, File.ReadAllText(_path + ".bad"));
    }

    [Fact]
    public void ConcurrentSavesNeverCorruptTheFile()
    {
        Parallel.For(0, 40, i =>
        {
            var c = new AppConfig();
            c.Server.Port = 9000 + i;
            ConfigService.Save(_path, c);
        });

        var port = ConfigService.Load(_path).Server.Port;
        Assert.InRange(port, 9000, 9039);
        Assert.False(File.Exists(_path + ".bad"));
    }
}
