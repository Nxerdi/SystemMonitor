using System.Net.WebSockets;
using Microsoft.AspNetCore.Mvc;
using SystemMonitor.Configuration;
using SystemMonitor.Hardware;
using SystemMonitor.Monitoring;
using SystemMonitor.Services;

namespace SystemMonitor.Api;

public static partial class ApiEndpoints
{
    public static void Map(WebApplication app)
    {
        var cfg = app.Services.GetRequiredService<AppConfig>();
        var tabs = app.Services.GetRequiredService<TabRegistry>();
        var broadcast = app.Services.GetRequiredService<BroadcastService>();
        var remotes = app.Services.GetRequiredService<RemoteManagerService>();

        TabContext Tab(HttpRequest req)
        {
            var id = req.Query["tab"].ToString();
            return tabs.Resolve(string.IsNullOrEmpty(id) ? TabRegistry.LocalTabId : id)
                   ?? tabs.Resolve(TabRegistry.LocalTabId)!;
        }

        app.MapGet("/health", () => Results.Text("ok"));

        app.MapGet("/api/tabs", () => Results.Json(tabs.All().Select(t => new
        {
            id = t.Id,
            name = t.Name,
            kind = t.Kind,
            url = t.Address ?? remotes.UrlOf(t.Id),
            remote_kind = remotes.KindOf(t.Id),
            source = t.Bus.Latest.Source,
            online = IsOnline(t)
        }), JsonOpts.Default));

        app.MapPost("/api/remotes/test", async (RemoteReq req, CancellationToken ct) =>
        {
            var res = await remotes.TestAsync(req.Url, req.Kind, req.Token, ct, req.Id);
            return Results.Json(new { ok = res.Ok, detail = res.Detail }, JsonOpts.Default);
        });

        // поиск SM-server в локальной сети: тело необязательно ({"port": 8086, "range": "192.168.2.0/24"}), без range — подсети этой машины
        app.MapPost("/api/remotes/scan", async (ScanReq? req, CancellationToken ct) =>
        {
            try
            {
                var res = await LanScanner.ScanAsync(req?.Port, req?.Range, ct);
                var existing = remotes.SmUrls();
                return Results.Json(new
                {
                    ok = true,
                    scanned = res.Scanned,
                    ranges = res.Ranges,
                    timed_out = res.TimedOut,
                    found = res.Found.Select(f => new
                    {
                        url = f.Url, host = f.Host, port = f.Port, machine = f.Machine, server = f.Server, version = f.Version,
                        auth_required = f.AuthRequired,
                        added = existing.Any(u => RemoteManagerService.SameOrigin(u, f.Url))
                    }),
                    error = (string?)null
                }, JsonOpts.Default);
            }
            catch (ScanRequestException ex) { return Results.Json(new { error = ex.Message }, JsonOpts.Default, statusCode: 400); }
            catch (ScanBusyException ex) { return Results.Json(new { error = ex.Message }, JsonOpts.Default, statusCode: 409); }
        });

        app.MapPost("/api/remotes", async (RemoteReq req, CancellationToken ct) =>
        {
            var (remote, error) = await remotes.AddAsync(req.Name, req.Url, req.Kind, req.Token, ct);
            if (error != null) return Results.BadRequest(new { error });
            return Results.Json(new { id = remote!.Id, name = remote.Name, url = remote.Url, kind = remote.Kind }, JsonOpts.Default);
        });

        app.MapDelete("/api/remotes/{id}", async (string id) =>
        {
            var removed = await remotes.RemoveAsync(id);
            return removed ? Results.Ok(new { ok = true }) : Results.NotFound(new { error = "unknown tab" });
        });

        app.MapPatch("/api/remotes/{id}", async (string id, RemoteReq req, CancellationToken ct) =>
        {
            if (!string.IsNullOrWhiteSpace(req.Name))
            {
                var err = await remotes.RenameAsync(id, req.Name);
                if (err != null) return Results.BadRequest(new { error = err });
            }
            if (!string.IsNullOrWhiteSpace(req.Url))
            {
                // адрес и токен — одним действием: новый адрес проверяется новым токеном (а не сохранённым старым)
                var err = await remotes.UpdateConnectionAsync(id, req.Url, req.Token, ct);
                if (err != null) return Results.BadRequest(new { error = err });
            }
            else if (!string.IsNullOrWhiteSpace(req.Token))
            {
                var err = await remotes.UpdateTokenAsync(id, req.Token, ct);
                if (err != null) return Results.BadRequest(new { error = err });
            }
            return Results.Json(new { ok = true }, JsonOpts.Default);
        });

        // порядок вкладок компьютеров: {"mode": "manual" | "name" | "status" | "address"}; сам порядок считает интерфейс
        app.MapPut("/api/tabs/sort", (TabSortReq req) =>
        {
            var mode = (req.Mode ?? "").Trim();
            if (!TabSortModes.All.Contains(mode, StringComparer.OrdinalIgnoreCase))
                return Results.BadRequest(new { error = "Неизвестный порядок вкладок." });
            cfg.Dashboard.TabSort = TabSortModes.Normalize(mode);
            var runtimeInfo = app.Services.GetRequiredService<RuntimeInfo>();
            if (!string.IsNullOrEmpty(runtimeInfo.ConfigPath)) ConfigService.Save(runtimeInfo.ConfigPath, cfg);
            return Results.Json(new { mode = cfg.Dashboard.TabSort }, JsonOpts.Default);
        });

        // ---------- пресеты панели ----------
        var presets = new PresetStore(cfg, app.Services.GetRequiredService<RuntimeInfo>());
        object PresetsPayload() => new
        {
            presets = presets.List().Select(p => new { name = p.Name, saved_at = p.SavedAt, widgets = p.Widgets })
        };

        app.MapGet("/api/presets", () => Results.Json(PresetsPayload(), JsonOpts.Default));

        // создать или заменить пресет с таким именем: {"name": "...", "widgets": [ ... ]}
        app.MapPost("/api/presets", (PresetReq req) =>
        {
            var err = presets.Save(req.Name, req.Widgets);
            return err != null ? Results.BadRequest(new { error = err }) : Results.Json(PresetsPayload(), JsonOpts.Default);
        });

        app.MapPost("/api/presets/rename", (PresetRenameReq req) =>
        {
            var err = presets.Rename(req.From, req.To);
            return err != null ? Results.BadRequest(new { error = err }) : Results.Json(PresetsPayload(), JsonOpts.Default);
        });

        // имя в строке запроса, а не в пути: в названии могут быть «/» и пробелы
        app.MapDelete("/api/presets", (string name) =>
            presets.Delete(name) ? Results.Json(PresetsPayload(), JsonOpts.Default) : Results.NotFound(new { error = "Пресет не найден." }));

        app.MapPut("/api/remotes/order", (OrderReq req) =>
        {
            try
            {
                remotes.Reorder(req.Ids ?? Array.Empty<string>());
                return Results.Json(new { ok = true }, JsonOpts.Default);
            }
            catch (Exception ex)
            {
                AppLog.Error("reorder failed", ex);
                return Results.BadRequest(new { error = ex.Message });
            }
        });

        // части, зависящие от ОС (автозапуск, твики, FPS, оверлей, источники датчиков) — ApiEndpoints.Platform.cs
        MapPlatform(app, cfg);

        // ---------- тревоги ----------

        app.MapGet("/api/alerts", (HttpRequest req) =>
            Results.Json(AlertsPayload(app, req.Query["tab"].ToString()), JsonOpts.Default));

        app.MapPost("/api/alerts/rules", (Configuration.AlertRule rule) =>
        {
            var alerts = app.Services.GetRequiredService<AlertService>();
            var (saved, error) = alerts.Upsert(rule);
            return error != null
                ? Results.BadRequest(new { error })
                : Results.Json(new { rule = saved }, JsonOpts.Default);
        });

        app.MapDelete("/api/alerts/rules/{id}", (string id) =>
        {
            var alerts = app.Services.GetRequiredService<AlertService>();
            return alerts.Remove(id)
                ? Results.Json(new { ok = true }, JsonOpts.Default)
                : Results.NotFound(new { error = $"unknown rule '{id}'" });
        });

        app.MapPost("/api/alerts/settings", (AlertSettingsReq req) =>
        {
            var alerts = app.Services.GetRequiredService<AlertService>();
            alerts.UpdateSettings(req.Enabled, req.Sound);
            return Results.Json(AlertsPayload(app, null), JsonOpts.Default);
        });

        app.MapPost("/api/alerts/test", (AlertTestReq? req) =>
        {
            if (!AlertSound.Supported)
                return Results.BadRequest(new { error = "sound is not supported on this platform" });
            app.Services.GetRequiredService<AlertService>().TestSound(req?.SoundFile);
            return Results.Json(new { ok = true }, JsonOpts.Default);
        });

        // ---------- игровой режим ----------

        app.MapGet("/api/gamemode", () => Results.Json(GameModePayload(app), JsonOpts.Default));

        app.MapPost("/api/gamemode", (GameModeReq req) =>
        {
            var game = app.Services.GetRequiredService<GameModeService>();
            var runtime = app.Services.GetRequiredService<RuntimeInfo>();
            var gm = cfg.GameMode;

            if (req.Enabled is { } e) gm.Enabled = e;
            if (req.Action != null) gm.Action = Configuration.GameModeAction.Normalize(req.Action);
            if (req.PollSeconds is { } p) gm.PollSeconds = Math.Clamp(p, 1, 60);
            if (req.Processes != null)
                gm.Processes = req.Processes
                    .Where(s => !string.IsNullOrWhiteSpace(s))
                    .Select(GameModeService.Normalize)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

            if (!string.IsNullOrEmpty(runtime.ConfigPath)) ConfigService.Save(runtime.ConfigPath, cfg);
            if (req.Manual is { } m) game.SetManual(m); else game.Reevaluate();
            return Results.Json(GameModePayload(app), JsonOpts.Default);
        });

        app.MapGet("/api/config", () => Results.Json(ConfigPayload(app), JsonOpts.Default));

        app.MapGet("/api/system", (HttpRequest req) => Results.Json(Tab(req).Bus.Latest, JsonOpts.Default));
        app.MapGet("/api/cpu", (HttpRequest req) => Results.Json(Tab(req).Bus.Latest.Cpu ?? new Models.CpuSnapshot(), JsonOpts.Default));
        app.MapGet("/api/gpu", (HttpRequest req) => Results.Json(Tab(req).Bus.Latest.Gpus, JsonOpts.Default));
        app.MapGet("/api/memory", (HttpRequest req) => Results.Json(Tab(req).Bus.Latest.Memory ?? new Models.MemorySnapshot(), JsonOpts.Default));
        app.MapGet("/api/storage", (HttpRequest req) => Results.Json(Tab(req).Bus.Latest.Storage, JsonOpts.Default));
        app.MapGet("/api/network", (HttpRequest req) => Results.Json(Tab(req).Bus.Latest.Network, JsonOpts.Default));
        app.MapGet("/api/fans", (HttpRequest req) => Results.Json(Tab(req).Bus.Latest.Fans, JsonOpts.Default));

        // SMART-детали диска: лениво, с кэшем 60 с (опрос WMI медленный)
        app.MapGet("/api/storage/{tab}/{diskId}/smart", async (string tab, string diskId, [FromQuery] bool? refresh, CancellationToken ct) =>
        {
            var smart = app.Services.GetRequiredService<SmartService>();
            var fallback = smart.Get(tab, diskId, refresh == true);
            var report = fallback;
            if (fallback is not null && remotes.KindOf(tab) == RemoteKinds.Sm)
            {
                if (await remotes.ReadSmart(tab, diskId, ct) is { } remoteReport)
                {
                    report = remoteReport;
                    report.Temperature ??= fallback.Temperature;
                    report.HealthPct ??= fallback.HealthPct;
                    if (string.IsNullOrWhiteSpace(report.Media)) report.Media = fallback.Media;
                    report.Sensors = fallback.Sensors;
                }
            }
#if SM_LINUX
            if (fallback is not null && tab == "infra-proxmox" && app.Services.GetService<SystemMonitor.Central.ProxmoxMonitor>() is { } pve)
                report = await pve.ReadSmart(diskId, refresh == true, ct) ?? fallback;
#endif
            return report == null
                ? Results.NotFound(new { error = $"unknown disk '{diskId}' on tab '{tab}'" })
                : Results.Json(report, JsonOpts.Default);
        });

        app.MapGet("/api/history", (HttpRequest req, [FromQuery] string? key, [FromQuery] int? minutes) =>
        {
            var tab = Tab(req);
            var winMin = Math.Clamp(minutes ?? cfg.Dashboard.DefaultWindowMinutes, 1, cfg.History.DurationMinutes);
            if (!string.IsNullOrEmpty(key))
            {
                var one = tab.History.GetSeries(key, winMin);
                if (one == null) return Results.NotFound(new { error = $"unknown key '{key}'" });
                return Results.Json(new
                {
                    minutes = winMin,
                    series = new[] { SeriesDto(one.Value.key, one.Value.unit, one.Value.points) }
                }, JsonOpts.Default);
            }
            var all = tab.History.SnapshotWindow();
            return Results.Json(new
            {
                minutes = winMin,
                series = all.Select(kv => SeriesDto(kv.Key, Units.ForMetricKey(kv.Key), kv.Value))
            }, JsonOpts.Default);
        });

        app.MapGet("/api/debug/tree", (HttpRequest req) => Results.Json(TreeScanner.ToDebugTree(Tab(req).Bus.Tree), JsonOpts.Indented));

        app.MapGet("/api/debug/sensors", (HttpRequest req) =>
        {
            var rows = Tab(req).Bus.Flat.Select(s => new
            {
                hardware = s.Root.Name,
                hardware_type = s.Root.Type,
                subhardware = s.Owner.Identifier == s.Root.Identifier ? "" : s.ChainText,
                name = s.Name,
                type = s.Type,
                value = s.Value,
                unit = Units.ForSensorType(s.Type),
                identifier = s.Sensor.Identifier
            });
            return Results.Json(rows, JsonOpts.Indented);
        });

        app.MapGet("/ws", async (HttpContext ctx) =>
        {
            if (!ctx.WebSockets.IsWebSocketRequest)
            {
                ctx.Response.StatusCode = 400;
                return;
            }
            var tabId = ctx.Request.Query["tab"].ToString();
            var tab = tabs.Resolve(string.IsNullOrEmpty(tabId) ? TabRegistry.LocalTabId : tabId);
            if (tab == null)
            {
                ctx.Response.StatusCode = 404;
                return;
            }
            using var socket = await ctx.WebSockets.AcceptWebSocketAsync();
            broadcast.Register(socket, tab.Id, out var id);
            try
            {
                await broadcast.HelloAsync(socket, tab.Id, ctx.RequestAborted);
                await broadcast.PumpUntilClosedAsync(socket, id, ctx.RequestAborted);
            }
            catch (OperationCanceledException) { }
            catch (WebSocketException) { }
            finally
            {
                broadcast.Remove(id, "endpoint exit");
            }
        });
    }

