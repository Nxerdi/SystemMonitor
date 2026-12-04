using Xunit;

namespace SystemMonitor.Tests;

/// Аргументы UAC-перезапуска: путь с пробелами не должен разваливаться на несколько слов.
public class RelaunchArgumentsTests
{
    [Fact]
    public void SimpleArgs()
    {
        var result = Program.BuildRelaunchArguments(new[] { "--port", "8080" });
        Assert.Equal("--port 8080", result);
    }

    [Fact]
    public void PathWithSpaces()
    {
        var result = Program.BuildRelaunchArguments(new[] { "--config", @"C:\Program Files\x\config.json" });
        Assert.Equal(@"--config ""C:\Program Files\x\config.json""", result);
    }

    [Fact]
    public void EmptyArgument()
    {
        var result = Program.BuildRelaunchArguments(new[] { "" });
        Assert.Equal("\"\"", result);
    }

    [Fact]
    public void EmbeddedQuote()
    {
        var result = Program.BuildRelaunchArguments(new[] { "a\"b" });
        Assert.Equal("\"a\\\"b\"", result);
    }

    [Fact]
    public void TrailingBackslashIsDoubledBeforeClosingQuote()
    {
        var result = Program.BuildRelaunchArguments(new[] { @"C:\dir with space\" });
        Assert.Equal("\"C:\\dir with space\\\\\"", result);
    }

    [Fact]
    public void NoArguments()
    {
        var result = Program.BuildRelaunchArguments(new string[0]);
        Assert.Equal("", result);
    }
}
