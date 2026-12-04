using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Text;
using System.Xml.Linq;
using Microsoft.Win32;

namespace SystemMonitor.Services;

/// <summary>Способ, которым обеспечен автозапуск.</summary>
public enum AutoStartMode
{
    None,
    /// <summary>Задача планировщика (schtasks) с RunLevel=HighestAvailable — переживает UAC.</summary>
    Task,
    /// <summary>Фолбэк: HKCU\...\Run (без прав администратора при логине покажет UAC-запрос).</summary>
    Registry
}

public sealed record AutoStartStatus(
    bool Enabled,
    AutoStartMode Mode,
    string? RegisteredPath,
    string ExePath,
    bool PathMatches);

/// <summary>
/// Автозапуск при входе в систему. Предпочтительный способ — задача планировщика
/// с /RL HIGHEST (иначе элевированное приложение получит UAC-запрос при каждом логине);
/// без прав администратора создать такую задачу нельзя — используется ключ Run в HKCU.
/// Все операции терпимы к ошибкам: приложение не должно падать из-за автозапуска.
/// </summary>
[SupportedOSPlatform("windows")]
public static class AutoStart
{
    public const string TaskName = "SystemMonitor";
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValueName = "SystemMonitor";
    private static readonly XNamespace TaskNs = "http://schemas.microsoft.com/windows/2004/02/mit/task";

    /// <summary>Путь к текущему exe. Для `dotnet run` это dotnet.exe — автозапуск в dev-режиме бессмысленен.</summary>
    public static string ExePath => Environment.ProcessPath ?? "";

    public static AutoStartStatus Query()
    {
        var exe = ExePath;
        var taskPath = QueryTaskCommand();
        if (taskPath != null)
            return new AutoStartStatus(true, AutoStartMode.Task, taskPath, exe, PathEquals(taskPath, exe));

        var regPath = QueryRegistry();
        if (regPath != null)
        {
            var stripped = Unquote(regPath);
            return new AutoStartStatus(true, AutoStartMode.Registry, stripped, exe, PathEquals(stripped, exe));
        }
        return new AutoStartStatus(false, AutoStartMode.None, null, exe, true);
    }

    /// <summary>Включает автозапуск. Возвращает итоговый статус; error — текст проблемы (null при успехе).</summary>
    public static (AutoStartStatus Status, string? Error) Enable()
    {
        var exe = ExePath;
        if (string.IsNullOrEmpty(exe) || !File.Exists(exe))
            return (Query(), "не удалось определить путь к исполняемому файлу");

        var (taskOk, taskErr) = TryCreateTask(exe);
        if (taskOk)
        {
            RemoveRegistry();            // чтобы не стартовать дважды
            AppLog.Info($"autostart enabled (scheduled task '{TaskName}' -> {exe})");
            return (Query(), null);
        }

        if (TrySetRegistry(exe))
        {
            AppLog.Info($"autostart enabled (HKCU Run -> {exe}); scheduled task unavailable: {taskErr}");
            return (Query(), null);
        }

        AppLog.Warn($"autostart enable failed: {taskErr}");
        return (Query(), taskErr ?? "не удалось включить автозапуск");
    }

    /// <summary>Выключает автозапуск обоими способами.</summary>
    public static AutoStartStatus Disable()
    {
        var task = TryDeleteTask();
        var reg = RemoveRegistry();
        if (task || reg) AppLog.Info("autostart disabled");
        return Query();
    }

    /// <summary>
    /// Если автозапуск включён, но зарегистрированный путь больше не совпадает с текущим exe
    /// (переехали в другую publish-папку) — перерегистрировать. Вызывается на старте.
    /// </summary>
    public static void RefreshPathIfNeeded()
    {
        try
        {
            var st = Query();
            if (!st.Enabled || st.PathMatches) return;
            if (string.IsNullOrEmpty(ExePath) || !File.Exists(ExePath)) return;

            if (!ShouldReRegister(st.RegisteredPath, File.Exists))
            {
                AppLog.Debug($"autostart registered for another copy ('{st.RegisteredPath}'), leaving it alone");
                return;
            }

            AppLog.Info($"autostart path is gone: '{st.RegisteredPath}' -> '{ExePath}', re-registering");
            _ = Enable();
        }
        catch (Exception ex)
        {
            AppLog.Error("autostart refresh failed", ex);
        }
    }

