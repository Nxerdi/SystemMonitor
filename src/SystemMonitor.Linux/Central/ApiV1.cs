using System.Globalization;
using System.Text.Json;
using SystemMonitor.Api;
using SystemMonitor.Services;

namespace SystemMonitor.Central;

public static class ApiV1
{
    public sealed record DeliveryResult(string Lease, long? MessageId, string? Error = null, int RetrySeconds = 30);
    public sealed record OffsetUpdate(string BotId, long Offset);
    public sealed record BotCommand(long ChatId, string Text, string BotId);
    public sealed record BotIdentity(string BotId);
    private static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    private static string BotId(TelegramConfig cfg) => cfg.Token.Split(':')[0];
    public static void Map(WebApplication app)
    {
        var api = app.MapGroup("/api/v1");
        api.MapGet("/status", (TabRegistry tabs, IncidentStore incidents) => Results.Json(new { api_version = "1", application_version = Program.AppVersion, server_time = Now, hosts = tabs.All().Count(), active_incidents = incidents.List(true, limit: 2000).Count }, JsonOpts.Default));
        api.MapGet("/hosts", (TabRegistry tabs) => Results.Json(tabs.All().Select(t => new { t.Id, t.Name, t.Kind, online = Fresh(t), collected_at = t.Bus.Latest.Timestamp }), JsonOpts.Default));
        api.MapGet("/hosts/{id}", (string id, TabRegistry tabs) => tabs.TryGet(id, out var tab) && tab is not null
            ? Results.Json(new { tab.Id, tab.Name, tab.Kind, online = Fresh(tab), snapshot = tab.Bus.Latest }, JsonOpts.Default) : Results.NotFound(new { error = "host_not_found" }));
        api.MapGet("/incidents", (IncidentStore store, bool? active, string? ip, int? limit) => Results.Json(store.List(active ?? true, ip, limit ?? 200), JsonOpts.Default));
        api.MapGet("/network", (CentralMonitor monitor, NetworkHealthMonitor network) => Results.Json(new { router = monitor.RouterStatus(), connectivity = network.Status() }, JsonOpts.Default));
        api.MapGet("/mining", (MiningMonitor monitor) => Results.Json(new { monitor.Configured, error = monitor.ConfigurationError, sources = monitor.Status, pearl_yield = monitor.Yield }, JsonOpts.Default));
        api.MapGet("/proxmox", (ProxmoxMonitor monitor) => Results.Json(monitor.Status, JsonOpts.Default));
        api.MapGet("/openapi.json", () => Results.Json(Spec()));
        api.MapGet("/telegram/config", (TelegramSettings telegram, IncidentStore store) =>
        {
            var cfg = telegram.Value;
            return Results.Json(new { cfg.Enabled, cfg.Token, cfg.ChatId, bot_id = BotId(cfg), offset = store.TelegramOffset(BotId(cfg)) }, JsonOpts.Default);
        });
        api.MapPost("/telegram/updates", (TelegramSettings telegram, IncidentStore store, OffsetUpdate req) =>
        {
            if (req.BotId != BotId(telegram.Value) || req.Offset is < 0 or > 9_007_199_254_740_991) return Results.BadRequest(new { error = "invalid_offset_or_bot" });
            return Results.Json(new { offset = store.TelegramOffset(req.BotId, req.Offset) });
        });
        api.MapPost("/telegram/next", (TelegramSettings telegram, IncidentStore store, BotIdentity req) =>
        {
            var cfg = telegram.Value;
            if (req.BotId != BotId(cfg)) return Results.Conflict(new { error = "bot_configuration_changed" });
            if (!cfg.Enabled || cfg.Token.Length == 0 || cfg.ChatId == 0) return Results.NoContent();
            var claimed = store.Claim(Now);
            return claimed is { } item ? Results.Json(new { id = item.Row.Id, lease = item.Lease, chat_id = cfg.ChatId, text = TelegramSettings.Render(cfg, item.Row), attempts = item.Row.Attempts }, JsonOpts.Default) : Results.NoContent();
        });
        api.MapPost("/telegram/deliveries/{id:long}/result", (long id, DeliveryResult req, TelegramSettings telegram, IncidentStore store) =>
        {
            if (req.Lease is not { Length: 32 } || (req.Error is null && req.MessageId is not > 0) || req.Error?.Length > 1000) return Results.BadRequest(new { error = "invalid_delivery_result" });
            string? error = req.Error;
            if (error is not null && telegram.Value.Token.Length > 0) error = error.Replace(telegram.Value.Token, "[redacted]");
            return store.Acknowledge(id, req.Lease, Now, req.MessageId, error, req.RetrySeconds) ? Results.Ok(new { ok = true }) : Results.Conflict(new { error = "delivery_lease_expired_or_cancelled" });
        });
        api.MapPost("/telegram/command", (BotCommand req, TelegramSettings telegram, TabRegistry tabs, IncidentStore store, MiningMonitor mining, NetworkHealthMonitor network, CentralMonitor monitor) =>
        {
            if (!telegram.Value.Enabled || req.ChatId != telegram.Value.ChatId || req.BotId != BotId(telegram.Value)) return Results.NoContent();
            if (req.Text is null || req.Text.Length > 512) return Results.BadRequest(new { error = "invalid_command" });
            string command = req.Text.Split(' ', 2)[0].Split('@')[0].ToLowerInvariant();
            string text = command switch
            {
                "/status" => $"System Monitor {Program.AppVersion}\nВ сети: {tabs.All().Count(Fresh)} / {tabs.All().Count()}\nАктивных проблем: {store.List(true, limit: 2000).Count}",
                "/hosts" => string.Join("\n\n", tabs.All().Select(HostMessage)),
                "/alerts" => string.Join("\n", store.List(true).Select(i => $"#{i.Id} · {i.Host} ({i.Ip}): {i.Title}")) is { Length: > 0 } alerts ? alerts : "Активных проблем нет.",
                "/mining" => string.Join("\n", mining.Status.Select(s => $"{s.Name}: {(s.Online ? "API доступен" : "API недоступен")} · " + (s.Stats is null ? "нет данных хешрейта" : string.Join(", ", s.Stats.Algorithms.Select(a => $"{a.Name}: {Number(a.Hashrate)} H/s"))))) is { Length: > 0 } miners ? miners : "Источники майнинга не настроены.",
                "/network" => NetworkMessage(network, monitor),
                "/start" or "/help" => "System Monitor\n/status — сводка\n/hosts — компьютеры и GPU\n/alerts — активные проблемы\n/mining — хешрейт\n/network — VPN и сеть",
                _ => "Неизвестная команда. Список: /help"
            };
            return Results.Json(new { chat_id = req.ChatId, text = Limit(text) }, JsonOpts.Default);
        });
    }
    private static bool Fresh(TabContext tab) => tab.Bus.Latest.Online && tab.Bus.Latest.Timestamp >= Now - 30;
    private static string Number(double? n) => n?.ToString("0.##", CultureInfo.InvariantCulture) ?? "нет данных";
    private static string HostMessage(TabContext tab) => !Fresh(tab) ? $"○ {tab.Name}: нет свежих данных" :
        $"● {tab.Name}\nCPU: {Number(tab.Bus.Latest.Cpu?.Load)} %; {Number(tab.Bus.Latest.Cpu?.Temperature)} °C\nRAM: {Number(tab.Bus.Latest.Memory?.UsedGb)} / {Number(tab.Bus.Latest.Memory?.TotalGb)} ГБ\n" +
        string.Join("\n", tab.Bus.Latest.Gpus.Select(g => $"{g.Name}: {Number(g.Temperature)} °C, {Number(g.Power)} Вт, {Number(g.Load)} %"));
    private static string NetworkMessage(NetworkHealthMonitor network, CentralMonitor monitor)
    {
        var state = JsonSerializer.SerializeToElement(network.Status(), JsonOpts.Default);
        var vpn = state.GetProperty("vpn");
        var lan = state.GetProperty("lan");
        var router = JsonSerializer.SerializeToElement(monitor.RouterStatus(), JsonOpts.Default);
        string reachable = vpn.GetProperty("reachable").ValueKind == JsonValueKind.Null ? "нет данных" : vpn.GetProperty("reachable").GetBoolean() ? "доступен" : "недоступен";
        return $"VPN: {reachable}\nARP: {lan.GetProperty("hosts_checked")} адресов, конфликтов {lan.GetProperty("conflicts").GetArrayLength()}\nРоутер: " +
            (router.GetProperty("error").ValueKind == JsonValueKind.Null ? "опрос работает" : router.GetProperty("error").GetString());
    }
    private static string Limit(string text) => text.Length <= 4096 ? text : text[..(char.IsHighSurrogate(text[4095]) ? 4095 : 4096)];
    public static object Spec()
    {
        string[] read = ["status", "hosts", "hosts/{id}", "incidents", "network", "mining", "proxmox", "openapi.json"];
        var paths = read.ToDictionary(p => "/api/v1/" + p, p => (object)new { get = new
        {
            summary = p, operationId = "read_" + p.Replace('/', '_').Replace("{", "").Replace("}", "").Replace('.', '_'),
            parameters = p == "hosts/{id}" ? new object[] { new { name = "id", @in = "path", required = true, schema = new { type = "string" } } } :
                p == "incidents" ? new object[] { new { name = "active", @in = "query", schema = new { type = "boolean", @default = true } }, new { name = "ip", @in = "query", schema = new { type = "string" } }, new { name = "limit", @in = "query", schema = new { type = "integer", minimum = 1, maximum = 2000, @default = 200 } } } : [],
            responses = new Dictionary<string, object> { ["200"] = new { description = "JSON monitoring data; Unix timestamps in seconds, unavailable sensors are null" }, ["401"] = new { description = "Invalid API key" }, ["404"] = new { description = "Unknown host or endpoint" } }
        } });
        foreach (var (route, method, fields) in new[]
        {
            ("config", "get", ""), ("next", "post", "bot_id"), ("command", "post", "bot_id,chat_id,text"),
            ("updates", "post", "bot_id,offset"), ("deliveries/{id}/result", "post", "lease,message_id,error,retry_seconds")
        })
        {
            var operation = new Dictionary<string, object>
            {
                ["summary"] = "Worker key only: " + route,
                ["description"] = "Requires the dedicated Telegram worker key; the read key is forbidden.",
                ["responses"] = new Dictionary<string, object> { ["200"] = new { description = "JSON result" }, ["204"] = new { description = "No delivery or no authorized reply" }, ["401"] = new { description = "Invalid key" }, ["403"] = new { description = "Worker key required" }, ["409"] = new { description = "Bot changed or delivery lease no longer valid" } }
            };
            if (method == "post") operation["requestBody"] = new { required = true, content = new Dictionary<string, object> { ["application/json"] = new { schema = new { type = "object", description = "Fields: " + fields } } } };
            if (route.Contains("{id}")) operation["parameters"] = new[] { new { name = "id", @in = "path", required = true, schema = new { type = "integer", format = "int64" } } };
            paths["/api/v1/telegram/" + route] = new Dictionary<string, object> { [method] = operation };
        }
        foreach (var (route, methods) in new[] { ("settings", "get,patch"), ("telegram", "get,patch"), ("sources", "get,post"), ("sources/{id}", "delete"), ("sources/{id}/connection", "post"), ("sources/{id}/rename", "post"), ("gpu/{host}", "get"), ("gpu/{host}/command", "post"), ("gpu/{host}/pair", "post"), ("proxmox/action", "post") })
        {
            var operations = new Dictionary<string, object>();
            foreach (var method in methods.Split(','))
            {
                var operation = new Dictionary<string, object> { ["summary"] = "Control key only: " + route, ["description"] = "Requires the separate control key; read and worker keys are forbidden. See docs/CLI.md for payloads.", ["responses"] = new Dictionary<string, object> { ["200"] = new { description = "JSON result; check ok/error on GPU responses" }, ["400"] = new { description = "Invalid settings" }, ["403"] = new { description = "Control key required" } } };
                if (route.Contains('{')) operation["parameters"] = new[] { new { name = route.Contains("{id}") ? "id" : "host", @in = "path", required = true, schema = new { type = "string" } } };
                if (method is "post" or "patch") operation["requestBody"] = new { required = true, content = new Dictionary<string, object> { ["application/json"] = new { schema = new { type = "object" } } } };
                operations[method] = operation;
            }
            paths["/api/v1/control/" + route] = operations;
        }
        return new { openapi = "3.0.3", info = new { title = "System Monitor API", version = "1.1.0" }, security = new[] { new Dictionary<string, string[]> { ["bearerAuth"] = [] } }, components = new { securitySchemes = new { bearerAuth = new { type = "http", scheme = "bearer" } } }, paths };
    }
}
