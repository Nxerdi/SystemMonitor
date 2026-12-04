using SystemMonitor.Hardware.Native.Tuning;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Microsoft.Extensions.Hosting.WindowsServices;
using SystemMonitor.Services;

namespace SystemMonitor.Server;

public sealed class Program
{
    private Program() { }

    public static async Task<int> Main(string[] args)
    {
        var cli = CliArgs.Parse(args);

        if (cli.Help) { Console.WriteLine(CliArgs.Usage); return 0; }
        if (cli.Version) { Console.WriteLine($"SystemMonitor.Server {ServerApp.Version}"); return 0; }
        if (cli.InvalidPort != null) { Console.Error.WriteLine($"Некорректный порт: '{cli.InvalidPort}' (нужно число от 1 до 65535)."); return 2; }

        // удаление службы не читает настройки: опечатка в server.json не должна оставлять службу и правило брандмауэра
        // со ссылкой на удалённый exe
        if (cli.Uninstall)
            return ServiceCommands.Uninstall(cli.ServiceName ?? ServiceCommands.DefaultServiceName, removeFirewall: !cli.NoFirewall, Console.Out);

        // драйвер PawnIO ставится до службы и не зависит от настроек: установщик зовёт это до --install
        if (cli.InstallDriver)
        {
            if (cli.DriverFileMissing) { Console.Error.WriteLine("--driver-file требует путь к PawnIO_setup.exe."); return PawnIoSetup.ExitBadArguments; }
            return await PawnIoSetup.RunAsync(cli.DriverFile, Console.Out);
        }

        ServerConfig cfg;
        string configPath;
        try
        {
            configPath = ServerConfigStore.ResolvePath(cli.ConfigPath);
            cfg = ServerConfigStore.LoadOrCreate(configPath, out _);
            ApplyEnvironmentOverrides(cfg);
            if (cli.Port is { } port) cfg.Port = port;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Не удалось прочитать настройки: {ex.Message}");
            return 2;
        }

        cfg.GpuProfilesPath = Path.Combine(Path.GetDirectoryName(configPath)!, "gpu-profiles.json");
        if (args.Contains("--enable-gpu-control") || args.Contains("--show-gpu-control") || args.Contains("--disable-gpu-control"))
        {
            if (!ServiceCommands.IsAdministrator()) { Console.Error.WriteLine("Нужны права администратора."); return 2; }
            if (args.Contains("--enable-gpu-control"))
            {
                cfg.GpuControlEnabled = true;
                if (!TuningSignature.ValidKey(cfg.GpuControlKey)) cfg.GpuControlKey = TuningSignature.NewKey();
                ServerConfigStore.Save(configPath, cfg);
            }
            if (args.Contains("--disable-gpu-control")) { cfg.GpuControlEnabled = false; ServerConfigStore.Save(configPath, cfg); }
            Console.WriteLine(cfg.GpuControlEnabled ? "Управление GPU включено. Ключ сопряжения:" : "Управление GPU выключено.");
            if (cfg.GpuControlEnabled) Console.WriteLine(cfg.GpuControlKey);
            Console.WriteLine("Перезапустите службу SystemMonitorServer, если она уже работает.");
            if (cli.Pause) { Console.WriteLine("Нажмите Enter…"); Console.ReadLine(); }
            return 0;
        }

        // журнал только рядом с настройками: запасной каталог в общем Temp службе с правами SYSTEM не нужен
        AppLog.Init(Path.Combine(Path.GetDirectoryName(configPath)!, "logs"), cfg.Debug, tempFallback: false);

        var problem = Validate(cfg);
        if (problem != null) { Console.Error.WriteLine(problem); AppLog.Error(problem); return 2; }

        var exe = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "SystemMonitor.Server.exe");
        var serviceName = cli.ServiceName ?? ServiceCommands.DefaultServiceName;

