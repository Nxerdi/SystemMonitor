using System.Text.Json;
using SystemMonitor.Hardware.Native.Tuning;

namespace SystemMonitor.Server;

public static class GpuControlEndpoint
{
    public static void Map(WebApplication app, ServerConfig cfg)
    {
        var signature = new TuningSignature();
        app.MapPost(TuningSignature.Path, async (HttpContext ctx) =>
        {
            if (!cfg.GpuControlEnabled || !TuningSignature.ValidKey(cfg.GpuControlKey)) { ctx.Response.StatusCode = 404; return; }
            if (ctx.Request.ContentLength > 32768) { ctx.Response.StatusCode = 413; return; }
            using var reader = new StreamReader(ctx.Request.Body);
            string body = await reader.ReadToEndAsync(ctx.RequestAborted);
            if (body.Length > 32768) { ctx.Response.StatusCode = 413; return; }
            string time = ctx.Request.Headers[TuningSignature.TimeHeader].ToString();
            string nonce = ctx.Request.Headers[TuningSignature.NonceHeader].ToString();
            if (!signature.Verify(cfg.GpuControlKey, time, nonce, body,
                ctx.Request.Headers[TuningSignature.SignatureHeader].ToString(), DateTimeOffset.UtcNow.ToUnixTimeSeconds()))
            { ctx.Response.StatusCode = 401; return; }
            TuningView result;
            try
            {
                var command = JsonSerializer.Deserialize<TuningCommand>(body, TuningJson.Options) ?? throw new ArgumentException("Нет команды.");
                result = app.Services.GetRequiredService<GpuTuningController>().Execute(command);
            }
            catch (Exception ex) { result = new TuningView { Ok = false, Error = ex.Message }; }
            string response = JsonSerializer.Serialize(result, TuningJson.Options);
            ctx.Response.ContentType = "application/json; charset=utf-8";
            ctx.Response.Headers[TuningSignature.SignatureHeader] = TuningSignature.Sign(cfg.GpuControlKey, "response", time, nonce, response);
            await ctx.Response.WriteAsync(response);
        });
    }
}
