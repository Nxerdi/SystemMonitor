using System.Text.Json;
using SystemMonitor.Api;

namespace SystemMonitor.Central;

public static class ProxmoxEndpoints
{
    public sealed record Command(string Id, string Action, bool ForceConfirmed);
    public static void Map(WebApplication app)
    {
        var routes = app.MapGroup("/api/proxmox");
        routes.MapGet("", (ProxmoxMonitor monitor) => Results.Json(monitor.Status, JsonOpts.Default));
        routes.MapGet("/history", (ProxmoxMonitor monitor, string id, CancellationToken ct) => Reply(() => monitor.History(id, ct)));
        routes.MapGet("/tasks", (ProxmoxMonitor monitor, string id, CancellationToken ct) => Reply(() => monitor.Tasks(id, ct)));
        routes.MapPost("/action", (ProxmoxMonitor monitor, Command command, CancellationToken ct) =>
            Reply(() => monitor.Action(command.Id, command.Action, command.ForceConfirmed, ct)));
    }
    internal static async Task<IResult> Reply(Func<Task<JsonElement>> run)
    {
        try { return Results.Json(await run()); }
        catch (ArgumentException error) { return Results.BadRequest(new { error = error.Message }); }
        catch (Exception error) when (error is HttpRequestException or JsonException or TaskCanceledException)
        { return Results.Json(new { error = "Proxmox не подтвердил запрос. Проверьте задачи перед повтором." }, statusCode: 502); }
    }
}