    /// <summary>Локальная вкладка живёт всегда; remote — только пока источник отвечает
    /// (флаг снапшота) и тик не устарел.</summary>
    internal static bool IsOnline(TabContext t) =>
        t.Id == TabRegistry.LocalTabId ||
        (t.Bus.Latest.Online && t.Bus.Latest.Timestamp > DateTimeOffset.UtcNow.ToUnixTimeSeconds() - (t.Kind == "infrastructure" ? 30 : 10));

    public static object SeriesDto(string key, string unit, HistoryPoint[] points) => new
    {
        key,
        unit,
        count = points.Length,
        points = points.Select(p => new object?[] { p.Ts, p.Value })
    };

    public sealed record RemoteReq(string Name, string Url, string? Kind = null, string? Token = null, string? Id = null);
    /// Параметры поиска SM-server в сети; оба поля необязательны (порт по умолчанию 8086).
    public sealed record TabSortReq(string? Mode);
    public sealed record PresetReq(string? Name, System.Text.Json.Nodes.JsonArray? Widgets);
    public sealed record PresetRenameReq(string? From, string? To);
    public sealed record ScanReq(int? Port = null, string? Range = null);

    public sealed class OrderReq
    {
        public string[] Ids { get; set; } = Array.Empty<string>();
    }