        if (cli.Install)
        {
            // порт, выбранный при установке, и отказ от управления брандмауэром запоминаются
            var manage = !cli.NoFirewall;
            if (cli.Port is not null || cfg.ManageFirewall != manage) { cfg.ManageFirewall = manage; ServerConfigStore.Save(configPath, cfg); }
            // путь к настройкам запоминается в командной строке службы, только если он не стандартный
            var customConfig = cli.ConfigPath != null || Environment.GetEnvironmentVariable("SM_SERVER_CONFIG") != null ? configPath : null;
            var code = ServiceCommands.Install(serviceName, exe, cfg, firewall: !cli.NoFirewall, Console.Out, customConfig, allowUnsafePath: cli.AllowUnsafePath);
            if (code == 0)
                Console.WriteLine($"Готово. Адрес: http://<адрес этой машины>:{cfg.Port}. " +
                                  (cfg.RequireToken ? "Ключ: SystemMonitor.Server.exe --show-token" : "Ключ для подключения не нужен."));
            return code;
        }
        if (cli.ShowToken)
        {
            PrintConnectionDetails(cfg, configPath);
            if (cli.Pause) { Console.WriteLine(); Console.Write("Нажмите Enter, чтобы закрыть окно…"); Console.ReadLine(); }
            return 0;
        }

        var asService = cli.Service || WindowsServiceHelpers.IsWindowsService();
        if (asService && cfg.ManageFirewall) ServiceCommands.EnsureFirewallRule(serviceName, exe, cfg);
        try
        {
            var app = ServerApp.Create(args, cfg, asService);
            AppLog.Info($"SystemMonitor.Server {ServerApp.Version} слушает {cfg.Listen}:{cfg.Port} (источник {cfg.Source}, " +
                        $"{(ServiceCommands.IsAdministrator() ? "администратор" : "БЕЗ прав администратора")}, служба: {asService}, " +
                        $"{(cfg.RequireToken ? "доступ по ключу" : "доступ без ключа")})");
            if (!asService)
            {
                Console.WriteLine($"SystemMonitor.Server {ServerApp.Version}: http://{cfg.Listen}:{cfg.Port}  (Ctrl+C — остановить)");
                Console.WriteLine($"Конфиг: {configPath}");
                Console.WriteLine(cfg.RequireToken
                    ? "Ключ и адреса для подключения: SystemMonitor.Server.exe --show-token"
                    : "Ключ не нужен. Адреса для подключения: SystemMonitor.Server.exe --show-token");
            }
            await app.RunAsync();
            return 0;
        }
        catch (Exception ex)
        {
            AppLog.Error("сервер остановлен из-за ошибки", ex);
            Console.Error.WriteLine($"Ошибка запуска: {ex.Message}");
            return 1;
        }
    }

    /// <summary>Переменные для тестов и отладки: SM_SERVER_SOURCE, SM_SERVER_INTERVAL.</summary>
    internal static void ApplyEnvironmentOverrides(ServerConfig cfg)
    {
        var source = Environment.GetEnvironmentVariable("SM_SERVER_SOURCE");
        if (!string.IsNullOrWhiteSpace(source)) cfg.Source = source;
        if (int.TryParse(Environment.GetEnvironmentVariable("SM_SERVER_INTERVAL"), out var ms)) cfg.RefreshIntervalMs = ms;
    }

    /// <summary>Проверка настроек до запуска: опечатка в конфиге должна давать понятную ошибку, а не «ничего не слушает».</summary>
    internal static string? Validate(ServerConfig cfg)
    {
        if (!IPAddress.TryParse(cfg.Listen, out _)) return $"Некорректный адрес в «listen»: '{cfg.Listen}' (пример: 0.0.0.0 или 127.0.0.1).";
        if (cfg.Port is < 1 or > 65535) return $"Некорректный порт: {cfg.Port}.";
        var bad = NetworkFilter.Invalid(cfg.AllowedNetworks);
        if (bad.Count > 0) return $"Некорректные сети в «allowedNetworks»: {string.Join(", ", bad)} (формат: 192.168.0.0/16).";
        // токен проверяется, только если ключ включён: без requireToken он не используется (в файле может остаться старый)
        if (!cfg.RequireToken) return null;
        if (cfg.Token.Length < 16) return "Токен слишком короткий (нужно не меньше 16 символов).";
        // в заголовок HTTP попадают только печатные ASCII-символы: токен с пробелом внутри или кириллицей клиент не сможет отправить
        if (cfg.Token.Any(ch => ch < 0x21 || ch > 0x7E)) return "Токен должен состоять из печатных ASCII-символов без пробелов.";
        return null;
    }

    private static void PrintConnectionDetails(ServerConfig cfg, string configPath)
    {
        foreach (var line in ConnectionLines(cfg, configPath, LocalAddresses())) Console.WriteLine(line);
    }

    /// <summary>Текст для <c>--show-token</c>: без ключа — только адреса и подсказка, как его включить; с ключом — ещё и токен.</summary>
    internal static IReadOnlyList<string> ConnectionLines(ServerConfig cfg, string configPath, IEnumerable<string> addresses)
    {
        var lines = new List<string>
        {
            $"SystemMonitor.Server {ServerApp.Version}",
            $"Машина:  {cfg.EffectiveName}",
            $"Порт:    {cfg.Port}",
            cfg.RequireToken ? $"Ключ:    {cfg.Token}" : "Ключ:    не требуется",
            $"Конфиг:  {configPath}",
            "",
            "Адреса для подключения (в основном приложении: «+» → «Найти в сети», либо SM-server → IP и порт):"
        };
        lines.AddRange(addresses.Select(ip => $"  http://{ip}:{cfg.Port}"));
        lines.Add("");
        lines.Add(cfg.RequireToken
            ? "Ключ даёт доступ к данным датчиков этой машины — не публикуйте его."
            : "Данные датчиков видны всем адресам из allowedNetworks (по умолчанию — только локальные сети). " +
              "Чтобы потребовать ключ, укажите \"requireToken\": true в server.json и перезапустите службу.");
        return lines;
    }

    private static IEnumerable<string> LocalAddresses()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                .Select(a => a.Address)
                .Where(a => a.AddressFamily == AddressFamily.InterNetwork && !a.ToString().StartsWith("169.254."))
                .Select(a => a.ToString())
                .Distinct()
                .ToList();
        }
        catch { return Array.Empty<string>(); }
    }
}

