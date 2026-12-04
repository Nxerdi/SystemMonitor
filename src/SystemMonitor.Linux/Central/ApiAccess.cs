using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SystemMonitor.Api;

namespace SystemMonitor.Central;

public sealed record ApiKeys(string ReadKey, string WorkerKey, string? ControlKey = null);
public sealed class ApiAccess
{
    public ApiKeys Keys { get; }
    public ApiAccess()
    {
        string path = Environment.GetEnvironmentVariable("SM_API_ACCESS_FILE") ?? Path.Combine(Path.GetDirectoryName(Environment.GetEnvironmentVariable("SM_CENTRAL_CONFIG") ?? "/etc/systemmonitor/central.json")!, "api-access.json");
        if (!File.Exists(path)) IntegrationSetup.Save(path, new ApiKeys(NewKey(), NewKey(), NewKey()));
        Keys = JsonSerializer.Deserialize<ApiKeys>(File.ReadAllText(path), JsonOpts.Default) ?? throw new InvalidDataException("Некорректный файл API-ключей.");
        if (Keys.ControlKey is null) { Keys = Keys with { ControlKey = NewKey() }; IntegrationSetup.Save(path, Keys); }
        if (!Valid(Keys.ReadKey) || !Valid(Keys.WorkerKey) || !Valid(Keys.ControlKey) || new[] { Keys.ReadKey, Keys.WorkerKey, Keys.ControlKey }.Distinct().Count() != 3) throw new InvalidDataException("API-ключи должны быть разными 256-битными ключами.");
    }
    private static string NewKey() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
    private static bool Valid(string? key) => key is { Length: 64 } && key.All(Uri.IsHexDigit);
    private static bool Matches(string expected, string supplied) => Valid(supplied) && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(supplied));
    public string? Scope(string authorization) => !authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? null :
        Matches(Keys.WorkerKey, authorization[7..]) ? "worker" : Matches(Keys.ControlKey!, authorization[7..]) ? "control" : Matches(Keys.ReadKey, authorization[7..]) ? "read" : null;

    public static void Use(WebApplication app)
    {
        app.Use(async (ctx, next) =>
        {
            if (!ctx.Request.Path.StartsWithSegments("/api/v1")) { await next(ctx); return; }
            ctx.Response.Headers.CacheControl = "no-store";
            var access = ctx.RequestServices.GetRequiredService<ApiAccess>();
            string? scope = access.Scope(ctx.Request.Headers.Authorization.ToString());
            if (scope is null) { ctx.Response.Headers.WWWAuthenticate = "Bearer"; ctx.Response.StatusCode = 401; await ctx.Response.WriteAsJsonAsync(new { error = "invalid_api_key" }); return; }
            bool workerRoute = ctx.Request.Path.StartsWithSegments("/api/v1/telegram");
            bool controlRoute = ctx.Request.Path.StartsWithSegments("/api/v1/control");
            if (workerRoute ? scope != "worker" : controlRoute ? scope != "control" : ctx.Request.Method != "GET")
            { ctx.Response.StatusCode = 403; await ctx.Response.WriteAsJsonAsync(new { error = "insufficient_scope" }); return; }
            ctx.Items["SM.ApiV1"] = true;
            await next(ctx);
        });
    }
}