    public sealed class GameModeReq
    {
        public bool? Enabled { get; set; }
        public bool? Manual { get; set; }
        public string? Action { get; set; }
        public int? PollSeconds { get; set; }
        public string[]? Processes { get; set; }
    }

    /// <summary>Состояние игрового режима + что сейчас реально отдаёт локальный источник.</summary>
    public static object GameModePayload(WebApplication app)
    {
        var cfg = app.Services.GetRequiredService<AppConfig>();
        var game = app.Services.GetRequiredService<GameModeService>();
        var collector = app.Services.GetRequiredService<CollectorService>();
        return new
        {
            enabled = cfg.GameMode.Enabled,
            action = Configuration.GameModeAction.Normalize(cfg.GameMode.Action),
            poll_seconds = cfg.GameMode.PollSeconds,
            processes = cfg.GameMode.Processes,
            active = game.Active,
            trigger = game.Trigger,
            manual = game.ManualOverride,
            driver_suspended = collector.DriverSuspended,
            paused = collector.Paused,
            source = collector.SourceKind
        };
    }

    public sealed class AlertSettingsReq
    {
        public bool? Enabled { get; set; }
        public bool? Sound { get; set; }
    }

    public sealed class AlertTestReq
    {
        public string? SoundFile { get; set; }
    }

