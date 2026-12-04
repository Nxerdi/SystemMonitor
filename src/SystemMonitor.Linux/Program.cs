using SystemMonitor.Central;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using SystemMonitor;
using SystemMonitor.Api;
using SystemMonitor.Configuration;
using SystemMonitor.Hardware;
using SystemMonitor.Services;

/// <summary>
/// Linux-версия System Monitor: тот же сервер и веб-интерфейс, что у Windows-версии, но без трея и WebView2.
/// Окно — это браузер (режим приложения Chromium, если он установлен), открытый на http://127.0.0.1:8080.
/// </summary>
public partial class Program
{
    public const string AppVersion = "2.9.0";

    public sealed class CliArgs
    {
        public string? ConfigPath;
        public int? Port;
        public string? Source;
        public bool NoBrowser;
        public bool Debug;
        public bool Version;
        public bool Help;
        public bool Stop;
        public bool Diagnose;
    }

    public static async Task<int> Main(string[] args)
    {
        var cli = ParseArgs(args);
        if (cli.Help)
        {
            Console.WriteLine(Usage);
            return 0;
        }
        if (cli.Version)
        {
            Console.WriteLine($"systemmonitor {AppVersion}");
            return 0;
        }

        if (cli.Diagnose) return Diagnostics.Run(Console.Out);

        var paths = LinuxPaths.Resolve(cli.ConfigPath);
        var cfg = ConfigService.Load(paths.Config);
        ApplyOverrides(cfg, cli);
        ApplyEnv(cfg);

        AppLog.Init(paths.LogDir, cfg.Debug);
        AppLog.Info($"systemmonitor {AppVersion} starting (config: {paths.Config})");

        var url = $"http://{cfg.Server.Host}:{cfg.Server.Port}";
        var openBrowser = ShouldOpenBrowser(cfg, cli);

        // у приложения нет трея, поэтому остановить фоновую копию можно командой (и кнопкой в настройках)
        if (cli.Stop) return await StopRunning(url);

        // одна копия на пользователя: запущенное приложение просто показывает окно, а не падает на занятом порту
        if (Environment.GetEnvironmentVariable("SM_NO_SINGLE_INSTANCE") != "1" && await AlreadyRunning(url))
        {
            AppLog.Info($"already running on {url}");
            if (openBrowser) BrowserLauncher.Open(url, cfg.Window.Enabled);
            return 0;
        }

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = Array.Empty<string>(),
            ContentRootPath = AppContext.BaseDirectory,
            WebRootPath = Path.Combine(AppContext.BaseDirectory, "wwwroot")
        });
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls(url);

        // тела запросов приходят в том же snake_case, в каком мы отдаём ответы
        builder.Services.ConfigureHttpJsonOptions(o =>
        {
            o.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower;
            o.SerializerOptions.PropertyNameCaseInsensitive = true;
        });

        builder.Services.AddSingleton(cfg);
        builder.Services.AddSingleton(new RuntimeInfo { Elevated = IsRoot(), ConfigPath = paths.Config });
        builder.Services.AddSingleton<SourceResolverHolder>();
        builder.Services.AddSingleton<TabRegistry>();
        builder.Services.AddSingleton(sp => sp.GetRequiredService<TabRegistry>().GetOrCreateLocal());
        builder.Services.AddSingleton<BroadcastService>(sp => new BroadcastService(
            sp.GetRequiredService<TabRegistry>(),
            () => ApiEndpoints.ConfigPayload(App)));
        builder.Services.AddSingleton<SmartService>();
        builder.Services.AddSingleton<AlertService>();
        builder.Services.AddSingleton<CollectorService>();
        builder.Services.AddHostedService(sp => sp.GetRequiredService<CollectorService>());
        builder.Services.AddSingleton<GameModeService>();
        builder.Services.AddHostedService(sp => sp.GetRequiredService<GameModeService>());
        builder.Services.AddSingleton<RemoteManagerService>();
        builder.Services.AddSingleton<GpuControlService>();
        bool central = File.Exists(Environment.GetEnvironmentVariable("SM_CENTRAL_CONFIG") ?? "/etc/systemmonitor/central.json");
        if (central)
        {
            builder.Services.AddSingleton<CentralSettingsStore>();
            builder.Services.AddSingleton<TelegramSettings>();
            builder.Services.AddSingleton<ApiAccess>();
            builder.Services.AddSingleton<IncidentStore>();
            builder.Services.AddSingleton<CentralMonitor>();
            builder.Services.AddSingleton<NetworkHealthMonitor>();
            builder.Services.AddSingleton<ProxmoxMonitor>();
            builder.Services.AddSingleton<MiningMonitor>();
            builder.Services.AddHostedService(sp => sp.GetRequiredService<CentralMonitor>());
        }
        builder.Services.AddHostedService(sp => sp.GetRequiredService<RemoteManagerService>());

        bool webAuth = CentralWebAuth.Configure(builder.Services);

        var app = builder.Build();
        App = app;
        LocalApiGuard.Use(app, cfg.Server.Host);
        if (central) ApiAccess.Use(app);
        if (webAuth) CentralWebAuth.Use(app);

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
        if (central)
        {
            CentralEndpoints.Map(app);
            ApiV1.Map(app);
            ControlApi.Map(app);
            IntegrationEndpoints.Map(app);
            ProxmoxEndpoints.Map(app);
            app.MapGet("/api/mining", (MiningMonitor monitor) => Results.Json(new { monitor.Configured, error = monitor.ConfigurationError, sources = monitor.Status, pearl_yield = monitor.Yield }, JsonOpts.Default));
            app.MapGet("/api/mining/history", (MiningMonitor monitor, string id, string algorithm) => Results.Json(monitor.History(id, algorithm), JsonOpts.Default));
        }
        // остановка приложения: только с этой машины (loopback); страницы чужих сайтов сюда не доходят — см. LocalApiGuard
        app.MapPost("/api/shutdown", (HttpContext ctx) =>
        {
            if (ctx.Connection.RemoteIpAddress is not { } ip || !System.Net.IPAddress.IsLoopback(ip))
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            AppLog.Info("shutdown requested over the API");
            _ = Task.Run(async () => { await Task.Delay(300); app.Lifetime.StopApplication(); });
            return Results.Json(new { ok = true });
        });
        app.MapFallbackToFile("index.html", new StaticFileOptions { OnPrepareResponse = SetCacheHeaders });

        app.Lifetime.ApplicationStarted.Register(() =>
        {
            AppLog.Info($"listening on {url}");
            Console.WriteLine($"System Monitor: {url}");
            if (!openBrowser) return;
            _ = Task.Run(async () =>
            {
                await Task.Delay(600);
                BrowserLauncher.Open(url, cfg.Window.Enabled);
            });
        });

        try { await app.RunAsync(); }
        catch (OperationCanceledException) { }
        catch (IOException ex) when (ex.InnerException is System.Net.Sockets.SocketException)
        {
            AppLog.Error($"не удалось занять {url}", ex);
            Console.Error.WriteLine($"Не удалось занять {url}: порт занят другим приложением. Измените порт: systemmonitor --port 8081");
            return 2;
        }
        AppLog.Info("systemmonitor stopped");
        return 0;
    }

    public static WebApplication App { get; private set; } = null!;

    private const string Usage =
        "Usage: systemmonitor [--config path] [--port N] [--source auto|mock] [--no-browser] [--stop] [--diagnose] [--debug] [--version]\n" +
        "  --no-browser   не открывать окно/браузер (служба, SSH-сессия)\n" +
        "  --stop         остановить запущенную копию\n" +
        "  --diagnose     показать, какие датчики видны на этой машине и чего не хватает\n" +
        "  Настройки: ~/.config/systemmonitor/config.json, журнал: ~/.local/state/systemmonitor/logs";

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

    /// <summary>Браузер нужен, только если есть графическая сессия и пользователь не запретил.</summary>
    internal static bool ShouldOpenBrowser(AppConfig cfg, CliArgs cli) =>
        cfg.Server.OpenBrowser && !cli.NoBrowser &&
        Environment.GetEnvironmentVariable("SM_NO_BROWSER") != "1" &&
        BrowserLauncher.HasGraphicalSession();

    private static async Task<bool> AlreadyRunning(string url)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(1.5) };
            return (await http.GetStringAsync(url + "/health")).Trim() == "ok";
        }
        catch { return false; }
    }

    private static async Task<int> StopRunning(string url)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
            if ((await http.GetStringAsync(url + "/health")).Trim() != "ok")
            {
                Console.Error.WriteLine($"По адресу {url} отвечает не System Monitor");
                return 1;
            }
            using var res = await http.PostAsync(url + "/api/shutdown", null);
            Console.WriteLine(res.IsSuccessStatusCode ? "System Monitor остановлен" : $"Не удалось остановить: HTTP {(int)res.StatusCode}");
            return res.IsSuccessStatusCode ? 0 : 1;
        }
        catch (HttpRequestException)
        {
            Console.WriteLine("System Monitor не запущен");
            return 0;
        }
        catch (TaskCanceledException)
        {
            Console.Error.WriteLine($"{url} не отвечает");
            return 1;
        }
    }

    private static bool IsRoot() => Environment.UserName == "root";

    // ---------- args / env ----------

    internal static CliArgs ParseArgs(string[] args)
    {
        var cli = new CliArgs();
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--config" when i + 1 < args.Length: cli.ConfigPath = args[++i]; break;
                case "--port" when i + 1 < args.Length && int.TryParse(args[++i], out var p): cli.Port = p; break;
                case "--source" when i + 1 < args.Length: cli.Source = args[++i]; break;
                case "--no-browser" or "--headless": cli.NoBrowser = true; break;
                case "--debug": cli.Debug = true; break;
                case "--version" or "-v": cli.Version = true; break;
                case "--stop" or "--quit": cli.Stop = true; break;
                case "--diagnose": cli.Diagnose = true; break;
                case "--help" or "-h": cli.Help = true; break;
            }
        }
        return cli;
    }

    internal static void ApplyOverrides(AppConfig cfg, CliArgs cli)
    {
        if (cli.Port.HasValue) cfg.Server.Port = cli.Port.Value;
        if (!string.IsNullOrEmpty(cli.Source)) cfg.Collector.Source = cli.Source!;
        if (cli.Debug) cfg.Debug = true;
    }

    internal static void ApplyEnv(AppConfig cfg)
    {
        MergeJsonFromEnv(cfg);
        if (int.TryParse(Environment.GetEnvironmentVariable("SM_PORT"), out var port)) cfg.Server.Port = port;
        var src = Environment.GetEnvironmentVariable("SM_SOURCE");
        if (!string.IsNullOrEmpty(src)) cfg.Collector.Source = src!;
        if (int.TryParse(Environment.GetEnvironmentVariable("SM_REFRESH_MS"), out var ms)) cfg.Collector.RefreshIntervalMs = ms;
        if (Environment.GetEnvironmentVariable("SM_DEBUG") == "1") cfg.Debug = true;
    }

    private static void MergeJsonFromEnv(AppConfig cfg)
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
    }

    private static void DeepMerge(JsonNode target, JsonNode patch)
    {
        if (target is JsonObject tObj && patch is JsonObject pObj)
        {
            foreach (var (key, value) in pObj)
            {
                if (value == null) { tObj.Remove(key); continue; }
                if (tObj[key] is JsonObject && value is JsonObject inner) DeepMerge(tObj[key]!, inner);
                else tObj[key] = value.DeepClone();
            }
        }
        else throw new InvalidOperationException("merge into non-object target");
    }
}
