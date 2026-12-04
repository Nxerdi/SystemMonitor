using Microsoft.AspNetCore.Mvc;
using SystemMonitor.Configuration;
using SystemMonitor.Hardware;
using SystemMonitor.Hardware.Native.Pawn;
using SystemMonitor.Services;
using SystemMonitor.UI;

namespace SystemMonitor.Api;

/// <summary>
/// Часть API, зависящая от ОС (Windows-версия): автозапуск, твики ОС, FPS, оверлей, источники датчиков.
/// У Linux-сборки (src/SystemMonitor.Linux) свой файл с тем же именем и теми же членами.
/// </summary>
public static partial class ApiEndpoints
{
    /// Платформа сборки: фронтенд по ней прячет разделы, которых на этой ОС нет.
    public const string PlatformName = "windows";

    private static void MapPlatform(WebApplication app, AppConfig cfg)
    {
        app.MapGet("/api/autostart", () => Results.Json(AutoStartPayload(), JsonOpts.Default));

        app.MapPost("/api/autostart", (AutoStartReq req) =>
        {
            if (!OperatingSystem.IsWindows())
                return Results.BadRequest(new { error = "autostart is windows-only" });
            if (req.Enabled)
            {
                var (_, error) = AutoStart.Enable();
                if (error != null) return Results.BadRequest(new { error });
            }
            else
            {
                AutoStart.Disable();
            }
            return Results.Json(AutoStartPayload(), JsonOpts.Default);
        });

        app.MapGet("/api/os-tweaks", ([FromQuery] bool? refresh) =>
        {
            var svc = app.Services.GetRequiredService<OsTweaksService>();
            return Results.Json(svc.Get(refresh == true), JsonOpts.Default);
        });

        app.MapGet("/api/fps", () =>
        {
            var svc = app.Services.GetRequiredService<FpsService>();
            return Results.Json(svc.GetSnapshot(), JsonOpts.Default);
        });

        // ---------- оверлей поверх игры ----------

        app.MapGet("/api/overlay", () => Results.Json(OverlayPayload(app), JsonOpts.Default));

        app.MapPost("/api/overlay", async (OverlayReq req) =>
        {
            var runtime = app.Services.GetRequiredService<RuntimeInfo>();
            var ov = cfg.Overlay;

            if (req.Hotkey != null)
            {
                var trimmed = req.Hotkey.Trim();
                if (OverlayNative.ParseHotkey(trimmed) == null)
                    return Results.BadRequest(new { error = $"не удалось разобрать хоткей '{trimmed}' — формат вида \"Shift+B\" или \"Ctrl+Alt+O\"" });
            }
            var monitor = string.IsNullOrWhiteSpace(req.Monitor) ? "primary" : req.Monitor.Trim();
            if (string.Equals(monitor, "primary", StringComparison.OrdinalIgnoreCase)) monitor = "primary";
            if (req.MonitorSpecified && !OverlayMonitors.IsValidSetting(monitor, OverlayWindow.Current()))
                return Results.BadRequest(new { error = $"неизвестный монитор '{monitor}'" });

            if (req.Hotkey != null) ov.Hotkey = req.Hotkey.Trim();
            if (req.DisplayMode != null) ov.DisplayMode = Configuration.OverlayDisplayMode.Normalize(req.DisplayMode);
            if (req.MonitorSpecified) ov.Monitor = monitor;

            if (!string.IsNullOrEmpty(runtime.ConfigPath)) ConfigService.Save(runtime.ConfigPath, cfg);
            // окно оверлея живёт на отдельном UI-потоке — применит сам через событие
            var bridge = app.Services.GetRequiredService<OverlayBridge>();
            bridge.NotifyConfigChanged();
            await bridge.WaitAppliedAsync(TimeSpan.FromSeconds(1.5));
            return Results.Json(OverlayPayload(app), JsonOpts.Default);
        });

        // ---------- датчики: источник, модули pawn, интервал опроса ----------

        app.MapGet("/api/sensors", () => Results.Json(SensorsPayload(app), JsonOpts.Default));

        app.MapPost("/api/sensors", (SensorsReq req) =>
        {
            var runtime = app.Services.GetRequiredService<RuntimeInfo>();
            var collector = app.Services.GetRequiredService<CollectorService>();
            var col = cfg.Collector;
            var currentSource = (col.Source ?? "auto").Trim().ToLowerInvariant();

            string? newSource = null;
            if (req.Source != null)
            {
                var id = req.Source.Trim().ToLowerInvariant();
                if (!SensorSources(currentSource).Any(x => x.Id == id))
                    return Results.BadRequest(new { error = $"неизвестный источник '{req.Source}'" });
                newSource = id;
            }

            List<string>? newDisabled = null;
            if (req.DisabledModules != null)
            {
                var known = PawnHardwareSource.KnownModuleIds();
                var unknown = req.DisabledModules.Where(m => !known.Contains(m, StringComparer.OrdinalIgnoreCase)).ToList();
                if (unknown.Count > 0)
                    return Results.BadRequest(new { error = $"неизвестные модули: {string.Join(", ", unknown)}" });
                newDisabled = known.Where(k => req.DisabledModules.Contains(k, StringComparer.OrdinalIgnoreCase)).ToList();
            }

            if (req.RefreshIntervalMs is { } ms &&
                (ms < CollectorService.MinIntervalMs || ms > CollectorService.MaxIntervalMs))
                return Results.BadRequest(new { error = $"интервал опроса: от {CollectorService.MinIntervalMs} до {CollectorService.MaxIntervalMs} мс" });

            var reload = false;
            if (newSource != null && newSource != currentSource) { col.Source = newSource; reload = true; }
            if (newDisabled != null && !newDisabled.SequenceEqual(col.DisabledModules, StringComparer.OrdinalIgnoreCase))
            {
                col.DisabledModules = newDisabled;
                // набор модулей влияет только на источник pawn
                reload |= (col.Source ?? "").Trim().ToLowerInvariant() == "pawn";
            }
            if (req.RefreshIntervalMs is { } interval) col.RefreshIntervalMs = interval;

            if (!string.IsNullOrEmpty(runtime.ConfigPath)) ConfigService.Save(runtime.ConfigPath, cfg);
            // пересоздание источника идёт в фоне: драйвер/LHM поднимаются десятки секунд
            if (reload) collector.ReloadSourceAsync();
            return Results.Json(SensorsPayload(app), JsonOpts.Default);
        });

    }

