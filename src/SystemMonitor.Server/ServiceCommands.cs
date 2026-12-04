using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using SystemMonitor.Services;

namespace SystemMonitor.Server;

public sealed record CommandResult(int ExitCode, string Output);

/// <summary>Регистрация SM-server как службы Windows и правило входящего порта в брандмауэре (sc.exe и netsh.exe).</summary>
public static class ServiceCommands
{
    public const string DefaultServiceName = "SystemMonitorServer";
    public const string DisplayName = "System Monitor Server";
    public const string FirewallRuleName = "System Monitor Server";

    /// Правило на каждую службу своё: установка второго экземпляра (другое имя и порт) не должна снимать доступ первому.
    public static string FirewallRuleFor(string serviceName) =>
        string.Equals(serviceName, DefaultServiceName, StringComparison.Ordinal) ? FirewallRuleName : $"{FirewallRuleName} ({serviceName})";
    // Латиница намеренно: описание попадает в sc.exe и netsh.exe, и надёжность его отображения в services.msc и в брандмауэре
    // на любой локали важнее перевода.
    public const string Description = "System Monitor sensor server: serves this machine's sensor data over the local network (read-only, private networks only).";

    // ---------- чистые построители аргументов (тестируются без запуска процессов) ----------

    /// binPath передаём одним аргументом с кавычками внутри — sc.exe получит ровно «"путь\exe" --service».
    internal static string[] CreateArgs(string name, string exePath, string? configPath = null) =>
        ["create", name, "binPath=", ServiceCommandLine(exePath, configPath, name), "start=", "auto", "obj=", "LocalSystem", "DisplayName=", DisplayName];

    /// Командная строка службы. Нестандартный файл настроек передаётся явно, иначе служба (она стартует из System32 и от SYSTEM)
    /// читала бы настройки по умолчанию, а не те, с которыми её устанавливали.
    /// Нестандартное имя службы тоже передаётся: по нему служба находит своё правило брандмауэра при запуске.
    internal static string ServiceCommandLine(string exePath, string? configPath, string? serviceName = null)
    {
        var line = $"\"{exePath}\" --service";
        if (!string.IsNullOrWhiteSpace(configPath)) line += $" --config \"{configPath}\"";
        if (!string.IsNullOrWhiteSpace(serviceName) && !string.Equals(serviceName, DefaultServiceName, StringComparison.Ordinal))
            line += $" --service-name \"{serviceName}\"";
        return line;
    }

    /// <summary>
    /// Правило брандмауэра создаётся заново при КАЖДОМ запуске службы (она работает от SYSTEM): порт из server.json всегда
    /// открыт, правило не пропадает после чистки брандмауэра и не зависит от профиля сети. Отключается "manageFirewall": false.
    /// </summary>
    public static void EnsureFirewallRule(string serviceName, string exePath, ServerConfig cfg)
    {
        if (!IsAdministrator()) return;
        var rule = FirewallRuleFor(serviceName);
        Run("netsh.exe", FirewallDeleteArgs(rule));
        var r = Run("netsh.exe", FirewallAddArgs(cfg.Port, exePath, rule, cfg.AllowedNetworks));
        if (r.ExitCode == 0) AppLog.Info($"брандмауэр: правило «{rule}» для порта {cfg.Port} создано");
        else AppLog.Warn($"брандмауэр: не удалось создать правило «{rule}»: {r.Output.Trim()}");
    }

    internal static string[] DescriptionArgs(string name) => ["description", name, Description];

    /// Сбой службы — перезапуск через 5 с, 5 с, 30 с; счётчик сбоев сбрасывается через сутки.
    internal static string[] FailureArgs(string name) =>
        ["failure", name, "reset=", "86400", "actions=", "restart/5000/restart/5000/restart/30000"];

