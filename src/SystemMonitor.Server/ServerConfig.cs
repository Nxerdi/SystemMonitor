using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.Json;
using System.Text.Json.Serialization;
using SystemMonitor.Hardware;
using SystemMonitor.Services;

namespace SystemMonitor.Server;

/// <summary>Настройки SM-server (файл server.json). Меняются руками или повторной установкой.</summary>
public sealed class ServerConfig
{
    public bool GpuControlEnabled { get; set; }
    public string GpuControlKey { get; set; } = "";
    [JsonIgnore] public string GpuProfilesPath { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SystemMonitor.Server", "gpu-profiles.json");

    /// Адрес, на котором слушает сервер. 0.0.0.0 — вся локальная сеть, 127.0.0.1 — только эта машина.
    public string Listen { get; set; } = "0.0.0.0";
    public int Port { get; set; } = SmProtocol.DefaultPort;

    /// Требовать ключ (токен) для /api/v1/info и /api/v1/tree. По умолчанию нет: данные видны любому адресу из
    /// <see cref="AllowedNetworks"/>, ключ вводить не нужно. Включается вручную (<c>"requireToken": true</c> в server.json).
    public bool RequireToken { get; set; }

    /// Секрет доступа, используется только при <see cref="RequireToken"/>. Если ключ включён, а токен пуст — сгенерируется при запуске.
    public string Token { get; set; } = "";

    /// С каких сетей вообще принимать соединения (CIDR). Даже с верным токеном чужая сеть получит 403:
    /// порт, случайно проброшенный в интернет, не должен стать публичным источником данных о машине.
    public List<string> AllowedNetworks { get; set; } = NetworkFilter.PrivateNetworks.ToList();

    /// Служба сама открывает свой порт в брандмауэре Windows при каждом запуске. false — не трогать брандмауэр (--install --no-firewall).
    public bool ManageFirewall { get; set; } = true;

    public int RefreshIntervalMs { get; set; } = 1000;

    /// pawn — свои модули на PawnIO + Windows API (по умолчанию); native — только Windows API; mock — для тестов.
    public string Source { get; set; } = "pawn";

    /// Модули источника pawn, которые не нужно поднимать (например "gpu-nvidia").
    public List<string> DisabledModules { get; set; } = new();

    /// Как называть машину в клиенте. Пусто — имя компьютера.
    public string Name { get; set; } = "";

    public bool Debug { get; set; }

    public const int MinIntervalMs = 250;
    public const int MaxIntervalMs = 10_000;

    // вычисляемые свойства в server.json не нужны: раньше они попадали в файл при каждой записи настроек
    [JsonIgnore]
    public int EffectiveIntervalMs => Math.Clamp(RefreshIntervalMs, MinIntervalMs, MaxIntervalMs);
    [JsonIgnore]
    public string EffectiveName => string.IsNullOrWhiteSpace(Name) ? Environment.MachineName : Name.Trim();
}

public static class ServerConfigStore
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public static string DefaultDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SystemMonitor.Server");

    /// Приоритет: явный путь → переменная SM_SERVER_CONFIG → %ProgramData%\SystemMonitor.Server\server.json.
    public static string ResolvePath(string? explicitPath = null)
    {
        if (!string.IsNullOrWhiteSpace(explicitPath)) return Path.GetFullPath(explicitPath);
        var env = Environment.GetEnvironmentVariable("SM_SERVER_CONFIG");
        if (!string.IsNullOrWhiteSpace(env)) return Path.GetFullPath(env);
        return Path.Combine(DefaultDirectory, "server.json");
    }