    /// <summary>
    /// Перерегистрировать автозапуск на текущий exe стоит только тогда, когда прежний
    /// файл исчез (папку publish пересобрали, программу перенесли). Если он на месте —
    /// автозапуском владеет другая копия, и разовый запуск этой не должен её вытеснять.
    /// </summary>
    internal static bool ShouldReRegister(string? registeredPath, Func<string, bool> exists)
    {
        if (string.IsNullOrWhiteSpace(registeredPath)) return true;
        var path = Unquote(registeredPath!);
        return path.Length == 0 || !exists(path);
    }

    // ---------- scheduled task ----------

    private static (bool Ok, string? Error) TryCreateTask(string exe)
    {
        string? xmlFile = null;
        try
        {
            xmlFile = Path.Combine(Path.GetTempPath(), $"sm-autostart-{Guid.NewGuid():N}.xml");
            // schtasks /XML требует Unicode-файл с BOM
            File.WriteAllText(xmlFile, BuildTaskXml(exe), new UnicodeEncoding(false, true));
            var r = RunSchtasks("/Create", "/TN", TaskName, "/XML", xmlFile, "/F");
            if (r.ExitCode == 0) return (true, null);
            return (false, FirstLine(r.Output) ?? $"schtasks exit {r.ExitCode}");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
        finally
        {
            if (xmlFile != null) { try { File.Delete(xmlFile); } catch { } }
        }
    }

    private static bool TryDeleteTask()
    {
        try { return RunSchtasks("/Delete", "/TN", TaskName, "/F").ExitCode == 0; }
        catch { return false; }
    }

    /// <summary>Путь из действия задачи, либо null если задачи нет.</summary>
    private static string? QueryTaskCommand()
    {
        try
        {
            var r = RunSchtasks("/Query", "/TN", TaskName, "/XML", "ONE");
            if (r.ExitCode != 0) return null;
            var cmd = ParseTaskCommand(r.Output);
            // задача есть, но XML не распарсился — считаем включённой с неизвестным путём
            return cmd ?? ExePath;
        }
        catch { return null; }
    }

    internal static string? ParseTaskCommand(string xml)
    {
        try
        {
            var start = xml.IndexOf("<Task", StringComparison.Ordinal);
            if (start < 0) return null;
            var doc = XDocument.Parse(xml[start..]);
            var cmd = doc.Descendants(TaskNs + "Command").FirstOrDefault()?.Value
                      ?? doc.Descendants("Command").FirstOrDefault()?.Value;
            return string.IsNullOrWhiteSpace(cmd) ? null : Unquote(cmd.Trim());
        }
        catch { return null; }
    }

    internal static string BuildTaskXml(string exe)
    {
        var user = CurrentUser();
        var dir = Path.GetDirectoryName(exe) ?? "";
        return $"""
        <?xml version="1.0" encoding="UTF-16"?>
        <Task version="1.2" xmlns="{TaskNs}">
          <RegistrationInfo>
            <Description>System Monitor — запуск при входе в систему</Description>
            <URI>\{TaskName}</URI>
          </RegistrationInfo>
          <Triggers>
            <LogonTrigger>
              <Enabled>true</Enabled>
              <UserId>{Esc(user)}</UserId>
            </LogonTrigger>
          </Triggers>
          <Principals>
            <Principal id="Author">
              <UserId>{Esc(user)}</UserId>
              <LogonType>InteractiveToken</LogonType>
              <RunLevel>HighestAvailable</RunLevel>
            </Principal>
          </Principals>
          <Settings>
            <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
            <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
            <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
            <AllowHardTerminate>true</AllowHardTerminate>
            <StartWhenAvailable>false</StartWhenAvailable>
            <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
            <IdleSettings>
              <StopOnIdleEnd>false</StopOnIdleEnd>
              <RestartOnIdle>false</RestartOnIdle>
            </IdleSettings>
            <AllowStartOnDemand>true</AllowStartOnDemand>
            <Enabled>true</Enabled>
            <Hidden>false</Hidden>
            <RunOnlyIfIdle>false</RunOnlyIfIdle>
            <WakeToRun>false</WakeToRun>
            <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
            <!-- 7 starts BELOW_NORMAL and can starve the live overlay under a game. -->
            <Priority>6</Priority>
          </Settings>
          <Actions Context="Author">
            <Exec>
              <Command>{Esc(exe)}</Command>
              <WorkingDirectory>{Esc(dir)}</WorkingDirectory>
            </Exec>
          </Actions>
        </Task>
        """;
    }

    private static string CurrentUser()
    {
        try
        {
            using var id = WindowsIdentity.GetCurrent();
            return id.Name;
        }
        catch { return Environment.UserDomainName + "\\" + Environment.UserName; }
    }

    private sealed record ProcResult(int ExitCode, string Output);

    private static ProcResult RunSchtasks(params string[] args)
    {
        var psi = new ProcessStartInfo("schtasks.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var a in args) psi.ArgumentList.Add(a);

        using var p = Process.Start(psi) ?? throw new InvalidOperationException("schtasks не запустился");
        // schtasks /XML пишет UTF-16, остальные режимы — в кодировке консоли; читаем байты и определяем сами
        var outBytes = ReadAll(p.StandardOutput.BaseStream);
        var errBytes = ReadAll(p.StandardError.BaseStream);
        if (!p.WaitForExit(15_000))
        {
            try { p.Kill(true); } catch { }
            throw new TimeoutException("schtasks не ответил за 15 с");
        }
        var text = Decode(outBytes);
        var err = Decode(errBytes);
        if (!string.IsNullOrWhiteSpace(err)) text = string.IsNullOrWhiteSpace(text) ? err : text + Environment.NewLine + err;
        return new ProcResult(p.ExitCode, text);
    }

    private static byte[] ReadAll(Stream s)
    {
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    }

    /// <summary>UTF-16 (BOM или частые нулевые байты) / UTF-8 / кодировка консоли.</summary>
    internal static string Decode(byte[] bytes)
    {
        if (bytes.Length == 0) return "";
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        var probe = Math.Min(bytes.Length, 256);
        var zeros = 0;
        for (int i = 1; i < probe; i += 2) if (bytes[i] == 0) zeros++;
        if (zeros > probe / 4) return Encoding.Unicode.GetString(bytes);
        try { return Encoding.GetEncoding(Console.OutputEncoding.CodePage).GetString(bytes); }
        catch { return Encoding.UTF8.GetString(bytes); }
    }

    // ---------- registry fallback ----------

    private static string? QueryRegistry()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath);
            return key?.GetValue(RunValueName) as string;
        }
        catch { return null; }
    }

    private static bool TrySetRegistry(string exe)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            if (key == null) return false;
            key.SetValue(RunValueName, $"\"{exe}\"");
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Error("autostart registry write failed", ex);
            return false;
        }
    }

    private static bool RemoveRegistry()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            if (key?.GetValue(RunValueName) == null) return false;
            key.DeleteValue(RunValueName, throwOnMissingValue: false);
            return true;
        }
        catch { return false; }
    }

    // ---------- helpers ----------

    internal static string Unquote(string s)
    {
        s = s.Trim();
        if (s.Length >= 2 && s[0] == '"')
        {
            var end = s.IndexOf('"', 1);
            if (end > 0) return s[1..end];
        }
        return s;
    }

    internal static bool PathEquals(string? a, string? b)
    {
        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
        try { return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase); }
        catch { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
    }

    private static string Esc(string s) =>
        s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

    private static string? FirstLine(string s)
    {
        foreach (var line in s.Split('\n'))
        {
            var t = line.Trim();
            if (t.Length > 0) return t;
        }
        return null;
    }
}
