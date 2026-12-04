using Xunit;

namespace SystemMonitor.Linux.Tests;

/// <summary>Команда systemmonitor --diagnose: по ней видно, чего не хватает на машине, без чтения исходников.</summary>
[Collection("env")]
public class DiagnosticsTests
{
    private static string Put(string root, string path, string value)
    {
        var name = OperatingSystem.IsWindows() ? path.Replace(":", "__colon__") : path;
        var file = Path.Combine(root, name.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, value);
        return file;
    }

    private static string Report(string root, string? path = null)
    {
        using var env = new EnvScope().Set("PATH", path ?? root);   // PATH без smartctl: проверяем и подсказку про него
        using var w = new StringWriter();
        Assert.Equal(0, Diagnostics.Run(w, root, sampleMs: 30));
        return w.ToString();
    }

    [Fact]
    public void ReportShowsModulesChipsAndTheTreeOfAMinimalMachine()
    {
        using var tmp = new TempDir();
        Put(tmp.Path, "proc/meminfo", "MemTotal: 1048576 kB\nMemAvailable: 524288 kB\n");
        Put(tmp.Path, "proc/stat", "cpu  100 0 50 800 0 0 0 0\ncpu0 100 0 50 800 0 0 0 0\n");
        Put(tmp.Path, "proc/cpuinfo", "vendor_id : GenuineIntel\nmodel name : Test CPU\n");
        Put(tmp.Path, "sys/class/hwmon/hwmon0/name", "coretemp\n");
        Put(tmp.Path, "etc/os-release", "PRETTY_NAME=\"Test Linux 1.0\"\n");

        var text = Report(tmp.Path);

        Assert.Contains("диагностика датчиков", text);
        Assert.Contains("Test Linux 1.0", text);
        Assert.Contains("memory", text);
        Assert.Contains("coretemp", text);                 // чипы hwmon перечислены
        Assert.Contains("/ram", text);                     // узлы дерева перечислены
    }

    [Fact]
    public void HintsTellWhichKernelModuleOrPackageIsMissing()
    {
        using var tmp = new TempDir();
        Put(tmp.Path, "proc/meminfo", "MemTotal: 1048576 kB\nMemAvailable: 524288 kB\n");
        Put(tmp.Path, "proc/stat", "cpu  100 0 50 800 0 0 0 0\ncpu0 100 0 50 800 0 0 0 0\n");

        var text = Report(tmp.Path);

        Assert.Contains("coretemp", text);                 // нет температуры процессора → какой модуль ядра загрузить
        Assert.Contains("nct6775", text);                  // нет вентиляторов → какая микросхема и как её найти
        Assert.Contains("smartmontools", text);            // нет smartctl
        Assert.Contains("видеокарты не найдены", text);
    }

    [Fact]
    public void EmptyHwmonIsExplainedAsAVirtualMachineOrMissingModules()
    {
        using var tmp = new TempDir();

        Assert.Contains("hwmon", Report(tmp.Path));
        Assert.Contains("нет ни одной микросхемы", Report(tmp.Path));
    }

    [Fact]
    public void DiagnoseOptionIsRecognized()
    {
        Assert.True(Program.ParseArgs(new[] { "--diagnose" }).Diagnose);
    }
}