    /// <summary>
    /// Читает конфиг; если файла нет — создаёт с настройками по умолчанию (ключ не требуется, токен пуст).
    /// Файл от версии 1.0.x (без «requireToken», с созданным токеном) остаётся рабочим, но теперь открыт без ключа: значение
    /// requireToken=false записывается в него явно, чтобы администратор видел, как вернуть ключ. Если ключ включён, а токен пуст — токен создаётся.
    /// </summary>
    public static ServerConfig LoadOrCreate(string path, out bool created)
    {
        created = false;
        var legacy = false;
        ServerConfig cfg;
        // файл с токеном не должен ни на миг оказаться читаемым для обычных пользователей, поэтому сначала защищается
        // каталог (новые файлы наследуют его права), а не файл после записи; проверка идёт и на каждом старте
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir) && IsOwnDirectory(dir))
        {
            Directory.CreateDirectory(dir);
            ProtectDirectory(dir);
        }
        if (File.Exists(path))
        {
            try
            {
                var text = File.ReadAllText(path);
                cfg = JsonSerializer.Deserialize<ServerConfig>(text, JsonOpts) ?? new ServerConfig();
                legacy = !HasProperty(text, "requireToken");
            }
            catch (JsonException ex) { throw new InvalidDataException($"Не удалось разобрать {path}: {ex.Message}", ex); }
        }
        else
        {
            cfg = new ServerConfig();
            created = true;
        }

        var mustSave = created;
        cfg.Token = cfg.Token?.Trim() ?? "";
        if (cfg.RequireToken && string.IsNullOrWhiteSpace(cfg.Token)) { cfg.Token = NewToken(); mustSave = true; }
        if (mustSave) Save(path, cfg);
        else if (legacy)
        {
            // явная запись requireToken=false — удобство, а не необходимость: сервер, запущенный без прав на запись, должен стартовать
            try { Save(path, cfg); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                AppLog.Warn($"не удалось дописать requireToken в {path}: {ex.Message}");
            }
        }
        return cfg;
    }

    /// Есть ли в JSON-объекте свойство с таким именем (без учёта регистра, как и при чтении настроек).
    internal static bool HasProperty(string json, string name)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        return doc.RootElement.ValueKind == JsonValueKind.Object &&
               doc.RootElement.EnumerateObject().Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    public static void Save(string path, ServerConfig cfg)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
            if (IsOwnDirectory(dir)) ProtectDirectory(dir);
        }
        File.WriteAllText(path, JsonSerializer.Serialize(cfg, JsonOpts));
        RestrictAccess(path);
    }

    /// 32 случайных байта в base64url (43 символа): годится для заголовка и командной строки без экранирования.
    public static string NewToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>
    /// В файле лежит токен, поэтому читать его могут только SYSTEM и администраторы (наследование прав отключается).
    /// Если icacls недоступен или ошибся — это не фатально, но попадает в журнал.
    /// </summary>
    internal static void RestrictAccess(string path)
    {
        if (!OperatingSystem.IsWindows()) return;
        // выключатель для автотестов: после ограничения прав файл не прочитает и сам неповышенный тестовый процесс
        if (Environment.GetEnvironmentVariable("SM_SERVER_NO_ACL") == "1") return;
        try
        {
            var psi = new ProcessStartInfo("icacls.exe")
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            foreach (var a in AclArguments(path)) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi);
            if (p == null) return;
            p.WaitForExit(10_000);
            if (p.ExitCode != 0) AppLog.Warn($"icacls для {path} вернул {p.ExitCode}: {p.StandardError.ReadToEnd().Trim()}");
        }
        catch (Exception ex) { AppLog.Warn($"не удалось ограничить доступ к {path}: {ex.Message}"); }
    }

    /// Каталог данных самого сервера (%ProgramData%\SystemMonitor.Server). Права меняются только у него: настройки могут лежать
    /// и в произвольном месте (--config), и ограничивать там весь каталог было бы разрушительно.
    internal static bool IsOwnDirectory(string dir) =>
        string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir)), Path.TrimEndingDirectorySeparator(DefaultDirectory),
            StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Атомарно заменяет DACL и владельца корня без наследования от ProgramData.
    /// Затем исправляет владельцев и права потомков; доступ остаётся только у SYSTEM и администраторов.
    /// </summary>
    internal static void ProtectDirectory(string dir)
    {
        if (!OperatingSystem.IsWindows()) return;
        if (Environment.GetEnvironmentVariable("SM_SERVER_NO_ACL") == "1") return;
        try
        {
            var security = new DirectorySecurity();
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            foreach (var (sid, rights, inheritance) in RootAclRules())
                security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(sid), rights,
                    inheritance, PropagationFlags.None, AccessControlType.Allow));
            security.SetOwner(new SecurityIdentifier(RootOwnerSid));
            System.IO.FileSystemAclExtensions.SetAccessControl(new DirectoryInfo(dir), security);
        }
        catch (Exception ex)
        {
            AppLog.Warn($"не удалось ограничить доступ к {dir}: {ex.Message}");
            return;
        }
        foreach (var args in DirectoryAclSteps(dir))
            RunIcacls(args, dir);
    }

    internal const string RootOwnerSid = "S-1-5-32-544";

    internal static IReadOnlyList<(string Sid, FileSystemRights Rights, InheritanceFlags Inheritance)> RootAclRules() =>
    [
        ("S-1-5-18", FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit),
        (RootOwnerSid, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit)
    ];

    internal static IEnumerable<string[]> DirectoryAclSteps(string dir)
    {
        // сначала меняем владельцев потомков, затем наследуем защищённую DACL корня
        yield return [Path.Combine(dir, "*"), "/setowner", "*" + RootOwnerSid, "/T", "/C", "/Q"];
        yield return [Path.Combine(dir, "*"), "/reset", "/T", "/C", "/Q"];
    }

    private static void RunIcacls(IEnumerable<string> args, string what)
    {
        try
        {
            var psi = new ProcessStartInfo("icacls.exe")
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi);
            if (p == null) return;
            var err = p.StandardError.ReadToEndAsync();
            var outp = p.StandardOutput.ReadToEndAsync();
            if (!p.WaitForExit(15_000)) { try { p.Kill(); } catch { /* уже завершился */ } return; }
            // «файлы не найдены» у /reset на пустом каталоге — норма
            if (p.ExitCode != 0 && !(outp.Result + err.Result).Contains("No files", StringComparison.OrdinalIgnoreCase))
                AppLog.Warn($"icacls для {what} вернул {p.ExitCode}: {(err.Result + outp.Result).Trim()}");
        }
        catch (Exception ex) { AppLog.Warn($"не удалось ограничить доступ к {what}: {ex.Message}"); }
    }

    /// SID, а не имена: S-1-5-18 — SYSTEM, S-1-5-32-544 — «Администраторы» на любой локализации Windows.
    internal static string[] AclArguments(string path) =>
        [path, "/inheritance:r", "/grant:r", "*S-1-5-18:(F)", "*S-1-5-32-544:(F)"];
}