    /// profile=any: новая сеть Windows по умолчанию «общедоступная», и правило только для частных профилей молча блокировало бы порт;
    /// защита — remoteip (только allowedNetworks) и фильтр самого сервера.
    /// remoteip — те же сети, что в allowedNetworks: порт открывается не всему частному сегменту, а только разрешённым сетям
    /// (пусто — подсеть этой машины). Порт берётся на момент установки: после смены порта в server.json нужен повторный --install.
    internal static string[] FirewallAddArgs(int port, string exePath, string? ruleName = null, IEnumerable<string>? remoteNetworks = null)
    {
        var remote = remoteNetworks?.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n.Trim()).ToList();
        return
        [
            "advfirewall", "firewall", "add", "rule", $"name={ruleName ?? FirewallRuleName}", "dir=in", "action=allow", "protocol=TCP",
            $"localport={port}", "profile=any", $"remoteip={(remote is { Count: > 0 } ? string.Join(",", remote) : "LocalSubnet")}",
            $"program={exePath}", $"description={Description}"
        ];
    }

    internal static string[] FirewallDeleteArgs(string? ruleName = null) =>
        ["advfirewall", "firewall", "delete", "rule", $"name={ruleName ?? FirewallRuleName}"];

    // ---------- запуск ----------

    public static bool IsAdministrator()
    {
        if (!OperatingSystem.IsWindows()) return false;
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    public static CommandResult Run(string file, IEnumerable<string> args, int timeoutMs = 30_000)
    {
        var psi = new ProcessStartInfo(file)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi) ?? throw new InvalidOperationException($"не удалось запустить {file}");
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(timeoutMs))
        {
            try { p.Kill(true); } catch { /* уже завершился */ }
            return new CommandResult(-1, $"{file}: таймаут {timeoutMs / 1000} с");
        }
        return new CommandResult(p.ExitCode, (stdout.Result + stderr.Result).Trim());
    }

    public static bool Exists(string name) => Run("sc.exe", ["query", name]).ExitCode == 0;

    internal static bool IsTrustedOwner(string? sid) =>
        (sid is "S-1-5-18" or "S-1-5-32-544" or
            "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464" or "S-1-3-0");

    internal static string? FindUnsafeWriter(IEnumerable<(string Sid, FileSystemRights Rights, AccessControlType Type)> rules)
    {
        // проверяем биты записи: Modify и FullControl содержат также безопасные права чтения
        const FileSystemRights unsafeRights = FileSystemRights.Write | FileSystemRights.Delete |
            FileSystemRights.DeleteSubdirectoriesAndFiles | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership;
        // запрещающие правила намеренно игнорируем: проверка консервативная
        foreach (var (sid, rights, type) in rules)
            if (type == AccessControlType.Allow &&
                !IsTrustedOwner(sid) && (rights & unsafeRights) != 0)
                return sid;
        return null;
    }

    internal static bool CheckExecutableDirectory(string exePath, bool allowUnsafePath, TextWriter log)
    {
        if (!OperatingSystem.IsWindows()) return true;
        if (allowUnsafePath)
        {
            log.WriteLine("ВНИМАНИЕ: --allow-unsafe-path отключает проверку файла и каталога exe. Подмена файла службы даст права SYSTEM.");
            return true;
        }
        try
        {
            var file = new FileInfo(Path.GetFullPath(exePath));
            var dir = file.Directory!;
            foreach (var (path, acl) in new (string Path, FileSystemSecurity Acl)[]
            {
                (dir.FullName, System.IO.FileSystemAclExtensions.GetAccessControl(dir)),
                (file.FullName, System.IO.FileSystemAclExtensions.GetAccessControl(file))
            })
            {
                var owner = (acl.GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier)?.Value;
                // владелец может переписать DACL независимо от разрешений
                if (!IsTrustedOwner(owner))
                {
                    log.WriteLine($"Установка запрещена: у '{path}' недоверенный владелец {owner}. Перенесите сервер в Program Files; для разработки есть --allow-unsafe-path.");
                    return false;
                }
                var rules = acl.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>();
                var sid = FindUnsafeWriter(rules.Select(r => (((SecurityIdentifier)r.IdentityReference).Value, r.FileSystemRights, r.AccessControlType)));
                if (sid == null) continue;
                log.WriteLine($"Установка запрещена: '{path}' доступен для записи {sid}. Перенесите сервер в Program Files; для разработки есть --allow-unsafe-path.");
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            log.WriteLine($"Установка запрещена: не удалось прочитать ACL файла или каталога exe: {ex.Message}. Для разработки есть --allow-unsafe-path.");
        }
        return false;
    }

    /// <summary>Ставит службу, правило брандмауэра и запускает её. Возвращает код выхода процесса.</summary>
    public static int Install(string name, string exePath, ServerConfig cfg, bool firewall, TextWriter log, string? configPath = null, bool allowUnsafePath = false)
    {
        if (!IsAdministrator()) { log.WriteLine("Нужны права администратора."); return 5; }
        if (!CheckExecutableDirectory(exePath, allowUnsafePath, log)) return 5;

        if (Exists(name))
        {
            log.WriteLine($"Служба {name} уже есть — переустанавливаю.");
            Uninstall(name, removeFirewall: false, log);
        }

        var steps = new List<(string What, string File, string[] Args, bool Fatal)>
        {
            ("создание службы", "sc.exe", CreateArgs(name, exePath, configPath), true),
            ("описание", "sc.exe", DescriptionArgs(name), false),
            ("перезапуск при сбое", "sc.exe", FailureArgs(name), false),
        };
        if (firewall)
        {
            var rule = FirewallRuleFor(name);
            steps.Add(("удаление старого правила брандмауэра", "netsh.exe", FirewallDeleteArgs(rule), false));
            steps.Add(("правило брандмауэра", "netsh.exe", FirewallAddArgs(cfg.Port, exePath, rule, cfg.AllowedNetworks), false));
        }
        steps.Add(("запуск службы", "sc.exe", ["start", name], true));

        foreach (var (what, file, args, fatal) in steps)
        {
            var r = Run(file, args);
            // «правило не найдено» при удалении старого — норма, остальное показываем
            var ok = r.ExitCode == 0 || (args.Length > 2 && args[2] == "delete" && what.StartsWith("удаление"));
            log.WriteLine($"{(ok ? "ok " : "ERR")} {what}{(ok ? "" : $": {r.Output}")}");
            AppLog.Info($"install: {what} -> {r.ExitCode}");
            if (!ok && fatal) return r.ExitCode == 0 ? 1 : r.ExitCode;
        }
        return 0;
    }

    public static int Uninstall(string name, bool removeFirewall, TextWriter log)
    {
        if (!IsAdministrator()) { log.WriteLine("Нужны права администратора."); return 5; }
        if (Exists(name))
        {
            var stop = Run("sc.exe", ["stop", name]);
            log.WriteLine($"{(stop.ExitCode == 0 ? "ok " : "-- ")} остановка службы");
            // sc stop асинхронна: ждём, пока служба действительно остановится, иначе delete оставит её «на удаление»
            for (var i = 0; i < 30; i++)
            {
                var q = Run("sc.exe", ["query", name]);
                if (!q.Output.Contains("RUNNING") && !q.Output.Contains("STOP_PENDING")) break;
                Thread.Sleep(500);
            }
            var del = Run("sc.exe", ["delete", name]);
            log.WriteLine($"{(del.ExitCode == 0 ? "ok " : "ERR")} удаление службы{(del.ExitCode == 0 ? "" : $": {del.Output}")}");
        }
        else log.WriteLine("-- службы нет");

        if (removeFirewall)
        {
            var fw = Run("netsh.exe", FirewallDeleteArgs(FirewallRuleFor(name)));
            log.WriteLine($"{(fw.ExitCode == 0 ? "ok " : "-- ")} правило брандмауэра");
        }
        return 0;
    }
}
