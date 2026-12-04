using System.Net;
using SystemMonitor.Hardware.Native.Tuning;
using SystemMonitor.Services;

namespace SystemMonitor.Api;

public static class GpuControlEndpoints
{
    public static void Map(WebApplication app)
    {
        // Direct access is loopback-only; the authenticated central reverse proxy also connects over loopback.
        app.MapPost("/api/gpu-control", async (HttpContext ctx, LocalGpuCommand req, GpuControlService service, CancellationToken ct) =>
        {
            if (ctx.Connection.RemoteIpAddress is not { } ip || !IPAddress.IsLoopback(ip)) return Results.StatusCode(403);
            if (string.IsNullOrEmpty(req.Tab) || req.Command is null) return Results.BadRequest();
            var view = await service.Execute(req.Tab, req.Command, ct);
            return Results.Json(view, TuningJson.Options);
        });
        app.MapPost("/api/gpu-control/pair", async (HttpContext ctx, PairGpuCommand req, GpuControlService service, CancellationToken ct) =>
        {
            if (ctx.Connection.RemoteIpAddress is not { } ip || !IPAddress.IsLoopback(ip)) return Results.StatusCode(403);
            return Results.Json(await service.Pair(req.Tab, req.Key?.Trim() ?? "", ct), TuningJson.Options);
        });
    }
    public sealed record LocalGpuCommand(string Tab, TuningCommand Command);
    public sealed record PairGpuCommand(string Tab, string Key);
}
