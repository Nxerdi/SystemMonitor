using System.Management;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace SystemMonitor.Services;

public sealed record OsTweaksStatus(
    bool Supported,
    string? SysMainStatus,
    string? SysMainStartType,
    bool? MemoryCompressionEnabled,
    bool? PagefileAutomatic,
    int? PagefileSizeMb,
    bool? LargeSystemCache,
    bool? HibernationEnabled,
    long CollectedAt)
{
    public static OsTweaksStatus Unsupported => new(false, null, null, null, null, null, null, null,
        DateTimeOffset.UtcNow.ToUnixTimeSeconds());
}

/// <summary>
/// Статус ручных твиков памяти/питания, которые пользователь применяет вручную своим
/// PowerShell-скриптом (SysMain, Memory Compression, файл подкачки, LargeSystemCache,
/// гибернация) — этот класс их только ЧИТАЕТ, ничего не меняет. Опрос дорогой (один из
/// пунктов идёт через PowerShell-подпроцесс), поэтому вызывающая сторона обязана кэшировать
/// результат (см. OsTweaksService).
/// </summary>
[SupportedOSPlatform("windows")]
public static class OsTweaks
{
    public static OsTweaksStatus Query()
    {
        var (status, startType) = QuerySysMain();
        var (pagefileAuto, pagefileMb) = QueryPagefile();
        return new OsTweaksStatus(
            Supported: true,
            SysMainStatus: status,
            SysMainStartType: startType,
            MemoryCompressionEnabled: QueryMemoryCompression(),
            PagefileAutomatic: pagefileAuto,
            PagefileSizeMb: pagefileMb,
            LargeSystemCache: QueryLargeSystemCache(),
            HibernationEnabled: QueryHibernation(),
            CollectedAt: DateTimeOffset.UtcNow.ToUnixTimeSeconds());
    }

    private static (string? Status, string? StartType) QuerySysMain()
    {
        try
        {
            using var sc = new System.ServiceProcess.ServiceController("SysMain");
            return (sc.Status.ToString(), sc.StartType.ToString());
        }
        catch { return (null, null); }
    }

    /// <summary>
    /// Get-MMAgent — единственный надёжный источник этого флага: он не отражён в реестре
    /// документированным способом, а именно этим командлетом пользователь его и переключал
    /// (Enable-MMAgent/Disable-MMAgent), так что чтение тем же путём гарантирует совпадение.
    /// </summary>
    private static bool? QueryMemoryCompression()
    {
        var output = RunPowerShell("(Get-MMAgent).MemoryCompression");
        if (output == null) return null;
        if (bool.TryParse(output.Trim(), out var value)) return value;
        return null;
    }

    private static (bool? Automatic, int? SizeMb) QueryPagefile()
    {
        try
        {
            bool? automatic = null;
            using (var mos = new ManagementObjectSearcher("SELECT AutomaticManagedPagefile FROM Win32_ComputerSystem"))
            {
                foreach (ManagementObject mo in mos.Get())
                    automatic = mo["AutomaticManagedPagefile"] is bool b && b;
            }

            int? sizeMb = null;
            using (var mos = new ManagementObjectSearcher("SELECT AllocatedBaseSize FROM Win32_PageFileUsage"))
            {
                foreach (ManagementObject mo in mos.Get())
                    sizeMb = Convert.ToInt32(mo["AllocatedBaseSize"]);
            }

            return (automatic, sizeMb);
        }
        catch { return (null, null); }
    }

    private static bool? QueryLargeSystemCache()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management");
            var value = key?.GetValue("LargeSystemCache");
            return value is int i ? i != 0 : (bool?)null;
        }
        catch { return null; }
    }

    /// <summary>
    /// "powercfg /hibernate off" не пишет 0 в HiberFileEnabled — УДАЛЯЕТ значение целиком
    /// (проверено живьём). Свежая установка Windows создаёт его сразу («=1»), поэтому
    /// отсутствие значения на практике и означает «отключено», а не «неизвестно».
    /// </summary>
    private static bool? QueryHibernation()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Power");
            var value = key?.GetValue("HiberFileEnabled");
            return value is int i && i != 0;
        }
        catch { return null; }
    }

    private static string? RunPowerShell(string command)
    {
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo("powershell.exe")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            psi.ArgumentList.Add("-NoProfile");
            psi.ArgumentList.Add("-NonInteractive");
            psi.ArgumentList.Add("-Command");
            psi.ArgumentList.Add(command);

            using var p = System.Diagnostics.Process.Start(psi);
            if (p == null) return null;
            var output = p.StandardOutput.ReadToEnd();
            if (!p.WaitForExit(5_000))
            {
                try { p.Kill(true); } catch { }
                return null;
            }
            return p.ExitCode == 0 ? output : null;
        }
        catch { return null; }
    }
}
