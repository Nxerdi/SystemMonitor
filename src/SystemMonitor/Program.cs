using System.Diagnostics;
using System.Security.Principal;
using System.Text.Json;
using System.Text.Json.Nodes;
using SystemMonitor;
using SystemMonitor.Api;
using SystemMonitor.Configuration;
using SystemMonitor.Hardware;
using SystemMonitor.Monitoring;
using SystemMonitor.Services;

public partial class Program
{
    public sealed class CliArgs
    {
        public string? ConfigPath;
        public int? Port;
        public string? Source;
        public bool NoBrowser;
        public bool NoElevate;
        public bool NoTray;
        public bool NoWindow;
        public bool Debug;
        public bool ElevatedChild;
    }

    public static async Task<int> Main(string[] args)
    {
        // Числа, даты и сравнения — как в invariant-сборке (разделитель «.», без локали системы), хотя сама глобализация включена:
        // она нужна WinForms, чтобы смена раскладки клавиатуры не роняла приложение (см. InvariantGlobalization в csproj).
        UseInvariantFormatting();
        var cli = ParseArgs(args);

        // без трея (терминал, CI, тесты) вывод должен быть виден сразу;
        // с треем консоль не создаётся, пока её не попросят из меню
        if (OperatingSystem.IsWindows() && !UseTray(cli)) ConsoleWindow.AttachToTerminal();
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }

        var exeDir = AppContext.BaseDirectory;
        var cfgPath = cli.ConfigPath ?? Path.Combine(exeDir, "config.json");

        var cfg = ConfigService.Load(cfgPath);
        ApplyOverrides(cfg, cli);
        ApplyEnv(cfg);

        AppLog.Init(Path.Combine(exeDir, "logs"), cfg.Debug);
        AppLog.Info($"SystemMonitor starting (config: {cfgPath})");

        // падение процесса без записи в журнале невозможно разбирать: логируем фатальные и забытые исключения
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            AppLog.Error("unhandled exception, process is terminating", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            AppLog.Warn($"unobserved task exception: {e.Exception.GetBaseException().Message}");
            e.SetObserved();
        };

        var elevated = IsElevated();
        if (!elevated && cfg.RequireElevation && !cli.NoElevate && !cli.ElevatedChild && OperatingSystem.IsWindows())
        {
            if (TryRelaunchElevated(args)) return 0;
            AppLog.Warn("UAC declined or unavailable, continuing WITHOUT admin rights");
            elevated = IsElevated();
        }

        // Task Scheduler can start this process at BELOW_NORMAL (task Priority=7).
        // Restore a normal interactive priority so the monitor/overlay remains responsive in games.
        if (OperatingSystem.IsWindows())
        {
            try
            {
                using var process = Process.GetCurrentProcess();
                process.PriorityClass = ProcessPriorityClass.Normal;
                AppLog.Info("process priority set to Normal");
            }
            catch (Exception ex) { AppLog.Warn($"cannot set process priority: {ex.Message}"); }
        }

        // второй экземпляр упирался в занятый порт и оставлял иконку в трее без сервера;
        // охраняем только настоящее приложение с треем — тесты и запуски из терминала (--no-tray) не затрагиваются
        SingleInstanceGuard? instanceGuard = null;
        if (OperatingSystem.IsWindows() && UseTray(cli) && Environment.GetEnvironmentVariable("SM_ALLOW_MULTIPLE") != "1")
        {
            instanceGuard = SingleInstanceGuard.TryAcquire(@"Local\SystemMonitor.SingleInstance");
            if (instanceGuard is null)
            {
                AppLog.Warn("another SystemMonitor instance is already running, exiting");
                return 0;
            }
        }
        // охранник живёт до конца Main (using над null допустим)
        using var instanceScope = instanceGuard;