    /// <summary>Правила + активные тревоги + журнал + каталог метрик вкладки для выпадающего списка.</summary>
    public static object AlertsPayload(WebApplication app, string? tabId = null)
    {
        var alerts = app.Services.GetRequiredService<AlertService>();
        var tabs = app.Services.GetRequiredService<TabRegistry>();
        var tab = tabs.Resolve(string.IsNullOrEmpty(tabId) ? TabRegistry.LocalTabId : tabId)
                  ?? tabs.Resolve(TabRegistry.LocalTabId)!;
        return new
        {
            enabled = alerts.Settings.Enabled,
            sound = alerts.Settings.Sound,
            sound_supported = AlertSound.Supported,
            tab = tab.Id,
            rules = alerts.Rules().Select(r => new
            {
                r.Id,
                r.Enabled,
                r.Name,
                r.Tab,
                r.Metric,
                r.Condition,
                r.Threshold,
                r.ForSeconds,
                r.Hysteresis,
                r.Sound,
                r.SoundFile,
                r.Notify,
                r.RepeatSeconds,
                active = alerts.IsActive(r.Tab == "*" ? tab.Id : r.Tab, r.Id)
            }),
            active = alerts.Active(),
            events = alerts.RecentEvents(),
            metrics = Monitoring.MetricKeys.Catalog(tab.Bus.Latest)
        };
    }

