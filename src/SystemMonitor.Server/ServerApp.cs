using SystemMonitor.Hardware.Native.Tuning;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using SystemMonitor.Hardware;
using SystemMonitor.Hardware.Native.Pawn;
using SystemMonitor.Services;
using SystemMonitor.Hardware.Smart;
using SystemMonitor.Models;
using SystemMonitor.Monitoring;

namespace SystemMonitor.Server;

/// <summary>Собирает веб-хост SM-server: проверка сети и токена, три эндпоинта протокола SM v1, сборщик датчиков.</summary>
public static class ServerApp
{
    public static string Version =>
        typeof(ServerApp).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? typeof(ServerApp).Assembly.GetName().Version?.ToString(3) ?? "";

    // GET и HEAD: HEAD удобен для лёгкой проверки живости; тело ответа при нём не отправляется
    private static readonly string[] Readable = ["GET", "HEAD"];

    /// Пути, которые отвечают без ключа даже при requireToken: проверка живости и опознание сервера в сети.
    internal static bool IsOpenPath(string? path) =>
        string.Equals(path, "/health", StringComparison.Ordinal) || string.Equals(path, SmProtocol.DiscoverPath, StringComparison.Ordinal);

    /// Нужно ли для этого пути проверять ключ: только при requireToken и только вне открытых путей.
    internal static bool NeedsKey(string? path, ServerConfig cfg) => cfg.RequireToken && !IsOpenPath(path);