        var url = $"http://{cfg.Server.Host}:{cfg.Server.Port}";

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = Array.Empty<string>(),
            ContentRootPath = exeDir,
            WebRootPath = Path.Combine(exeDir, "wwwroot")
        });
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls(url);

        // тела запросов приходят в том же snake_case, в каком мы отдаём ответы
        builder.Services.ConfigureHttpJsonOptions(o =>
        {
            o.SerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.SnakeCaseLower;
            o.SerializerOptions.PropertyNameCaseInsensitive = true;
        });

        builder.Services.AddSingleton(cfg);
        builder.Services.AddSingleton(new RuntimeInfo { Elevated = elevated, ConfigPath = cfgPath });
        builder.Services.AddSingleton<SourceResolverHolder>();
        builder.Services.AddSingleton<TabRegistry>();
        builder.Services.AddSingleton(sp => sp.GetRequiredService<TabRegistry>().GetOrCreateLocal());
        builder.Services.AddSingleton<BroadcastService>(sp => new BroadcastService(
            sp.GetRequiredService<TabRegistry>(),
            () => ApiEndpoints.ConfigPayload(App)));
        builder.Services.AddSingleton<SmartService>();
        builder.Services.AddSingleton<OsTweaksService>();
        builder.Services.AddSingleton<AlertService>();
        // коллектор и наблюдатель за играми нужны и как сервисы, и как объекты для API/трея
        builder.Services.AddSingleton<CollectorService>();
        builder.Services.AddHostedService(sp => sp.GetRequiredService<CollectorService>());
        builder.Services.AddSingleton<GameModeService>();
        builder.Services.AddHostedService(sp => sp.GetRequiredService<GameModeService>());
        builder.Services.AddSingleton<FpsService>();
        builder.Services.AddHostedService(sp => sp.GetRequiredService<FpsService>());
        builder.Services.AddSingleton<OverlayBridge>();
        builder.Services.AddSingleton<RemoteManagerService>();
        builder.Services.AddSingleton<GpuControlService>();
        // remote collectors are owned/started by the manager (dynamic add/remove)
        builder.Services.AddHostedService(sp => sp.GetRequiredService<RemoteManagerService>());

        var app = builder.Build();
        App = app;
        // чужие страницы не должны ходить в локальный API (DNS-ребиндинг, кросс-сайтовые запросы)
        LocalApiGuard.Use(app, cfg.Server.Host);

        // тревоги: события уходят в браузер и (ниже, при наличии трея) во всплывашку
        var alerts = app.Services.GetRequiredService<AlertService>();
        var broadcast = app.Services.GetRequiredService<BroadcastService>();
        broadcast.AlertsPayloadProvider = () => ApiEndpoints.AlertsPayload(App);
        alerts.Raised += broadcast.PublishAlert;
        app.Services.GetRequiredService<RemoteManagerService>().Alerts = alerts;
        app.Services.GetRequiredService<GameModeService>().Changed +=
            () => broadcast.PublishGameMode(ApiEndpoints.GameModePayload(App));

        app.UseDefaultFiles();
        app.UseStaticFiles(new StaticFileOptions { OnPrepareResponse = SetCacheHeaders });
        app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(30) });
        ApiEndpoints.Map(app);
        GpuControlEndpoints.Map(app);
        app.MapFallbackToFile("index.html", new StaticFileOptions { OnPrepareResponse = SetCacheHeaders });

        var useWindow = UseTray(cli) && UseWindow(cfg, cli);
        cfg.Window.Enabled = useWindow;

        var lifetime = app.Lifetime;
        var serverReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lifetime.ApplicationStarted.Register(() =>
        {
            AppLog.Info($"listening on {url}");
            _ = app.Services.GetRequiredService<GpuControlService>();
            serverReady.TrySetResult();
            // publish-папка могла смениться — задача автозапуска должна указывать на текущий exe
            if (UseTray(cli) && OperatingSystem.IsWindows()) _ = Task.Run(AutoStart.RefreshPathIfNeeded);
            // при своём окне браузер не открываем — иначе дашборд откроется дважды
            var openBrowser = !useWindow && cfg.Server.OpenBrowser && !cli.NoBrowser &&
                              Environment.GetEnvironmentVariable("SM_NO_BROWSER") != "1";
            if (openBrowser)
            {
                _ = Task.Run(async () =>
                {
                    await Task.Delay(600);
                    BrowserLauncher.Open(url);
                });
            }
        });

        var runTask = app.RunAsync();
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lifetime.ApplicationStopped.Register(() => stopped.TrySetResult());

        if (UseTray(cli))
        {
            RunTrayUi(new TrayOptions
            {
                Url = url,
                ExitApp = lifetime.StopApplication,
                Alerts = alerts,
                GameMode = app.Services.GetRequiredService<GameModeService>(),
                Config = cfg,
                ServerReady = serverReady.Task,
                SaveConfig = () => ConfigService.Save(cfgPath, cfg),
                OverlayBridge = app.Services.GetRequiredService<OverlayBridge>()
            });
            try { await stopped.Task.WaitAsync(TimeSpan.FromSeconds(10)); }
            catch (TimeoutException) { }
        }

        try { await runTask; } catch (OperationCanceledException) { }
        AppLog.Info("SystemMonitor stopped");
        return 0;
    }

    public static WebApplication App { get; private set; } = null!;

    /// <summary>
    /// UI живёт на отдельном STA-потоке. [STAThread] на async Main не действует
    /// (входной поток остаётся MTA), а WebView2 в MTA падает с RPC_E_CHANGED_MODE.
    /// Блокируемся на Join ровно так же, как раньше блокировались на Application.Run.
    /// </summary>
    private static void RunTrayUi(TrayOptions options)
    {
        var ui = new Thread(() =>
        {
            // до создания первого контрола — иначе визуальные стили не применятся
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using var tray = new TrayApplicationContext(options);
            Application.Run(tray);
        })
        {
            IsBackground = false,
            Name = "SystemMonitor UI"
        };
        ui.SetApartmentState(ApartmentState.STA);
        ui.Start();
        ui.Join();
    }

    /// <summary>
    /// index.html не кэшируем: иначе после обновления версии и окно, и браузер
    /// показывают старую разметку со ссылками на исчезнувшие ассеты. Сами ассеты
    /// Vite именует с хэшем, их можно держать в кэше сколько угодно.
    /// </summary>
    private static void SetCacheHeaders(Microsoft.AspNetCore.StaticFiles.StaticFileResponseContext ctx)
    {
        var path = ctx.File.Name;
        var headers = ctx.Context.Response.Headers;
        if (path.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
            headers.CacheControl = "no-cache, no-store, must-revalidate";
        else if (ctx.Context.Request.Path.StartsWithSegments("/assets"))
            headers.CacheControl = "public, max-age=31536000, immutable";
        else
            headers.CacheControl = "no-cache";
    }

    /// Своё окно (WebView2) вместо вкладки браузера; без трея бессмысленно.
    private static bool UseWindow(AppConfig cfg, CliArgs cli)
    {
        if (cli.NoWindow) return false;
        if (Environment.GetEnvironmentVariable("SM_NO_WINDOW") == "1") return false;
        return cfg.Window.Enabled && OperatingSystem.IsWindows();
    }

    private static bool UseTray(CliArgs cli)
    {
        if (cli.NoTray) return false;
        if (Environment.GetEnvironmentVariable("SM_NO_TRAY") == "1") return false;
        return OperatingSystem.IsWindows();
    }

    // ---------- args / env ----------

    /// <summary>
    /// InvariantCulture для всех потоков, включая пул и Kestrel: форматирование не зависит от локали Windows (у пользователя ru-RU с запятой
    /// в дробях), а культуры по LCID при этом создаются — это нужно WinForms при смене раскладки.
    /// </summary>
    internal static void UseInvariantFormatting()
    {
        var invariant = System.Globalization.CultureInfo.InvariantCulture;
        System.Globalization.CultureInfo.DefaultThreadCurrentCulture = invariant;
        System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = invariant;
        System.Globalization.CultureInfo.CurrentCulture = invariant;
        System.Globalization.CultureInfo.CurrentUICulture = invariant;
    }

    internal static CliArgs ParseArgs(string[] args)
    {
        var cli = new CliArgs();
        for (int i = 0; i < args.Length; i++)
        {
            var a = args[i];
            switch (a)
            {
                case "--config" when i + 1 < args.Length: cli.ConfigPath = args[++i]; break;
                case "--port" when i + 1 < args.Length && int.TryParse(args[++i], out var p): cli.Port = p; break;
                case "--source" when i + 1 < args.Length: cli.Source = args[++i]; break;
                case "--no-browser": cli.NoBrowser = true; break;
                case "--no-elevate": cli.NoElevate = true; break;
                case "--no-tray": cli.NoTray = true; break;
                case "--no-window": cli.NoWindow = true; break;
                case "--debug": cli.Debug = true; break;
                case "--elevated-child": cli.ElevatedChild = true; break;
                case "--help" or "-h":
                    // WinExe: своей консоли нет, справку надо вывести в родительскую
                    if (OperatingSystem.IsWindows()) ConsoleWindow.AttachToTerminal();
                    Console.WriteLine("Usage: SystemMonitor [--config path] [--port N] [--source auto|composite|native|embedded|wmi|mock] [--no-browser] [--no-elevate] [--no-tray] [--no-window] [--debug]");
                    Environment.Exit(0);
                    break;
            }
        }
        return cli;
    }

    internal static void ApplyOverrides(AppConfig cfg, CliArgs cli)
    {
        if (cli.Port.HasValue) cfg.Server.Port = cli.Port.Value;
        if (!string.IsNullOrEmpty(cli.Source)) cfg.Collector.Source = cli.Source!;
        if (cli.Debug) cfg.Debug = true;
        if (cli.NoElevate) cfg.RequireElevation = false;
    }

    internal static void ApplyEnv(AppConfig cfg)
    {
        MergeJsonFileFromEnv(cfg);
        if (int.TryParse(Environment.GetEnvironmentVariable("SM_PORT"), out var port))
            cfg.Server.Port = port;
        var src = Environment.GetEnvironmentVariable("SM_SOURCE");
        if (!string.IsNullOrEmpty(src)) cfg.Collector.Source = src!;
        if (int.TryParse(Environment.GetEnvironmentVariable("SM_REFRESH_MS"), out var ms))
            cfg.Collector.RefreshIntervalMs = ms;
        if (Environment.GetEnvironmentVariable("SM_DEBUG") == "1") cfg.Debug = true;
        if (Environment.GetEnvironmentVariable("SM_NO_ELEVATE") == "1") cfg.RequireElevation = false;
    }

    private static void MergeJsonFileFromEnv(AppConfig cfg)
    {
        var json = Environment.GetEnvironmentVariable("SM_CONFIG_JSON");
        if (string.IsNullOrWhiteSpace(json)) return;
        try
        {
            var node = JsonSerializer.SerializeToNode(cfg, ConfigService.JsonOpts)!;
            var patch = JsonNode.Parse(json);
            if (patch != null) DeepMerge(node, patch);
            var merged = node.Deserialize<AppConfig>(ConfigService.JsonOpts);
            if (merged != null) CopyInto(merged, cfg);
        }
        catch (Exception ex)
        {
            AppLog.Error("SM_CONFIG_JSON merge failed", ex);
        }
    }

    private static void CopyInto(AppConfig from, AppConfig to)
    {
        to.Server = from.Server;
        to.Collector = from.Collector;
        to.Thresholds = from.Thresholds;
        to.History = from.History;
        to.Dashboard = from.Dashboard;
        to.Remotes = from.Remotes;
        to.Debug = from.Debug;
        to.RequireElevation = from.RequireElevation;
    }

    private static void DeepMerge(JsonNode target, JsonNode patch)
    {
        if (target is JsonObject tObj && patch is JsonObject pObj)
        {
            foreach (var (key, value) in pObj)
            {
                if (value == null) { tObj.Remove(key); continue; }
                if (tObj[key] is JsonObject && value is JsonObject innerPatch)
                {
                    DeepMerge(tObj[key]!, innerPatch);
                }
                else
                {
                    tObj[key] = value.DeepClone();
                }
            }
        }
        else if (target is JsonArray || target is JsonValue)
        {
            throw new InvalidOperationException("merge into non-object target");
        }
    }

    // ---------- elevation ----------

    internal static bool IsElevated()
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            using var id = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch { return false; }
    }

    /// Склейка аргументов командной строки по правилам CommandLineToArgvW: путь с пробелами остаётся одним аргументом.
    internal static string BuildRelaunchArguments(IEnumerable<string> args)
    {
        var sb = new System.Text.StringBuilder();
        var first = true;
        foreach (var arg in args)
        {
            if (!first) sb.Append(' ');
            first = false;
            if (arg.Length == 0)
            {
                sb.Append("\"\"");
            }
            else if (!arg.Contains(' ') && !arg.Contains('\t') && !arg.Contains('"'))
            {
                sb.Append(arg);
            }
            else
            {
                sb.Append('"');
                var backslashes = 0;
                foreach (var c in arg)
                {
                    if (c == '\\')
                    {
                        backslashes++;
                    }
                    else if (c == '"')
                    {
                        // слэши перед кавычкой удваиваются, сама кавычка экранируется
                        sb.Append('\\', backslashes * 2).Append("\\\"");
                        backslashes = 0;
                    }
                    else
                    {
                        sb.Append('\\', backslashes).Append(c);
                        backslashes = 0;
                    }
                }
                // слэши перед закрывающей кавычкой тоже удваиваются
                sb.Append('\\', backslashes * 2).Append('"');
            }
        }
        return sb.ToString();
    }

    private static bool TryRelaunchElevated(string[] args)
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe)) return false;
            var psi = new ProcessStartInfo(exe)
            {
                Arguments = BuildRelaunchArguments(args.Concat(new[] { "--elevated-child" })),
                UseShellExecute = true,
                Verb = "runas"
            };
            Process.Start(psi);
            AppLog.Info("relaunched with elevation");
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Info($"elevation relaunch not performed: {ex.GetType().Name}");
            return false;
        }
    }
}