    public static object ConfigPayload(WebApplication app)
    {
        var cfg = app.Services.GetRequiredService<AppConfig>();
        var tabs = app.Services.GetRequiredService<TabRegistry>();
        var runtime = app.Services.GetRequiredService<RuntimeInfo>();
        var remotes = app.Services.GetRequiredService<RemoteManagerService>();
        return new
        {
            thresholds = cfg.Thresholds,
            dashboard = new { title = cfg.Dashboard.Title, default_window_minutes = cfg.Dashboard.DefaultWindowMinutes, tab_sort = TabSortModes.Normalize(cfg.Dashboard.TabSort) },
            server = new { port = cfg.Server.Port },
            collector = new
            {
                refresh_interval_ms = cfg.Collector.RefreshIntervalMs,
                source = tabs.Resolve(TabRegistry.LocalTabId)?.Bus.Latest.Source is { Length: > 0 } s ? s : cfg.Collector.Source
            },
            tabs = tabs.All().Select(t => new
            {
                id = t.Id,
                name = t.Name,
                kind = t.Kind,
                url = t.Address ?? remotes.UrlOf(t.Id),
                online = IsOnline(t)
            }),
            elevated = runtime.Elevated,
            game_mode = GameModePayload(app),
            overlay = OverlayPayload(app),
            version = typeof(ApiEndpoints).Assembly.GetName().Version?.ToString(3),
            lib_version = PlatformLibVersion(),
            platform = PlatformName,
            debug = cfg.Debug
        };
    }

}
