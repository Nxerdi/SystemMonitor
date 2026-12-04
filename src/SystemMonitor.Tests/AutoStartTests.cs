using System.Text;
using System.Xml.Linq;
using SystemMonitor.Services;
using Xunit;

namespace SystemMonitor.Tests;

/// Тесты чистых функций автозапуска: генерация/разбор XML задачи, декодирование
/// вывода schtasks, сравнение путей. Реальные задачи/реестр НЕ трогаем.
public class AutoStartTests
{
    private const string Exe = @"C:\Program Files\System Monitor\SystemMonitor.exe";

    [Fact]
    public void BuildTaskXml_IsWellFormedAndCarriesExeAndRunLevel()
    {
        var xml = AutoStart.BuildTaskXml(Exe);
        var doc = XDocument.Parse(xml.StartsWith("<?xml") ? xml[(xml.IndexOf("<Task", StringComparison.Ordinal))..] : xml);
        XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";

        Assert.Equal(Exe, doc.Descendants(ns + "Command").Single().Value);
        Assert.Equal(@"C:\Program Files\System Monitor", doc.Descendants(ns + "WorkingDirectory").Single().Value);
        Assert.Equal("HighestAvailable", doc.Descendants(ns + "RunLevel").Single().Value);
        Assert.Equal("6", doc.Descendants(ns + "Priority").Single().Value);
        Assert.Single(doc.Descendants(ns + "LogonTrigger"));
    }

    [Fact]
    public void BuildTaskXml_EscapesAmpersandsInPath()
    {
        var xml = AutoStart.BuildTaskXml(@"C:\R&D\SystemMonitor.exe");
        Assert.Contains("R&amp;D", xml);
        var doc = XDocument.Parse(xml[xml.IndexOf("<Task", StringComparison.Ordinal)..]);
        XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
        Assert.Equal(@"C:\R&D\SystemMonitor.exe", doc.Descendants(ns + "Command").Single().Value);
    }

    [Fact]
    public void ParseTaskCommand_ReadsCommandFromSchtasksXmlOutput()
    {
        // schtasks /Query /XML печатает XML, иногда с мусором/BOM в начале строки
        var payload = "\uFEFF" + AutoStart.BuildTaskXml(Exe);
        Assert.Equal(Exe, AutoStart.ParseTaskCommand(payload));
    }

    [Fact]
    public void ParseTaskCommand_ReturnsNullOnGarbage()
    {
        Assert.Null(AutoStart.ParseTaskCommand("ERROR: The system cannot find the file specified."));
        Assert.Null(AutoStart.ParseTaskCommand(""));
    }

    [Fact]
    public void Decode_HandlesUtf16OutputOfSchtasks()
    {
        var text = "<Task><Command>C:\\app.exe</Command></Task>";
        var bytes = new UnicodeEncoding(false, true).GetPreamble()
            .Concat(Encoding.Unicode.GetBytes(text)).ToArray();
        Assert.Equal(text, AutoStart.Decode(bytes));
    }

    [Fact]
    public void Decode_HandlesUtf16WithoutBom()
    {
        var text = "SUCCESS: task created";
        Assert.Equal(text, AutoStart.Decode(Encoding.Unicode.GetBytes(text)));
    }

    [Fact]
    public void Decode_HandlesAsciiAndEmpty()
    {
        Assert.Equal("ERROR: Access is denied.", AutoStart.Decode(Encoding.ASCII.GetBytes("ERROR: Access is denied.")));
        Assert.Equal("", AutoStart.Decode(Array.Empty<byte>()));
    }

    [Theory]
    [InlineData("\"C:\\app\\SystemMonitor.exe\" --port 1", "C:\\app\\SystemMonitor.exe")]
    [InlineData("C:\\app\\SystemMonitor.exe", "C:\\app\\SystemMonitor.exe")]
    [InlineData("  C:\\app\\SystemMonitor.exe  ", "C:\\app\\SystemMonitor.exe")]
    public void Unquote_StripsQuotesAndArguments(string input, string expected)
        => Assert.Equal(expected, AutoStart.Unquote(input));

    [Fact]
    public void PathEquals_IsCaseInsensitiveAndNormalizes()
    {
        Assert.True(AutoStart.PathEquals(@"C:\app\sm.exe", @"c:\app\.\sm.exe"));
        Assert.False(AutoStart.PathEquals(@"C:\publish2\sm.exe", @"C:\publish4\sm.exe"));
        Assert.False(AutoStart.PathEquals(null, @"C:\app\sm.exe"));
        Assert.False(AutoStart.PathEquals("", ""));
    }

    [Fact]
    public void Query_DoesNotThrowAndReportsCurrentExe()
    {
        var st = AutoStart.Query();
        Assert.Equal(Environment.ProcessPath ?? "", st.ExePath);
        if (!st.Enabled) Assert.Equal(AutoStartMode.None, st.Mode);
    }

    [Fact]
    public void ReRegistersOnlyWhenPreviousExeIsGone()
    {
        // прежний файл на месте — автозапуском владеет другая копия, не трогаем
        Assert.False(AutoStart.ShouldReRegister("\"C:\\app\\SystemMonitor.exe\"", _ => true));
        // файла нет — программу перенесли, чиним регистрацию
        Assert.True(AutoStart.ShouldReRegister("\"C:\\old\\SystemMonitor.exe\"", _ => false));
        Assert.True(AutoStart.ShouldReRegister(null, _ => true));
        Assert.True(AutoStart.ShouldReRegister("   ", _ => true));
    }
}