    public sealed class AutoStartReq
    {
        public bool Enabled { get; set; }
    }

    public static object AutoStartPayload()
    {
        if (!OperatingSystem.IsWindows())
            return new { supported = false, enabled = false, mode = "none", path = (string?)null, exe_path = "" };
        var st = AutoStart.Query();
        return new
        {
            supported = true,
            enabled = st.Enabled,
            mode = st.Mode.ToString().ToLowerInvariant(),
            path = st.RegisteredPath,
            exe_path = st.ExePath,
            path_matches = st.PathMatches
        };
    }

    public sealed class SensorsReq
    {
        public string? Source { get; set; }
        public List<string>? DisabledModules { get; set; }
        public int? RefreshIntervalMs { get; set; }
    }

    /// <summary>Источники, между которыми можно переключаться из настроек (+ текущий, если он нестандартный).</summary>
    internal static List<(string Id, string Title, string Hint)> SensorSources(string current)
    {
        var list = new List<(string, string, string)>
        {
            ("auto", "Авто: LibreHardwareMonitor + Windows",
                "по умолчанию: температуры и мощность через встроенный LibreHardwareMonitor, остальное — Windows API"),
            ("pawn", "Свои модули на PawnIO",
                "тот же драйвер PawnIO, но без LibreHardwareMonitor: набор модулей можно выбрать ниже"),
            ("native", "Только Windows API, без драйвера",
                "драйвер не нужен, но температур и мощности процессора и датчиков платы не будет"),
        };
        if (!string.IsNullOrWhiteSpace(current) && list.All(x => x.Item1 != current))
            list.Add((current, current, "задано вручную в config.json"));
        return list;
    }

    private static string ModuleStatusName(PawnModuleStatus s) => s switch
    {
        PawnModuleStatus.Active => "active",
        PawnModuleStatus.NotApplicable => "not_applicable",
        PawnModuleStatus.DisabledByUser => "disabled",
        PawnModuleStatus.Failed => "failed",
        _ => "pending",
    };