internal sealed class CliArgs
{
    public bool Help, Version, Install, Uninstall, ShowToken, Pause, NoFirewall, Service, AllowUnsafePath, InstallDriver;
    public string? ConfigPath, ServiceName, DriverFile;
    /// --driver-file без значения: молча скачивать вместо указанного файла нельзя.
    public bool DriverFileMissing;
    public int? Port;
    /// Значение --port, которое не удалось разобрать: молча взять порт по умолчанию нельзя, это скрыло бы ошибку установки.
    public string? InvalidPort;

    public const string Usage = """
        SystemMonitor.Server — отдаёт данные датчиков этой машины по протоколу SM (только чтение; ключ — по желанию, requireToken в server.json).

          (без аргументов)      запустить в консоли
          --install             установить и запустить службу Windows + правило брандмауэра (нужен администратор)
          --allow-unsafe-path   разрешить --install из небезопасного каталога exe (для разработки, риск подмены службы)
          --uninstall           остановить и удалить службу и правило брандмауэра
          --install-driver      скачать и установить драйвер PawnIO (датчики температур и мощности), если его нет (нужен администратор)
          --driver-file путь    с --install-driver: взять PawnIO_setup.exe из файла (без интернета; контрольная сумма проверяется)
          --enable-gpu-control  включить управление GPU и показать отдельный ключ сопряжения
          --show-gpu-control    показать ключ управления GPU (администратор)
          --disable-gpu-control выключить управление GPU (после перезапуска службы)
          --show-token          показать адреса и порт для подключения (и ключ, если он включён)
          --port N              порт (с --install запоминается в конфиге)
          --config путь         файл настроек (по умолчанию %ProgramData%\SystemMonitor.Server\server.json)
          --no-firewall         не трогать правило брандмауэра
          --service-name имя    имя службы (по умолчанию SystemMonitorServer)
          --version             версия
        """;

    public static CliArgs Parse(string[] args)
    {
        var c = new CliArgs();
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--help" or "-h" or "/?": c.Help = true; break;
                case "--version": c.Version = true; break;
                case "--install": c.Install = true; break;
                case "--allow-unsafe-path": c.AllowUnsafePath = true; break;
                case "--uninstall": c.Uninstall = true; break;
                case "--install-driver": c.InstallDriver = true; break;
                case "--driver-file" when i + 1 < args.Length: c.DriverFile = args[++i]; break;
                case "--driver-file": c.DriverFileMissing = true; break;
                case "--show-token": c.ShowToken = true; break;
                case "--pause": c.Pause = true; break;
                case "--no-firewall": c.NoFirewall = true; break;
                case "--service": c.Service = true; break;
                case "--config" when i + 1 < args.Length: c.ConfigPath = args[++i]; break;
                case "--service-name" when i + 1 < args.Length: c.ServiceName = args[++i]; break;
                case "--port" when i + 1 < args.Length:
                    if (int.TryParse(args[i + 1], out var p)) c.Port = p; else c.InvalidPort = args[i + 1];
                    i++;
                    break;
                case "--port": c.InvalidPort = ""; break;
            }
        }
        return c;
    }
}
