using System.Security.AccessControl;
using System.Text.Json;
using Xunit;

namespace SystemMonitor.Server.Tests;

// переменная SM_SERVER_NO_ACL общая на процесс: классы, которые её трогают или от неё зависят, идут по очереди
[Collection("acl-env")]
public class ServerConfigTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "smsrv-tests-" + Guid.NewGuid().ToString("N"));
    private readonly string? _previousAcl = Environment.GetEnvironmentVariable("SM_SERVER_NO_ACL");
    private string PathIn(string name) => Path.Combine(_dir, name);

    public ServerConfigTests()
    {
        // реальное ограничение прав закрыло бы файл и от самого (неповышенного) тестового процесса
        Environment.SetEnvironmentVariable("SM_SERVER_NO_ACL", "1");
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("SM_SERVER_NO_ACL", _previousAcl);
        try { Directory.Delete(_dir, true); } catch { /* не важно */ }
    }

    [Fact]
    public void FirstRunCreatesTheFileWithDefaultsAndNoKey()
    {
        var path = PathIn("server.json");
        var cfg = ServerConfigStore.LoadOrCreate(path, out var created);

        Assert.True(created);
        Assert.True(File.Exists(path));
        Assert.Equal(8086, cfg.Port);
        Assert.Equal("0.0.0.0", cfg.Listen);
        Assert.Equal("pawn", cfg.Source);
        Assert.False(cfg.RequireToken);                      // ключ вводить не нужно
        Assert.Equal("", cfg.Token);                         // и токен не создаётся
        Assert.Equal(NetworkFilter.PrivateNetworks, cfg.AllowedNetworks);
    }

    [Fact]
    public void TheKeyIsGeneratedOnlyWhenItIsSwitchedOn()
    {
        var path = PathIn("server.json");
        Directory.CreateDirectory(_dir);
        File.WriteAllText(path, "{ \"requireToken\": true }");

        var first = ServerConfigStore.LoadOrCreate(path, out _);
        var second = ServerConfigStore.LoadOrCreate(path, out var created);

        Assert.True(first.RequireToken);
        Assert.Equal(43, first.Token.Length);                // 32 байта в base64url без «=»
        Assert.Matches("^[A-Za-z0-9_-]{43}$", first.Token);  // без символов, требующих экранирования
        Assert.False(created);
        Assert.Equal(first.Token, second.Token);             // созданный токен сохранён
    }

    [Fact]
    public void TokensAreUnique()
    {
        var tokens = Enumerable.Range(0, 50).Select(_ => ServerConfigStore.NewToken()).ToHashSet();
        Assert.Equal(50, tokens.Count);
    }

    [Fact]
    public void EmptyTokenWithTheKeySwitchedOnIsFilledAndSaved()
    {
        var path = PathIn("server.json");
        Directory.CreateDirectory(_dir);
        File.WriteAllText(path, "{ \"port\": 9100, \"requireToken\": true, \"token\": \"\" }");

        var cfg = ServerConfigStore.LoadOrCreate(path, out _);

        Assert.Equal(9100, cfg.Port);
        Assert.Equal(43, cfg.Token.Length);
        Assert.Contains(cfg.Token, File.ReadAllText(path));  // не потерялся при следующем запуске
    }

    [Fact]
    public void EmptyTokenWithoutTheKeyStaysEmpty()
    {
        var path = PathIn("server.json");
        Directory.CreateDirectory(_dir);
        File.WriteAllText(path, "{ \"port\": 9100, \"requireToken\": false, \"token\": \"\" }");

        var cfg = ServerConfigStore.LoadOrCreate(path, out _);

        Assert.False(cfg.RequireToken);
        Assert.Equal("", cfg.Token);                         // токен создаётся только вместе с ключом
    }

    [Fact]
    public void LegacyConfigWithAToken_BecomesOpen_AndTheChoiceIsWrittenIntoTheFile()
    {
        var path = PathIn("server.json");
        Directory.CreateDirectory(_dir);
        // файл версии 1.0.x: созданный токен и никакого requireToken
        File.WriteAllText(path, "{ \"port\": 9100, \"token\": \"0123456789abcdef0123\" }");

        var cfg = ServerConfigStore.LoadOrCreate(path, out var created);

        Assert.False(created);
        Assert.False(cfg.RequireToken);
        Assert.Equal("0123456789abcdef0123", cfg.Token);     // старый токен не теряется: его можно снова включить
        Assert.Equal(9100, cfg.Port);
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        Assert.False(doc.RootElement.GetProperty("requireToken").GetBoolean());
        Assert.Equal(9100, doc.RootElement.GetProperty("port").GetInt32());
    }

    [Fact]
    public void LegacyMigrationIsDoneOnceAndAnExplicitChoiceIsNeverChanged()
    {
        var path = PathIn("server.json");
        Directory.CreateDirectory(_dir);
        File.WriteAllText(path, "{ \"token\": \"0123456789abcdef0123\" }");
        ServerConfigStore.LoadOrCreate(path, out _);
        var afterFirst = File.ReadAllText(path);

        ServerConfigStore.LoadOrCreate(path, out _);
        Assert.Equal(afterFirst, File.ReadAllText(path));    // второй запуск файл не трогает

        File.WriteAllText(path, "{ \"requireToken\": true, \"token\": \"0123456789abcdef0123\" }");
        var cfg = ServerConfigStore.LoadOrCreate(path, out _);
        Assert.True(cfg.RequireToken);                       // явное решение администратора сохраняется
    }

    [Theory]
    [InlineData("{ \"requireToken\": false }", true)]
    [InlineData("{ \"RequireToken\": true }", true)]         // как и при чтении настроек, регистр не важен
    [InlineData("{ \"token\": \"x\" }", false)]
    [InlineData("{ // комментарий\n \"requireToken\": true, }", true)]
    [InlineData("[]", false)]
    public void HasPropertyLooksAtTheJsonNotAtTheDefaults(string json, bool expected) =>
        Assert.Equal(expected, ServerConfigStore.HasProperty(json, "requireToken"));

    [Fact]
    public void CommentsAndTrailingCommasInTheFileAreAccepted()
    {
        var path = PathIn("server.json");
        Directory.CreateDirectory(_dir);
        File.WriteAllText(path, "{\n  // только для этой машины\n  \"listen\": \"127.0.0.1\",\n  \"token\": \"0123456789abcdef0123\",\n}");

        var cfg = ServerConfigStore.LoadOrCreate(path, out _);

        Assert.Equal("127.0.0.1", cfg.Listen);
        Assert.Equal("0123456789abcdef0123", cfg.Token);
    }

    [Fact]
    public void BrokenJsonGivesAClearErrorInsteadOfSilentlyResettingTheToken()
    {
        var path = PathIn("server.json");
        Directory.CreateDirectory(_dir);
        File.WriteAllText(path, "{ \"port\": ");

        var ex = Assert.Throws<InvalidDataException>(() => ServerConfigStore.LoadOrCreate(path, out _));
        Assert.Contains(path, ex.Message);
        Assert.Equal("{ \"port\": ", File.ReadAllText(path));   // файл не затёрт
    }

    [Fact]
    public void ConfigKeysAreCamelCaseInTheFile()
    {
        var path = PathIn("server.json");
        ServerConfigStore.LoadOrCreate(path, out _);
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        foreach (var key in new[] { "listen", "port", "requireToken", "token", "allowedNetworks", "refreshIntervalMs", "source", "disabledModules" })
            Assert.True(doc.RootElement.TryGetProperty(key, out _), key);
        // вычисляемые значения в файл не пишутся
        Assert.False(doc.RootElement.TryGetProperty("effectiveName", out _));
        Assert.False(doc.RootElement.TryGetProperty("effectiveIntervalMs", out _));
    }

    [Fact]
    public void ExplicitPathBeatsEnvironmentVariable()
    {
        var old = Environment.GetEnvironmentVariable("SM_SERVER_CONFIG");
        try
        {
            Environment.SetEnvironmentVariable("SM_SERVER_CONFIG", PathIn("from-env.json"));
            Assert.Equal(Path.GetFullPath(PathIn("explicit.json")), ServerConfigStore.ResolvePath(PathIn("explicit.json")));
            Assert.Equal(Path.GetFullPath(PathIn("from-env.json")), ServerConfigStore.ResolvePath());
        }
        finally { Environment.SetEnvironmentVariable("SM_SERVER_CONFIG", old); }
    }

    [Fact]
    public void ConfigFileAccessIsLimitedToSystemAndAdministratorsBySid()
    {
        // SID, а не имена: «Администраторы» называются по-разному на разных языках Windows
        var args = ServerConfigStore.AclArguments(@"C:\x\server.json");
        Assert.Equal(@"C:\x\server.json", args[0]);
        Assert.Contains("/inheritance:r", args);
        Assert.Contains("*S-1-5-18:(F)", args);
        Assert.Contains("*S-1-5-32-544:(F)", args);
        Assert.DoesNotContain(args, a => a.Contains("Users", StringComparison.OrdinalIgnoreCase) || a.Contains("Everyone", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData(100, 250)]
    [InlineData(1000, 1000)]
    [InlineData(999_999, 10_000)]
    public void IntervalIsClampedToTheSupportedRange(int configured, int expected) =>
        Assert.Equal(expected, new ServerConfig { RefreshIntervalMs = configured }.EffectiveIntervalMs);

    [Fact]
    public void MachineNameFallsBackToTheComputerName()
    {
        Assert.Equal(Environment.MachineName, new ServerConfig().EffectiveName);
        Assert.Equal("Сервер 1", new ServerConfig { Name = "  Сервер 1 " }.EffectiveName);
    }
}

public class DataDirectoryProtectionTests
{
    [Fact]
    public void OnlyTheProductsOwnDirectoryIsLockedDownNotAnArbitraryFolderGivenWithConfig()
    {
        Assert.True(ServerConfigStore.IsOwnDirectory(ServerConfigStore.DefaultDirectory));
        Assert.True(ServerConfigStore.IsOwnDirectory(ServerConfigStore.DefaultDirectory + Path.DirectorySeparatorChar));
        Assert.False(ServerConfigStore.IsOwnDirectory(Path.GetTempPath()));
        Assert.False(ServerConfigStore.IsOwnDirectory(Environment.GetFolderPath(Environment.SpecialFolder.Desktop)));
    }

    [Fact]
    public void DirectoryProtectionTakesChildOwnershipBeforeResettingChildPermissions()
    {
        var steps = ServerConfigStore.DirectoryAclSteps(@"C:\ProgramData\SystemMonitor.Server").ToList();

        const string dir = @"C:\ProgramData\SystemMonitor.Server";
        Assert.Equal(2, steps.Count);
        Assert.Equal([Path.Combine(dir, "*"), "/setowner", "*S-1-5-32-544", "/T", "/C", "/Q"], steps[0]);
        Assert.Equal([Path.Combine(dir, "*"), "/reset", "/T", "/C", "/Q"], steps[1]);
    }

    [Fact]
    public void RootRulesGrantOnlySystemAndAdministratorsFullControlWithInheritance()
    {
        var rules = ServerConfigStore.RootAclRules();
        Assert.Equal("S-1-5-32-544", ServerConfigStore.RootOwnerSid);
        Assert.Equal(2, rules.Count);
        Assert.Equal(new[] { "S-1-5-18", "S-1-5-32-544" }, rules.Select(r => r.Sid));
        foreach (var rule in rules)
        {
            Assert.Equal(FileSystemRights.FullControl, rule.Rights);
            Assert.Equal(InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, rule.Inheritance);
        }
    }
}

public class ServiceCommandsTests
{
    [Theory]
    [InlineData("S-1-5-32-545", FileSystemRights.Modify)]
    [InlineData("S-1-1-0", FileSystemRights.WriteData)]
    [InlineData("S-1-5-11", FileSystemRights.FullControl)]
    [InlineData("S-1-5-32-545", FileSystemRights.Write)]
    [InlineData("S-1-5-32-545", FileSystemRights.CreateFiles)]
    [InlineData("S-1-5-32-545", FileSystemRights.AppendData)]
    [InlineData("S-1-5-32-545", FileSystemRights.Delete)]
    [InlineData("S-1-5-32-545", FileSystemRights.ChangePermissions)]
    [InlineData("S-1-5-32-545", FileSystemRights.TakeOwnership)]
    [InlineData("S-1-5-32-545", FileSystemRights.DeleteSubdirectoriesAndFiles)]
    [InlineData("S-1-5-21-111-222-333-1001", FileSystemRights.FullControl)]
    [InlineData("S-1-5-21-111-222-333-1001", FileSystemRights.Modify)]
    [InlineData("S-1-5-80-111-222-333-444-555", FileSystemRights.WriteData)]
    public void OrdinaryUsersWithWriteRightsMakeTheExecutableDirectoryUnsafe(string sid, FileSystemRights rights)
    {
        Assert.Equal(sid, ServiceCommands.FindUnsafeWriter([(sid, rights, AccessControlType.Allow)]));
    }

    [Theory]
    [InlineData("S-1-5-32-545")]
    [InlineData("S-1-1-0")]
    [InlineData("S-1-5-11")]
    [InlineData("S-1-15-2-1")]
    public void ReadAndExecuteRightsAreSafe(string sid)
    {
        Assert.Null(ServiceCommands.FindUnsafeWriter([(sid, FileSystemRights.ReadAndExecute, AccessControlType.Allow)]));
    }

    [Theory]
    [InlineData("S-1-5-18")]
    [InlineData("S-1-5-32-544")]
    [InlineData("S-1-3-0")]
    [InlineData("S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464")]
    public void TrustedPrincipalsCanHaveFullControl(string sid)
    {
        Assert.Null(ServiceCommands.FindUnsafeWriter([(sid, FileSystemRights.FullControl, AccessControlType.Allow)]));
    }

    [Fact]
    public void DefaultProgramFilesRulesAreSafe()
    {
        Assert.Null(ServiceCommands.FindUnsafeWriter([
            ("S-1-5-18", FileSystemRights.FullControl, AccessControlType.Allow),
            ("S-1-5-32-544", FileSystemRights.FullControl, AccessControlType.Allow),
            ("S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464", FileSystemRights.FullControl, AccessControlType.Allow),
            ("S-1-3-0", FileSystemRights.FullControl, AccessControlType.Allow),
            ("S-1-5-32-545", FileSystemRights.ReadAndExecute, AccessControlType.Allow),
            ("S-1-15-2-1", FileSystemRights.ReadAndExecute, AccessControlType.Allow)]));
    }

    [Theory]
    [InlineData("S-1-5-18", true)]
    [InlineData("S-1-5-32-544", true)]
    [InlineData("S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464", true)]
    [InlineData("S-1-3-0", true)]
    [InlineData("S-1-5-21-111-222-333-1001", false)]
    [InlineData("S-1-5-32-545", false)]
    [InlineData("S-1-5-80-111-222-333-444-555", false)]
    [InlineData(null, false)]
    [InlineData("", false)]
    public void OnlyTrustedPrincipalsCanOwnTheExecutableOrItsDirectory(string? sid, bool trusted) =>
        Assert.Equal(trusted, ServiceCommands.IsTrustedOwner(sid));

    [Fact]
    public void DenyRulesAreIgnoredAndDoNotCancelAnAllowRule()
    {
        var deny = ("S-1-5-32-545", FileSystemRights.FullControl, AccessControlType.Deny);
        Assert.Null(ServiceCommands.FindUnsafeWriter([deny]));
        Assert.Equal("S-1-5-32-545", ServiceCommands.FindUnsafeWriter([
            deny, ("S-1-5-32-545", FileSystemRights.WriteData, AccessControlType.Allow)]));
    }

    [Fact]
    public void EmptyAclHasNoUnsafeWriter() => Assert.Null(ServiceCommands.FindUnsafeWriter([]));

    [Fact]
    public void UnreadableDirectoryIsRefusedUnlessExplicitlyOverridden()
    {
        if (!OperatingSystem.IsWindows()) return;
        var exe = Path.Combine(Path.GetTempPath(), "sm-missing-" + Guid.NewGuid().ToString("N"), "server.exe");
        using var refused = new StringWriter();
        Assert.False(ServiceCommands.CheckExecutableDirectory(exe, false, refused));
        Assert.Contains("не удалось прочитать ACL", refused.ToString());
        using var allowed = new StringWriter();
        Assert.True(ServiceCommands.CheckExecutableDirectory(exe, true, allowed));
        Assert.Contains("ВНИМАНИЕ", allowed.ToString());
        Assert.Contains("--allow-unsafe-path", allowed.ToString());
    }

    [Fact]
    public void ServiceIsCreatedWithTheExePathQuotedAsOneArgumentAndStartsAutomaticallyAsSystem()
    {
        var args = ServiceCommands.CreateArgs("SystemMonitorServer", @"C:\Program Files\SM Server\SystemMonitor.Server.exe");
        Assert.Equal("create", args[0]);
        Assert.Equal("SystemMonitorServer", args[1]);
        var i = Array.IndexOf(args, "binPath=");
        // путь с пробелами — в кавычках внутри ОДНОГО аргумента; флаг --service отличает запуск менеджером служб
        Assert.Equal("\"C:\\Program Files\\SM Server\\SystemMonitor.Server.exe\" --service", args[i + 1]);
        Assert.Equal("auto", args[Array.IndexOf(args, "start=") + 1]);
        Assert.Equal("LocalSystem", args[Array.IndexOf(args, "obj=") + 1]);   // драйверу PawnIO нужны права SYSTEM
    }

    [Fact]
    public void ACustomConfigPathIsPassedToTheServiceExplicitly_TheDefaultOneIsNot()
    {
        Assert.Equal("\"C:\\x\\s.exe\" --service", ServiceCommands.ServiceCommandLine(@"C:\x\s.exe", null));
        Assert.Equal("\"C:\\x\\s.exe\" --service --config \"D:\\cfg dir\\server.json\"",
            ServiceCommands.ServiceCommandLine(@"C:\x\s.exe", @"D:\cfg dir\server.json"));
        var args = ServiceCommands.CreateArgs("S", @"C:\x\s.exe", @"D:\c.json");
        Assert.Contains("--config", args[Array.IndexOf(args, "binPath=") + 1]);
    }

    [Fact]
    public void FailureActionsRestartTheServiceAndResetTheCounterDaily()
    {
        var args = ServiceCommands.FailureArgs("X");
        Assert.Equal("86400", args[Array.IndexOf(args, "reset=") + 1]);
        Assert.Equal("restart/5000/restart/5000/restart/30000", args[Array.IndexOf(args, "actions=") + 1]);
    }

    [Fact]
    public void FirewallRuleOpensOnlyTheConfiguredPortForPrivateAndDomainNetworks()
    {
        var args = ServiceCommands.FirewallAddArgs(9100, @"C:\SM\SystemMonitor.Server.exe");
        Assert.Contains("localport=9100", args);
        Assert.Contains("dir=in", args);
        Assert.Contains("action=allow", args);
        Assert.Contains("protocol=TCP", args);
        Assert.Contains("profile=any", args);                   // новая сеть Windows «общедоступная»: иначе порт молча закрыт; защита — remoteip
        Assert.Contains(@"program=C:\SM\SystemMonitor.Server.exe", args);
        Assert.Contains($"name={ServiceCommands.FirewallRuleName}", args);
    }

    [Fact]
    public void FirewallRuleIsLimitedToTheAllowedNetworksNotTheWholePrivateSegment()
    {
        var args = ServiceCommands.FirewallAddArgs(9100, @"C:\SM\SystemMonitor.Server.exe", null, new[] { "192.168.0.0/16", "10.0.0.0/8" });
        Assert.Contains("remoteip=192.168.0.0/16,10.0.0.0/8", args);
    }

    [Fact]
    public void FirewallRuleFallsBackToTheLocalSubnetWhenNoNetworksAreListed()
    {
        Assert.Contains("remoteip=LocalSubnet", ServiceCommands.FirewallAddArgs(9100, "x.exe", null, Array.Empty<string>()));
        Assert.Contains("remoteip=LocalSubnet", ServiceCommands.FirewallAddArgs(9100, "x.exe"));
    }

    [Fact]
    public void EachServiceInstanceHasItsOwnFirewallRuleSoOneDoesNotRemoveAnothers()
    {
        Assert.Equal(ServiceCommands.FirewallRuleName, ServiceCommands.FirewallRuleFor(ServiceCommands.DefaultServiceName));
        Assert.Equal("System Monitor Server (SmSecond)", ServiceCommands.FirewallRuleFor("SmSecond"));
        Assert.Contains("name=System Monitor Server (SmSecond)", ServiceCommands.FirewallAddArgs(9101, "x.exe", ServiceCommands.FirewallRuleFor("SmSecond")));
        Assert.Contains("name=System Monitor Server (SmSecond)", ServiceCommands.FirewallDeleteArgs(ServiceCommands.FirewallRuleFor("SmSecond")));
    }

    [Fact]
    public void FirewallDeleteTargetsOnlyTheRuleWeCreated()
    {
        var args = ServiceCommands.FirewallDeleteArgs();
        Assert.Equal(["advfirewall", "firewall", "delete", "rule", $"name={ServiceCommands.FirewallRuleName}"], args);
    }
}

public class ProgramTests
{
    [Fact]
    public void UnsafePathOverrideIsExplicitAndDocumented()
    {
        Assert.False(CliArgs.Parse(["--install"]).AllowUnsafePath);
        var cli = CliArgs.Parse(["--install", "--allow-unsafe-path"]);
        Assert.True(cli.Install);
        Assert.True(cli.AllowUnsafePath);
        Assert.Contains("--allow-unsafe-path", CliArgs.Usage);
    }

    [Theory]
    [InlineData("0123456789 abcdef0123")]            // пробел внутри
    [InlineData("0123456789abcdef\n0123")]           // управляющий символ
    [InlineData("0123456789abcdefТокен1")]            // не ASCII: в заголовок HTTP не пройдёт
    public void TokensThatCouldNeverBeSentInAnHttpHeaderAreRefusedAtStartup(string token)
    {
        var problem = Program.Validate(new ServerConfig { RequireToken = true, Token = token });

        Assert.NotNull(problem);
        Assert.Contains("ASCII", problem);
    }

    [Theory]
    [InlineData("")]
    [InlineData("short")]
    [InlineData("с пробелом и кириллицей")]
    public void WithoutTheKeyTheTokenIsNotCheckedAtAll(string token) =>
        Assert.Null(Program.Validate(new ServerConfig { RequireToken = false, Token = token }));

    [Fact]
    public void ConnectionLinesInOpenModeSayNoKeyIsNeededAndHowToSwitchItOn()
    {
        var lines = Program.ConnectionLines(new ServerConfig { Port = 8086, Token = "old-token-0123456789" }, @"C:\x\server.json", ["192.168.2.5"]);
        var text = string.Join("\n", lines);

        Assert.Contains("не требуется", text);
        Assert.Contains("http://192.168.2.5:8086", text);
        Assert.Contains("requireToken", text);
        Assert.DoesNotContain("old-token-0123456789", text);     // старый токен не выводится: он не используется
    }

    [Fact]
    public void ConnectionLinesWithTheKeyPrintTheToken()
    {
        var lines = Program.ConnectionLines(new ServerConfig { Port = 9100, RequireToken = true, Token = "secret-token-0123456789" }, @"C:\x\server.json", ["10.0.0.7"]);
        var text = string.Join("\n", lines);

        Assert.Contains("secret-token-0123456789", text);
        Assert.Contains("http://10.0.0.7:9100", text);
        Assert.DoesNotContain("не требуется", text);
    }

    [Fact]
    public void CustomServiceNameIsPassedToTheServiceSoItFindsItsFirewallRule()
    {
        Assert.Equal("\"C:\\x\\s.exe\" --service --service-name \"SmTwo\"", ServiceCommands.ServiceCommandLine(@"C:\x\s.exe", null, "SmTwo"));
        // имя по умолчанию в командную строку не попадает: прежние службы остаются как были
        Assert.Equal("\"C:\\x\\s.exe\" --service", ServiceCommands.ServiceCommandLine(@"C:\x\s.exe", null, ServiceCommands.DefaultServiceName));
    }

    [Fact]
    public void TheServiceManagesItsFirewallRuleByDefault()
    {
        Assert.True(new ServerConfig().ManageFirewall);
        Assert.False(JsonSerializer.Deserialize<ServerConfig>("{\"manageFirewall\": false}", new JsonSerializerOptions(JsonSerializerDefaults.Web))!.ManageFirewall);
    }

    [Fact]
    public void InstallDriverFlagsAreParsed()
    {
        var plain = CliArgs.Parse(["--install-driver"]);
        Assert.True(plain.InstallDriver);
        Assert.Null(plain.DriverFile);
        Assert.False(plain.DriverFileMissing);

        var file = CliArgs.Parse(["--install-driver", "--driver-file", @"D:\dl\PawnIO_setup.exe"]);
        Assert.Equal(@"D:\dl\PawnIO_setup.exe", file.DriverFile);

        // значения нет: нельзя молча скачивать вместо файла, который имел в виду администратор
        Assert.True(CliArgs.Parse(["--install-driver", "--driver-file"]).DriverFileMissing);
        Assert.Contains("--install-driver", CliArgs.Usage);
        Assert.Contains("--driver-file", CliArgs.Usage);
    }

    [Fact]
    public void NonNumericPortIsReportedInsteadOfSilentlyUsingTheDefault()
    {
        var cli = CliArgs.Parse(new[] { "--install", "--port", "abc" });

        Assert.Null(cli.Port);
        Assert.Equal("abc", cli.InvalidPort);
        Assert.Equal("", CliArgs.Parse(new[] { "--install", "--port" }).InvalidPort);   // значения нет вообще
    }

    [Fact]
    public async Task UninstallDoesNotDependOnTheConfigFileBeingValid()
    {
        var bad = Path.Combine(Path.GetTempPath(), $"sm-bad-{Guid.NewGuid():N}.json");
        File.WriteAllText(bad, "{ это не json");
        try
        {
            // имя службы несуществующее и правило брандмауэра не трогаем: даже под администратором ничего чужого не удалится
            var code = await Program.Main(new[] { "--uninstall", "--service-name", "SmTestNoSuchService" + Guid.NewGuid().ToString("N")[..6], "--no-firewall", "--config", bad });

            Assert.NotEqual(2, code);          // 2 — «не удалось прочитать настройки»: до разбора конфига дело не должно доходить
        }
        finally { File.Delete(bad); }
    }

    private static ServerConfig Valid() => new() { RequireToken = true, Token = "0123456789abcdef0123" };

    [Fact]
    public void ValidConfigPasses() => Assert.Null(Program.Validate(Valid()));

    [Fact]
    public void BadListenPortNetworkOrTokenAreExplained()
    {
        Assert.Contains("listen", Program.Validate(new ServerConfig { Token = "0123456789abcdef0123", Listen = "not-an-ip" })!);
        Assert.Contains("порт", Program.Validate(new ServerConfig { Token = "0123456789abcdef0123", Port = 70000 })!, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("allowedNetworks", Program.Validate(new ServerConfig { Token = "0123456789abcdef0123", AllowedNetworks = ["192.168.0.0/99"] })!);
        Assert.Contains("Токен", Program.Validate(new ServerConfig { RequireToken = true, Token = "short" })!);
    }

    [Fact]
    public void CommandLineIsParsed()
    {
        var c = CliArgs.Parse(["--install", "--port", "9100", "--no-firewall", "--config", @"C:\c.json", "--service-name", "Foo"]);
        Assert.True(c.Install);
        Assert.Equal(9100, c.Port);
        Assert.True(c.NoFirewall);
        Assert.Equal(@"C:\c.json", c.ConfigPath);
        Assert.Equal("Foo", c.ServiceName);
        Assert.False(c.Uninstall);
        Assert.True(CliArgs.Parse(["--show-token", "--pause"]).ShowToken);
        Assert.True(CliArgs.Parse(["--service"]).Service);
    }

    [Fact]
    public void EnvironmentOverridesApplyToSourceAndInterval()
    {
        var oldS = Environment.GetEnvironmentVariable("SM_SERVER_SOURCE");
        var oldI = Environment.GetEnvironmentVariable("SM_SERVER_INTERVAL");
        try
        {
            Environment.SetEnvironmentVariable("SM_SERVER_SOURCE", "mock");
            Environment.SetEnvironmentVariable("SM_SERVER_INTERVAL", "300");
            var cfg = new ServerConfig();
            Program.ApplyEnvironmentOverrides(cfg);
            Assert.Equal("mock", cfg.Source);
            Assert.Equal(300, cfg.RefreshIntervalMs);
        }
        finally
        {
            Environment.SetEnvironmentVariable("SM_SERVER_SOURCE", oldS);
            Environment.SetEnvironmentVariable("SM_SERVER_INTERVAL", oldI);
        }
    }
}