    public static WebApplication Create(string[] args, ServerConfig cfg, bool windowsService,
        Func<ServerConfig, IHardwareSource>? sourceFactory = null, Func<IGpuTuningBackend>? gpuFactory = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, ContentRootPath = AppContext.BaseDirectory });

        // журнал ведёт AppLog (файл рядом с конфигом); встроенные провайдеры только шумят в службе
        builder.Logging.ClearProviders();
        builder.Logging.AddProvider(new AppLogProvider());
        if (windowsService) builder.Host.UseWindowsService(o => o.ServiceName = ServiceCommands.DefaultServiceName);

        builder.WebHost.ConfigureKestrel(k =>
        {
            k.AddServerHeader = false;
            k.Limits.MaxRequestBodySize = 32768;               // тела запросов серверу не нужны
            k.Limits.MaxRequestHeadersTotalSize = 8192;
            k.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(10);
            k.Limits.KeepAliveTimeout = TimeSpan.FromSeconds(30);
            k.Listen(IPAddress.Parse(cfg.Listen), cfg.Port);
        });

        var store = new SnapshotStore();
        builder.Services.AddSingleton(cfg);
        builder.Services.AddSingleton(store);
        builder.Services.AddSingleton(new NetworkFilter(cfg.AllowedNetworks));
        builder.Services.AddSingleton(new AuthThrottle());
        builder.Services.AddHostedService(_ => new SensorCollector(cfg, store, sourceFactory));

        if (cfg.GpuControlEnabled) builder.Services.AddSingleton(_ => new GpuTuningController(gpuFactory?.Invoke() ?? new NvmlTuningBackend(), cfg.GpuProfilesPath));
        var app = builder.Build();
        if (cfg.GpuControlEnabled) _ = app.Services.GetRequiredService<GpuTuningController>();
        var started = DateTimeOffset.UtcNow;
        var ata = new WindowsAtaReader();

        app.Use(async (ctx, next) =>
        {
            ctx.Response.Headers["Cache-Control"] = "no-store";
            ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";

            // сервер только отдаёт данные: любой другой метод — отказ до всякой проверки токена
            if (!HttpMethods.IsGet(ctx.Request.Method) && !HttpMethods.IsHead(ctx.Request.Method) &&
                !(cfg.GpuControlEnabled && ctx.Request.Path == TuningSignature.Path && HttpMethods.IsPost(ctx.Request.Method)))
            {
                ctx.Response.Headers.Allow = "GET, HEAD";
                ctx.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
                return;
            }

            var ip = ctx.Connection.RemoteIpAddress;
            var network = ctx.RequestServices.GetRequiredService<NetworkFilter>();
            if (!network.IsAllowed(ip))
            {
                AppLog.Debug($"отказ по сети: {ip}");
                ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }

            if (cfg.GpuControlEnabled && ctx.Request.Path == TuningSignature.Path) { await next(); return; }

            // ключ нужен только путям с данными датчиков и только если администратор его включил (requireToken)
            if (!NeedsKey(ctx.Request.Path.Value, cfg)) { await next(); return; }

            var throttle = ctx.RequestServices.GetRequiredService<AuthThrottle>();
            var key = AuthThrottle.KeyFor(ip);
            // попытка резервируется до проверки токена: параллельный перебор не выходит за лимит
            if (!throttle.TryBegin(key))
            {
                ctx.Response.Headers.RetryAfter = "60";
                ctx.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                return;
            }

            var token = TokenAuth.ParseBearer(ctx.Request.Headers.Authorization.ToString());
            if (!TokenAuth.Matches(token, cfg.Token))
            {
                // зарезервированная попытка остаётся неудачей
                ctx.Response.Headers.WWWAuthenticate = "Bearer realm=\"SystemMonitor.Server\"";
                ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }
            throttle.Success(key);
            await next();
        });

        app.MapMethods("/health", Readable, () => Results.Text("ok"));

        // кто это и нужен ли ключ: клиент находит серверы в сети по этому ответу; ни датчиков, ни сведений об ОС здесь нет
        app.MapMethods(SmProtocol.DiscoverPath, Readable, () => Results.Json(new SmDiscover
        {
            Version = Version,
            Machine = cfg.EffectiveName,
            AuthRequired = cfg.RequireToken
        }, SmProtocol.Json));

        app.MapMethods("/api/v1/tree", Readable, (SnapshotStore s) =>
        {
            var snap = s.Latest;
            return snap == null
                ? Results.Json(new { error = "первый опрос датчиков ещё не завершён" }, SmProtocol.Json, statusCode: StatusCodes.Status503ServiceUnavailable)
                : Results.Bytes(snap.TreeJson, "application/json; charset=utf-8");
        });

        app.MapMethods("/api/v1/info", Readable, (SnapshotStore s) =>
        {
            var snap = s.Latest;
            return Results.Json(new SmInfo
            {
                Version = Version,
                Machine = cfg.EffectiveName,
                Os = RuntimeInformation.OSDescription,
                Elevated = ServiceCommands.IsAdministrator(),
                Source = snap?.SourceKind ?? "starting",
                IntervalMs = cfg.EffectiveIntervalMs,
                PawnioDriver = PawnIoModule.IsDriverAvailable(),
                UptimeS = (long)(DateTimeOffset.UtcNow - started).TotalSeconds,
                CollectedAt = snap?.CollectedAt ?? 0,
                Modules = snap?.Modules.ToList() ?? new List<SmModuleInfo>()
            }, SmProtocol.Json);
        });

        app.MapMethods("/api/v1/storage/{diskId}/smart", Readable, (string diskId, SnapshotStore snapshots) =>
        {
            var disk = snapshots.Latest?.Disks?.FirstOrDefault(d => StorageIds.Key(d.Identifier) == diskId);
            if (disk is null) return Results.NotFound();
            var index = StorageIds.DriveIndexOf(disk.Identifier);
            var data = index is int i && OperatingSystem.IsWindows() && snapshots.Latest?.SourceKind != "mock" ? ata.TryGetAta(i) : null;
            var attributes = data?.Attributes ?? [];
            return Results.Json(new SmartReport
            {
                DiskId = diskId, Model = disk.Name, DriveIndex = index, Source = data is null ? "none" : "wmi-ata",
                FullSmartAvailable = data is not null, Attributes = attributes, PredictFailure = data?.PredictFailure,
                PowerOnHours = AtaSmart.PowerOnHoursOf(attributes), HealthPct = AtaSmart.HealthOf(attributes),
                Temperature = AtaSmart.TemperatureOf(attributes), CollectedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                Note = data is null ? "Драйвер или накопитель не предоставляет таблицу ATA SMART." : null
            }, SmProtocol.Json);
        });
        GpuControlEndpoint.Map(app, cfg);
        return app;
    }
}

/// <summary>Пишет предупреждения и ошибки ASP.NET в тот же журнал, что и остальное приложение.</summary>
internal sealed class AppLogProvider : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new AppLogger(categoryName);
    public void Dispose() { }

    private sealed class AppLogger(string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;
            var message = $"[{category}] {formatter(state, exception)}";
            if (logLevel >= LogLevel.Error) AppLog.Error(message, exception);
            else AppLog.Warn(message);
        }
    }
}
