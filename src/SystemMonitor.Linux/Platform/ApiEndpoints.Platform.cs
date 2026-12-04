using SystemMonitor.Configuration;
using SystemMonitor.Hardware;
using SystemMonitor.Hardware.Linux;
using SystemMonitor.Services;

namespace SystemMonitor.Api;

/// <summary>
/// Часть API, зависящая от ОС (Linux-версия): автозапуск (XDG), источники датчиков. Того, чего на Linux нет
/// (оверлей поверх игры, FPS через ETW, твики Windows), здесь нет — эндпоинты отвечают «не поддерживается»,
/// а фронтенд по <c>platform = "linux"</c> прячет эти разделы.
/// Windows-версия этого файла — src/SystemMonitor/Api/ApiEndpoints.Platform.cs, члены те же.
/// </summary>
public static partial class ApiEndpoints
{
    /// Платформа сборки: фронтенд по ней прячет разделы, которых на этой ОС нет.
    public const string PlatformName = "linux";

    private static void MapPlatform(WebApplication app, AppConfig cfg)
    {
        app.MapGet("/api/autostart", () => Results.Json(AutoStartPayload(), JsonOpts.Default));

        app.MapPost("/api/autostart", (AutoStartReq req) =>
        {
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

        // Windows-специфика: те же адреса, что у Windows-версии, чтобы интерфейс не получал 404
        app.MapGet("/api/os-tweaks", () => Results.Json(new { supported = false }, JsonOpts.Default));

        app.MapGet("/api/fps", () => Results.Json(new
        {
            supported = false,
            error = "замер FPS на Linux не поддерживается",
            processes = Array.Empty<object>(),
            collected_at = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
        }, JsonOpts.Default));

        app.MapGet("/api/overlay", () => Results.Json(OverlayPayload(app), JsonOpts.Default));
        app.MapPost("/api/overlay", () => Results.BadRequest(new { error = "оверлей поверх игры на Linux не поддерживается" }));

        // ---------- датчики: источник и интервал опроса ----------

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

            if (req.RefreshIntervalMs is { } ms &&
                (ms < CollectorService.MinIntervalMs || ms > CollectorService.MaxIntervalMs))
                return Results.BadRequest(new { error = $"интервал опроса: от {CollectorService.MinIntervalMs} до {CollectorService.MaxIntervalMs} мс" });

            var reload = false;
            if (newSource != null && newSource != currentSource) { col.Source = newSource; reload = true; }
            if (req.RefreshIntervalMs is { } interval) col.RefreshIntervalMs = interval;

            if (!string.IsNullOrEmpty(runtime.ConfigPath)) ConfigService.Save(runtime.ConfigPath, cfg);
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
            ("auto", "Авто: датчики ядра Linux",
                "чтение /proc и /sys (процессор, память, диски, сеть, вентиляторы, hwmon) и видеокарты через NVML / amdgpu / i915"),
            ("mock", "Тестовые данные", "синтетические значения — для проверки интерфейса без реального железа"),
        };
        if (!string.IsNullOrWhiteSpace(current) && list.All(x => x.Item1 != current))
            list.Add((current, current, "задано вручную в config.json"));
        return list;
    }

    /// <summary>Настройки источника датчиков и состояние его модулей — для вкладки «Датчики».</summary>
    public static object SensorsPayload(WebApplication app)
    {
        var cfg = app.Services.GetRequiredService<AppConfig>();
        var runtime = app.Services.GetRequiredService<RuntimeInfo>();
        var collector = app.Services.GetRequiredService<CollectorService>();
        var holder = app.Services.GetRequiredService<SourceResolverHolder>();
        var configured = (cfg.Collector.Source ?? "auto").Trim().ToLowerInvariant();

        // состояние модулей источника: что нашлось на этой машине, а что нет (нет NVIDIA, нет вентиляторов…)
        var modules = (holder.LocalSource as LinuxHardwareSource)?.Modules
            .Select(m => new { id = m.Id, title = ModuleTitle(m.Id), status = m.Status, detail = m.Detail, sensors = m.Sensors, enabled = true })
            .ToList<object>() ?? new List<object>();

        return new
        {
            source = configured,
            running_kind = collector.SourceKind,
            reloading = collector.Reloading,
            driver_suspended = false,
            sources = SensorSources(configured).Select(x => new { id = x.Id, title = x.Title, hint = x.Hint }).ToList(),
            // отключать модули на Linux нельзя (драйверов нет, лишнего они не поднимают) — только показываем состояние
            modules,
            modules_switchable = false,
            pawnio_driver = false,
            elevated = runtime.Elevated,
            refresh_interval_ms = cfg.Collector.RefreshIntervalMs,
            min_interval_ms = CollectorService.MinIntervalMs,
            max_interval_ms = CollectorService.MaxIntervalMs,
            config_path = runtime.ConfigPath,
            version = typeof(ApiEndpoints).Assembly.GetName().Version?.ToString(3)
        };
    }

    private static string ModuleTitle(string id) => id switch
    {
        "cpu" => "Процессор (/proc, hwmon, RAPL)",
        "memory" => "Память (/proc/meminfo)",
        "storage" => "Накопители (/sys/block, hwmon)",
        "network" => "Сеть (/proc/net/dev)",
        "fans" => "Вентиляторы и датчики платы (hwmon)",
        "gpu-nvidia" => "Видеокарта NVIDIA (NVML)",
        "gpu-amd" => "Видеокарта AMD (amdgpu)",
        "gpu-intel" => "Видеокарта Intel (i915/xe)",
        _ => id
    };

    /// <summary>Оверлея на Linux нет: поле нужно только затем, чтобы общий /api/config сохранял прежнюю форму.</summary>
    public static object OverlayPayload(WebApplication app) => new
    {
        hotkey = "",
        display_mode = "off",
        visible_now = false,
        supported = false
    };

    public static string PlatformLibVersion() => "";
}
