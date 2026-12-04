using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.RateLimiting;

namespace SystemMonitor.Central;

public sealed record WebCredential(string Username, string Salt, string Hash, int Iterations)
{
    public bool Matches(string username, string password)
    {
        if (password.Length > 1024 || username.Length > 128) return false;
        byte[] candidate = Rfc2898DeriveBytes.Pbkdf2(password, Convert.FromBase64String(Salt), Iterations, HashAlgorithmName.SHA256, 32);
        return CryptographicOperations.FixedTimeEquals(candidate, Convert.FromBase64String(Hash)) && username == Username;
    }
}

public static class CentralWebAuth
{
    private const string Scheme = "CentralCookie";
    public static bool Configure(IServiceCollection services)
    {
        string path = Environment.GetEnvironmentVariable("SM_CENTRAL_AUTH_FILE") ?? "/etc/systemmonitor/web-auth.json";
        if (!File.Exists(path))
        {
            if (Environment.GetEnvironmentVariable("SM_CENTRAL_AUTH_REQUIRED") == "1") throw new FileNotFoundException("Обязательный файл авторизации отсутствует.", path);
            return false;
        }
        var credential = JsonSerializer.Deserialize<WebCredential>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidDataException("Некорректный файл учётной записи.");
        if (credential.Iterations is < 100_000 or > 2_000_000 || Convert.FromBase64String(credential.Salt).Length < 16 || Convert.FromBase64String(credential.Hash).Length != 32)
            throw new InvalidDataException("Некорректный хэш учётной записи.");
        services.AddSingleton(credential);
        string keys = Environment.GetEnvironmentVariable("SM_CENTRAL_AUTH_KEYS") ?? "/var/lib/systemmonitor/auth-keys";
        Directory.CreateDirectory(keys);
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(keys, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        services.AddDataProtection().SetApplicationName("SystemMonitor.Central").PersistKeysToFileSystem(new DirectoryInfo(keys));
        services.AddAuthentication(Scheme).AddCookie(Scheme, options =>
        {
            options.Cookie.Name = "sm.session";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            options.ExpireTimeSpan = TimeSpan.FromDays(7);
            options.SlidingExpiration = true;
        });
        services.AddRateLimiter(options =>
        {
            options.AddFixedWindowLimiter("login", limiter => { limiter.PermitLimit = 10; limiter.Window = TimeSpan.FromMinutes(1); limiter.QueueLimit = 0; });
            options.OnRejected = async (context, ct) =>
            {
                context.HttpContext.Response.StatusCode = 429;
                context.HttpContext.Response.Headers.RetryAfter = "60";
                context.HttpContext.Response.ContentType = "text/html; charset=utf-8";
                await context.HttpContext.Response.WriteAsync(Page("Слишком много попыток. Повторите вход через минуту."), ct);
            };
        });
        return true;
    }

    public static void Use(WebApplication app)
    {
        app.UseRouting();
        app.UseAuthentication();
        app.UseRateLimiter();
        app.Use(async (ctx, next) =>
        {
            if (ctx.Request.Path == "/health" || ctx.Request.Path == "/login" || ctx.Request.Path == "/auth/login" || ctx.User.Identity?.IsAuthenticated == true || ctx.Items.ContainsKey("SM.ApiV1"))
            { await next(ctx); return; }
            ctx.Response.Headers.CacheControl = "no-store";
            if (ctx.Request.Path.StartsWithSegments("/api") || ctx.Request.Path == "/ws")
            { ctx.Response.StatusCode = 401; await ctx.Response.WriteAsJsonAsync(new { error = "Требуется вход в System Monitor" }); }
            else ctx.Response.Redirect("/login");
        });
        app.MapGet("/login", (HttpContext ctx) =>
        {
            ctx.Response.Headers.CacheControl = "no-store";
            return ctx.User.Identity?.IsAuthenticated == true ? Results.Redirect("/") : Results.Content(Page(""), "text/html; charset=utf-8");
        });
        app.MapPost("/auth/login", async (HttpContext ctx, WebCredential credential) =>
        {
            ctx.Response.Headers.CacheControl = "no-store";
            if (!ctx.Request.HasFormContentType) return Results.BadRequest();
            var form = await ctx.Request.ReadFormAsync();
            if (!credential.Matches(form["username"].ToString(), form["password"].ToString()))
                return Results.Content(Page("Неверный логин или пароль."), "text/html; charset=utf-8", statusCode: 401);
            var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, credential.Username)], Scheme);
            await ctx.SignInAsync(Scheme, new ClaimsPrincipal(identity), new AuthenticationProperties { IsPersistent = form["remember"] == "on" });
            return Results.Redirect("/");
        }).RequireRateLimiting("login");
        app.MapPost("/auth/logout", async (HttpContext ctx) => { await ctx.SignOutAsync(Scheme); return Results.Redirect("/login"); });
    }

    // No scripts or external assets: this page also renders in Chrome app windows before sign-in.
    private static string Page(string error) => """
        <!doctype html><html lang="ru"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>Вход · System Monitor</title>
        <style>*{box-sizing:border-box}body{margin:0;min-height:100vh;display:grid;place-items:center;background:#080e0c;color:#d7f9e7;font:16px system-ui;padding:24px}.card{width:min(420px,100%);padding:32px;border:1px solid #167645;border-radius:16px;background:#0c1812}small{color:#32d984;letter-spacing:2px}h1{font-size:26px;margin:14px 0 8px}p{color:#93b9a4;line-height:1.5}label{display:block;margin:20px 0 8px;font-size:14px}input:not([type=checkbox]){display:block;width:100%;background:#060f0a;border:1px solid #35674b;color:#e0ffec;border-radius:8px;padding:12px;font:inherit}input:focus{outline:2px solid #32d984}button{margin-top:24px;width:100%;border:0;border-radius:8px;background:#30cd7e;color:#042411;padding:13px;font:600 16px system-ui;cursor:pointer}.remember{display:flex;align-items:center;gap:9px}.error{color:#ffb1a1}footer{margin-top:22px;font-size:12px;color:#6c9980}</style></head>
        <body><main class="card"><small>SYSTEM MONITOR</small><h1>Вход в панель</h1><p>Мониторинг серверов, сеть и уведомления.</p><p class="error" role="alert">ERROR</p>
        <form method="post" action="/auth/login"><label for="username">Логин</label><input id="username" name="username" autocomplete="username" required autofocus maxlength="128"><label for="password">Пароль</label><input id="password" name="password" type="password" autocomplete="current-password" required maxlength="1024"><label class="remember"><input name="remember" type="checkbox">Запомнить вход на 7 дней</label><button type="submit">Войти</button></form><footer>Сбор данных и уведомления работают, даже когда панель закрыта.</footer></main></body></html>
        """.Replace("ERROR", System.Net.WebUtility.HtmlEncode(error));
}
