using SystemMonitor.Api;
namespace SystemMonitor.Central;

public static class CentralEndpoints
{
    public static void Map(WebApplication app)
    {
        app.MapPost("/api/central/api-access/read-key", (HttpContext ctx, ApiAccess access) =>
        {
            ctx.Response.Headers.CacheControl = "no-store";
            return Results.Json(new { key = access.Keys.ReadKey });
        });
        app.MapPost("/api/central/api-access/control-key", (HttpContext ctx, ApiAccess access) =>
        {
            ctx.Response.Headers.CacheControl = "no-store";
            return Results.Json(new { key = access.Keys.ControlKey });
        });
        app.MapGet("/api/central/telegram", (TelegramSettings telegram) => Results.Json(telegram.Public(), JsonOpts.Default));
        app.MapPost("/api/central/telegram", (TelegramSettings telegram, TelegramUpdate req) =>
        {
            try { telegram.Update(req); return Results.Json(telegram.Public(), JsonOpts.Default); }
            catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
        });
        app.MapPost("/api/central/telegram/check", async (TelegramSettings telegram, CancellationToken ct) =>
        {
            try { return Results.Json(new { username = await telegram.Check(ct) }); }
            catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
        });
        app.MapGet("/api/central/ui-defaults", () =>
        {
            const string path = "/etc/systemmonitor/ui-defaults.json";
            return File.Exists(path) ? Results.File(path, "application/json") : Results.Json(new { });
        });
        app.MapGet("/api/central", (HttpContext ctx, CentralSettingsStore settings, IncidentStore store, CentralMonitor monitor, NetworkHealthMonitor network, TelegramSettings telegram) => Results.Json(new
        {
            enabled = true, settings = new { settings.Value.CpuTemperature, settings.Value.GpuTemperature, settings.Value.CpuLoad, settings.Value.NetworkLoad, settings.Value.RetentionDays, settings.Value.WanCapacityBps, TelegramEnabled = telegram.Value.Enabled, settings.Value.VpnHost, settings.Value.VpnPort, settings.Value.VpnEnabled, settings.Value.DuplicateIpEnabled, vpn_repeat_seconds = 300 },
            session_authenticated = ctx.User.Identity?.IsAuthenticated == true,
            active = store.List(true), history = store.List(false), router = monitor.RouterStatus(), network = network.Status(), telegram = new { configured = monitor.TelegramConfigured, delivery = store.DeliveryStatus() }
        }, JsonOpts.Default));
        app.MapGet("/api/central/history", (IncidentStore store, string? host, int? limit) => Results.Json(store.List(false, host, limit ?? 200), JsonOpts.Default));
        app.MapGet("/api/central/ports/{port}", (IncidentStore store, string port) => Results.Json(store.PortHistory(port), JsonOpts.Default));
        app.MapPost("/api/central/settings", (CentralSettingsStore settings, TelegramSettings telegram, SettingsReq req) =>
        {
            try { settings.Update(req.CpuTemperature, req.GpuTemperature, req.CpuLoad, req.NetworkLoad, req.TelegramEnabled ?? settings.Value.TelegramEnabled, req.VpnHost, req.VpnPort, req.VpnEnabled, req.DuplicateIpEnabled); if (req.TelegramEnabled is bool enabled) telegram.SetEnabled(enabled); return Results.Json(new { ok = true }); }
            catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
        });
    }
    public sealed record SettingsReq(double CpuTemperature, double GpuTemperature, double CpuLoad, double NetworkLoad, bool? TelegramEnabled = null, string? VpnHost = null, int? VpnPort = null, bool? VpnEnabled = null, bool? DuplicateIpEnabled = null);
}
