using System.Text.Json;
using SystemMonitor.Api;
using SystemMonitor.Hardware.Native.Tuning;
using SystemMonitor.Services;

namespace SystemMonitor.Central;

public static class ControlApi
{
    public sealed record SettingsPatch(double? CpuTemperature, double? GpuTemperature, double? CpuLoad, double? NetworkLoad, string? VpnHost, int? VpnPort, bool? VpnEnabled, bool? DuplicateIpEnabled);
    public sealed record TelegramPatch(bool? Enabled, long? ChatId, string? ProblemTemplate, string? RecoveryTemplate, string? ReminderTemplate, string? Token);
    public sealed record SourceInput(string Name, string Url, string? Kind, string? Token);
    public sealed record SourceConnection(string Url, string? Token);
    public sealed record SourceName(string Name);
    public sealed record PairInput(string Key);
    private static object Settings(CentralSettings c) => new { c.CpuTemperature, c.GpuTemperature, c.CpuLoad, c.NetworkLoad, c.VpnHost, c.VpnPort, c.VpnEnabled, c.DuplicateIpEnabled };
    public static void Map(WebApplication app)
    {
        var api = app.MapGroup("/api/v1/control");
        api.MapGet("/settings", (CentralSettingsStore s) => Results.Json(Settings(s.Value), JsonOpts.Default));
        api.MapPatch("/settings", (CentralSettingsStore store, JsonElement body) => Patch(() =>
        {
            var p = Read<SettingsPatch>(body, "cpu_temperature,gpu_temperature,cpu_load,network_load,vpn_host,vpn_port,vpn_enabled,duplicate_ip_enabled");
            var c = store.Value;
            store.Update(p.CpuTemperature ?? c.CpuTemperature, p.GpuTemperature ?? c.GpuTemperature, p.CpuLoad ?? c.CpuLoad, p.NetworkLoad ?? c.NetworkLoad, c.TelegramEnabled, p.VpnHost, p.VpnPort, p.VpnEnabled, p.DuplicateIpEnabled);
            return Results.Json(Settings(store.Value), JsonOpts.Default);
        }));
        api.MapGet("/telegram", (TelegramSettings s) => Results.Json(s.Public(), JsonOpts.Default));
        api.MapPatch("/telegram", (TelegramSettings store, JsonElement body) => Patch(() =>
        {
            var p = Read<TelegramPatch>(body, "enabled,chat_id,problem_template,recovery_template,reminder_template,token");
            var c = store.Value;
            store.Update(new(p.Enabled ?? c.Enabled, p.ChatId ?? c.ChatId, p.ProblemTemplate ?? c.ProblemTemplate, p.RecoveryTemplate ?? c.RecoveryTemplate, p.ReminderTemplate ?? c.ReminderTemplate, p.Token));
            return Results.Json(store.Public(), JsonOpts.Default);
        }));
        api.MapGet("/sources", (TabRegistry tabs, RemoteManagerService remotes) => Results.Json(tabs.All().Where(t => t.Kind == "remote").Select(t => new { t.Id, t.Name, url = remotes.UrlOf(t.Id), kind = remotes.KindOf(t.Id) }), JsonOpts.Default));
        api.MapPost("/sources", async (SourceInput req, RemoteManagerService remotes, CancellationToken ct) =>
        {
            var (remote, error) = await remotes.AddAsync(req.Name, req.Url, req.Kind, req.Token, ct);
            return error is not null ? Results.BadRequest(new { error }) : Results.Json(new { id = remote!.Id, remote.Name, remote.Url, remote.Kind }, JsonOpts.Default);
        });
        api.MapPost("/sources/{id}/connection", async (string id, SourceConnection req, RemoteManagerService remotes, CancellationToken ct) =>
        {
            var error = await remotes.UpdateConnectionAsync(id, req.Url, req.Token, ct);
            return error is null ? Results.Ok(new { ok = true }) : Results.BadRequest(new { error });
        });
        api.MapPost("/sources/{id}/rename", async (string id, SourceName req, RemoteManagerService remotes) =>
        {
            var error = await remotes.RenameAsync(id, req.Name);
            return error is null ? Results.Ok(new { ok = true }) : Results.BadRequest(new { error });
        });
        api.MapDelete("/sources/{id}", async (string id, RemoteManagerService remotes) => await remotes.RemoveAsync(id) ? Results.Ok(new { ok = true }) : Results.NotFound(new { error = "source_not_found" }));
        api.MapGet("/gpu/{host}", async (string host, GpuControlService gpu, CancellationToken ct) => Results.Json(await gpu.Execute(host, new() { Operation = "state" }, ct), TuningJson.Options));
        api.MapPost("/gpu/{host}/command", async (string host, TuningCommand command, GpuControlService gpu, CancellationToken ct) => Results.Json(await gpu.Execute(host, command, ct), TuningJson.Options));
        api.MapPost("/gpu/{host}/pair", async (string host, PairInput req, GpuControlService gpu, CancellationToken ct) => Results.Json(await gpu.Pair(host, req.Key ?? "", ct), TuningJson.Options));
        api.MapPost("/proxmox/action", (ProxmoxEndpoints.Command req, ProxmoxMonitor monitor, CancellationToken ct) => ProxmoxEndpoints.Reply(() => monitor.Action(req.Id, req.Action, req.ForceConfirmed, ct)));
    }
    private static T Read<T>(JsonElement body, string fields)
    {
        var allowed = fields.Split(',').ToHashSet();
        if (body.ValueKind != JsonValueKind.Object || body.EnumerateObject().Any(p => !allowed.Contains(p.Name) || p.Value.ValueKind == JsonValueKind.Null)) throw new ArgumentException("Неизвестное поле или null в настройках.");
        return body.Deserialize<T>(JsonOpts.Default) ?? throw new ArgumentException("Пустые настройки.");
    }
    private static IResult Patch(Func<IResult> apply)
    {
        try { return apply(); }
        catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
        catch (JsonException) { return Results.BadRequest(new { error = "Неверный тип значения настройки." }); }
    }
}
