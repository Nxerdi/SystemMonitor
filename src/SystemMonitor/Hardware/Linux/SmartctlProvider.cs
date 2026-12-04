using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using SystemMonitor.Hardware.Smart;
using SystemMonitor.Models;

namespace SystemMonitor.Hardware.Linux;

public sealed record SmartctlResult(bool Found, int ExitCode, string Output, bool TimedOut = false);

public interface ISmartctlRunner
{
    SmartctlResult Run(string device);
}

public sealed class SmartctlProcessRunner : ISmartctlRunner
{
    public SmartctlResult Run(string device)
    {
        string? exe = FindExecutable();
        if (exe == null) return new SmartctlResult(false, 0, "");
        try
        {
            var info = new ProcessStartInfo(exe)
            {
                UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
                CreateNoWindow = true
            };
            info.ArgumentList.Add("-j"); info.ArgumentList.Add("-a"); info.ArgumentList.Add("/dev/" + device);
            using var process = Process.Start(info);
            if (process == null) return new SmartctlResult(true, -1, "");
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(15_000))
            {
                process.Kill(entireProcessTree: true);
                return new SmartctlResult(true, -1, "", true);
            }
            Task.WaitAll(output, error);
            return new SmartctlResult(true, process.ExitCode, output.Result);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            return new SmartctlResult(true, -1, "");
        }
    }

    private static string? FindExecutable()
    {
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
                     .Concat(["/usr/sbin", "/usr/local/sbin"]))
        {
            if (string.IsNullOrWhiteSpace(dir)) continue;
            var path = Path.Combine(dir, "smartctl");
            if (File.Exists(path)) return path;
        }
        return null;
    }
}

public sealed class SmartctlProvider(ISmartctlRunner? runner = null)
{
    private readonly ISmartctlRunner _runner = runner ?? new SmartctlProcessRunner();

    public SmartReport Read(string device)
    {
        var report = new SmartReport { DiskId = device, Source = "smartctl", CollectedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds() };
        if (!Regex.IsMatch(device, @"^[a-z0-9]+$", RegexOptions.CultureInvariant))
        {
            report.Note = "Недопустимое имя блочного устройства.";
            return report;
        }
        SmartctlResult result;
        try { result = _runner.Run(device); }
        catch (Exception) { report.Note = "Не удалось запустить smartctl."; return report; }
        if (!result.Found) { report.Note = "smartctl не найден: установите smartmontools."; return report; }
        if (result.TimedOut) { report.Note = "smartctl не ответил за 15 секунд."; return report; }
        if ((result.ExitCode & 2) != 0)
        {
            report.Note = "Нужны права root: sudo setcap или запуск службой.";
            return report;
        }
        try
        {
            using var doc = JsonDocument.Parse(result.Output);
            var root = doc.RootElement;
            report.Model = Text(root, "model_name") ?? "";
            report.Serial = Text(root, "serial_number");
            report.Media = Text(Element(root, "device"), "type") == "nvme" || device.StartsWith("nvme", StringComparison.Ordinal) ? "NVMe" :
                Num(root, "rotation_rate") == 0 ? "SSD" : Num(root, "rotation_rate") > 0 ? "HDD" : "";
            report.PredictFailure = Bool(root, "smart_status", "passed") is { } passed ? !passed : null;
            report.Temperature = Num(root, "temperature", "current");
            report.PowerOnHours = Num(root, "power_on_time", "hours");
            if (root.TryGetProperty("ata_smart_attributes", out var ata) && ata.TryGetProperty("table", out var table) && table.ValueKind == JsonValueKind.Array)
            {
                foreach (var row in table.EnumerateArray())
                {
                    int id = (int)(Num(row, "id") ?? -1);
                    if (id < 0) continue;
                    var raw = Element(row, "raw");
                    int? threshold = Num(row, "thresh") is { } t && t > 0 ? (int)t : null;
                    int value = (int)(Num(row, "value") ?? 0);
                    var attr = new SmartAttribute
                    {
                        Id = id, Name = Text(row, "name") ?? $"Attribute {id}",
                        Value = value, Worst = (int)(Num(row, "worst") ?? 0), Threshold = threshold,
                        Raw = (long)(Num(raw, "value") ?? 0), RawText = Text(raw, "string") ?? AtaSmart.RawText(id, (long)(Num(raw, "value") ?? 0)),
                        Critical = AtaSmart.IsCritical(id),
                        Ok = threshold.HasValue ? value > threshold : null
                    };
                    report.Attributes.Add(attr);
                }
                report.Temperature ??= AtaSmart.TemperatureOf(report.Attributes);
                report.PowerOnHours ??= AtaSmart.PowerOnHoursOf(report.Attributes);
                report.HealthPct = AtaSmart.HealthOf(report.Attributes);
                AddSensor(report, "Temperature", "Temperature", report.Temperature, "°C");
                AddSensor(report, "Power On Hours", "Factor", report.PowerOnHours, "ч");
                AddSensor(report, "Remaining Life", "Load", report.HealthPct, "%");
            }
            if (root.TryGetProperty("nvme_smart_health_information_log", out var nvme))
            {
                report.Temperature ??= Num(nvme, "temperature");
                report.PowerOnHours ??= Num(nvme, "power_on_hours");
                report.HealthPct = Num(nvme, "percentage_used") is { } used ? Math.Clamp(100 - used, 0, 100) : null;
                AddSensor(report, "Temperature", "Temperature", report.Temperature, "°C");
                AddSensor(report, "Power On Hours", "Factor", report.PowerOnHours, "ч");
                AddSensor(report, "Remaining Life", "Load", report.HealthPct, "%");
                AddSensor(report, "Media Errors", "Factor", Num(nvme, "media_errors"), "");
            }
            report.FullSmartAvailable = report.Attributes.Count > 0 || root.TryGetProperty("nvme_smart_health_information_log", out _);
            if (!report.FullSmartAvailable) report.Note = "Устройство не поддерживает SMART или данные недоступны.";
            return report;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            report.Note = "Некорректный ответ smartctl.";
            return report;
        }
    }

    private static void AddSensor(SmartReport r, string name, string type, double? value, string unit)
    {
        if (value.HasValue) r.Sensors.Add(new SmartSensorValue { Name = name, Type = type, Value = value, Unit = unit });
    }
    private static JsonElement Element(JsonElement e, string key) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var v) ? v : default;
    private static string? Text(JsonElement e, string key) => Element(e, key) is { ValueKind: JsonValueKind.String } v ? v.GetString() : null;
    private static bool? Bool(JsonElement e, string p, string key) => Element(Element(e, p), key) is { ValueKind: JsonValueKind.True } ? true : Element(Element(e, p), key) is { ValueKind: JsonValueKind.False } ? false : null;
    private static double? Num(JsonElement e, string p, string? key = null)
    {
        var v = key == null ? Element(e, p) : Element(Element(e, p), key);
        if (v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var n) && double.IsFinite(n)) return n;
        if (v.ValueKind == JsonValueKind.String && double.TryParse(v.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out n) && double.IsFinite(n)) return n;
        return null;
    }
}
