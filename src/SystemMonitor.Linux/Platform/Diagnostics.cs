using System.Runtime.InteropServices;
using SystemMonitor.Hardware;
using SystemMonitor.Hardware.Linux;

namespace SystemMonitor;

/// <summary>
/// <c>systemmonitor --diagnose</c>: что приложение видит на этой машине. Нужна, когда на дашборде «пусто»: сразу видно, чего не хватает
/// (модуль ядра для микросхемы датчиков, права на RAPL, драйвер NVIDIA, smartctl) — без отладки и чтения исходников.
/// </summary>
public static class Diagnostics
{
    public static int Run(TextWriter w, string sysroot = "/", int sampleMs = 1100)
    {
        w.WriteLine($"System Monitor {Program.AppVersion} — диагностика датчиков");
        w.WriteLine();
        w.WriteLine($"ОС:         {Os(sysroot)}");
        w.WriteLine($"Пользователь: {Environment.UserName}{(Environment.UserName == "root" ? " (root)" : "")}");
        w.WriteLine();

        using var source = new LinuxHardwareSource(sysroot);
        source.Update();
        Thread.Sleep(sampleMs);          // скорости и загрузка считаются по разности двух замеров
        source.Update();

        w.WriteLine("Модули источника:");
        foreach (var m in source.Modules)
            w.WriteLine($"  {m.Id,-12} {Status(m.Status),-14} датчиков: {m.Sensors,3}{(m.Detail.Length > 0 ? "  — " + m.Detail : "")}");
        w.WriteLine();

        var hwmon = HwmonChips(sysroot);
        w.WriteLine(hwmon.Count == 0
            ? "hwmon:      нет ни одной микросхемы датчиков (/sys/class/hwmon пуст: виртуальная машина или не загружены модули ядра)"
            : $"hwmon:      {string.Join(", ", hwmon)}");
        w.WriteLine($"RAPL:       {Rapl(sysroot)}");
        w.WriteLine($"NVML:       {Nvml(source)}");
        w.WriteLine($"smartctl:   {BrowserLauncher.FindInPath(new[] { "smartctl" }) ?? "/usr/sbin/smartctl не найден"} " +
                    (File.Exists("/usr/sbin/smartctl") || BrowserLauncher.FindInPath(new[] { "smartctl" }) != null ? "" : "(пакет smartmontools)"));
        w.WriteLine();

        w.WriteLine("Узлы дерева датчиков:");
        foreach (var n in source.EnumerateTree())
        {
            var kinds = n.Sensors.GroupBy(s => s.Type).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}");
            w.WriteLine($"  {n.Identifier,-22} {n.Type,-11} {Trim(n.Name, 40),-40} {string.Join(", ", kinds)}");
        }
        w.WriteLine();
        w.WriteLine("Подсказки:");
        foreach (var hint in Hints(source, hwmon, sysroot)) w.WriteLine("  • " + hint);
        return 0;
    }

    private static string Status(string s) => s switch
    {
        "active" => "работает",
        "not_applicable" => "нет данных",
        "failed" => "сбой",
        _ => s
    };

    private static string Trim(string s, int n) => s.Length <= n ? s : s[..(n - 1)] + "…";

    private static string Os(string sysroot)
    {
        var name = ReadFile(sysroot, "/etc/os-release")?.Split('\n').FirstOrDefault(l => l.StartsWith("PRETTY_NAME="))?.Split('=', 2)[1].Trim('"') ?? RuntimeInformation.OSDescription;
        var kernel = ReadFile(sysroot, "/proc/sys/kernel/osrelease")?.Trim();
        return kernel == null ? name : $"{name}, ядро {kernel}";
    }

    private static string? ReadFile(string sysroot, string path)
    {
        try { return File.ReadAllText(Path.Combine(sysroot, path.TrimStart('/'))); }
        catch { return null; }
    }

    private static List<string> HwmonChips(string sysroot)
    {
        var chips = new List<string>();
        try
        {
            var dir = Path.Combine(sysroot, "sys/class/hwmon");
            if (!Directory.Exists(dir)) return chips;
            foreach (var entry in Directory.GetFileSystemEntries(dir).OrderBy(x => x, StringComparer.Ordinal))
                chips.Add(ReadFile(sysroot, "/sys/class/hwmon/" + Path.GetFileName(entry) + "/name")?.Trim() ?? Path.GetFileName(entry));
        }
        catch { /* нет доступа — как будто чипов нет */ }
        return chips;
    }

    private static string Rapl(string sysroot)
    {
        var dir = Path.Combine(sysroot, "sys/class/powercap");
        try
        {
            var domains = Directory.Exists(dir) ? Directory.GetFileSystemEntries(dir).Where(x => Path.GetFileName(x).StartsWith("intel-rapl")).ToList() : new List<string>();
            if (domains.Count == 0) return "нет (не Intel/AMD с RAPL или модуль intel_rapl не загружен) — мощность процессора не покажется";
            var any = domains.Select(d => Path.Combine(d, "energy_uj")).FirstOrDefault(File.Exists);
            if (any == null) return "есть, но energy_uj нет";
            try { File.ReadAllText(any); return "доступен — мощность процессора будет показана"; }
            catch (UnauthorizedAccessException) { return "нет доступа без root — мощность процессора не покажется (см. README: chmod a+r …/energy_uj)"; }
        }
        catch { return "не удалось определить"; }
    }

    private static string Nvml(LinuxHardwareSource source)
    {
        var m = source.Modules.FirstOrDefault(x => x.Id == "gpu-nvidia");
        if (m == null) return "не проверялся";
        return m.Sensors > 0 ? $"libnvidia-ml.so.1 найден, датчиков видеокарты: {m.Sensors}" : "драйвер NVIDIA (libnvidia-ml.so.1) не найден или видеокарт NVIDIA нет";
    }

    internal static IEnumerable<string> Hints(LinuxHardwareSource source, List<string> hwmon, string sysroot)
    {
        var tree = source.EnumerateTree();
        bool Has(string type, string sensor) => tree.Any(n => n.Type == type && n.Sensors.Any(s => s.Type == sensor));
        if (!Has("cpu", "Temperature"))
            yield return "нет температуры процессора: загрузите модуль ядра coretemp (Intel) или k10temp (AMD): sudo modprobe coretemp / k10temp";
        if (!tree.Any(n => n.Type == "superio" && n.Sensors.Any(s => s.Type == "Fan")))
            yield return "нет вентиляторов платы: нужен модуль ядра микросхемы Super I/O (nct6775, it87 …); определить: sudo sensors-detect (пакет lm-sensors)";
        if (!hwmon.Contains("nvme") && tree.Any(n => n.Type == "storage" && n.Identifier.StartsWith("/nvme")))
            yield return "нет температуры NVMe: нужен модуль ядра nvme (hwmon) — обычно в составе ядра с версии 5.5";
        if (tree.Any(n => n.Type == "storage" && n.Identifier.StartsWith("/ssd") || n.Identifier.StartsWith("/hdd")) && !hwmon.Contains("drivetemp"))
            yield return "нет температуры SATA-дисков: sudo modprobe drivetemp";
        if (!tree.Any(n => n.Type.StartsWith("gpu")))
            yield return "видеокарты не найдены: для NVIDIA нужен проприетарный драйвер, для AMD — amdgpu, для Intel — i915/xe";
        if (BrowserLauncher.FindInPath(new[] { "smartctl" }) == null)
            yield return "SMART дисков недоступен: sudo apt install smartmontools";
    }
}