    /// <summary>Настройки источника датчиков + состояние модулей pawn и драйвера — для вкладки «Датчики».</summary>
    public static object SensorsPayload(WebApplication app)
    {
        var cfg = app.Services.GetRequiredService<AppConfig>();
        var runtime = app.Services.GetRequiredService<RuntimeInfo>();
        var collector = app.Services.GetRequiredService<CollectorService>();
        var holder = app.Services.GetRequiredService<SourceResolverHolder>();

        var configured = (cfg.Collector.Source ?? "auto").Trim().ToLowerInvariant();
        var running = holder.LocalSource;
        var pawn = (running as CompositeSource)?.Primary as PawnHardwareSource ?? running as PawnHardwareSource;
        var states = pawn?.Modules().ToDictionary(m => m.Id, StringComparer.OrdinalIgnoreCase);
        var disabled = new HashSet<string>(cfg.Collector.DisabledModules, StringComparer.OrdinalIgnoreCase);

        var modules = PawnHardwareSource.KnownModuleIds().Select(id =>
        {
            var userDisabled = disabled.Contains(id);
            if (states != null && states.TryGetValue(id, out var st))
                return new { id, title = PawnModuleCatalog.TitleOf(id), status = ModuleStatusName(st.Status), detail = st.Detail, sensors = st.Sensors, enabled = !userDisabled };
            // источник pawn сейчас не запущен: показываем только выбор пользователя
            return new { id, title = PawnModuleCatalog.TitleOf(id), status = userDisabled ? "disabled" : "idle",
                         detail = userDisabled ? "отключён в настройках" : "не используется в текущем режиме", sensors = 0, enabled = !userDisabled };
        }).ToList();

        return new
        {
            source = configured,
            running_kind = collector.SourceKind,
            reloading = collector.Reloading,
            driver_suspended = collector.DriverSuspended,
            sources = SensorSources(configured).Select(x => new { id = x.Id, title = x.Title, hint = x.Hint }).ToList(),
            modules,
            pawnio_driver = PawnIoModule.IsDriverAvailable(),
            elevated = runtime.Elevated,
            refresh_interval_ms = cfg.Collector.RefreshIntervalMs,
            min_interval_ms = CollectorService.MinIntervalMs,
            max_interval_ms = CollectorService.MaxIntervalMs,
            config_path = runtime.ConfigPath,
            version = typeof(ApiEndpoints).Assembly.GetName().Version?.ToString(3)
        };
    }

    public sealed class OverlayReq
    {
        public string? Hotkey { get; set; }
        public string? DisplayMode { get; set; }
        private string? _monitor;
        internal bool MonitorSpecified { get; private set; }
        public string? Monitor
        {
            get => _monitor;
            set { _monitor = value; MonitorSpecified = true; }
        }
    }

    /// <summary>Настройки оверлея + видно ли окно прямо сейчас по факту текущего режима.</summary>
    public static object OverlayPayload(WebApplication app)
    {
        var cfg = app.Services.GetRequiredService<AppConfig>();
        var game = app.Services.GetRequiredService<GameModeService>();
        var bridge = app.Services.GetService<OverlayBridge>();
        var mode = Configuration.OverlayDisplayMode.Normalize(cfg.Overlay.DisplayMode);
        return new
        {
            hotkey = cfg.Overlay.Hotkey,
            hotkey_registered = bridge?.HotkeyRegistered,
            hotkey_error = bridge?.HotkeyError ?? 0,
            display_mode = mode,
            visible_now = OverlayDisplayMode.ShouldShow(mode, game.DetectedGame != null),
            monitor = string.IsNullOrWhiteSpace(cfg.Overlay.Monitor) ? "primary" : cfg.Overlay.Monitor.Trim(),
            monitors = OverlayWindow.Current().Select(m => new
            {
                id = m.Id, name = m.Name, width = m.Width, height = m.Height, primary = m.Primary
            }).ToArray()
        };
    }

    private static string LibreHardwareLibVersion()
    {
        try
        {
            var asm = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => a.GetName().Name == "LibreHardwareMonitorLib");
            return asm?.GetName().Version?.ToString(3) ?? "";
        }
        catch { return ""; }
    }

    public static string PlatformLibVersion() => LibreHardwareLibVersion();
}
