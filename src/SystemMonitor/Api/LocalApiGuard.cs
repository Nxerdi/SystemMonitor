using Microsoft.AspNetCore.Http;

namespace SystemMonitor.Api;

/// <summary>
/// Защита локального API от страниц чужих сайтов. Приложение слушает 127.0.0.1 без пароля, поэтому любая открытая
/// в браузере страница может постучаться на http://127.0.0.1:8080: через DNS-ребиндинг (свой домен, который то указывает
/// на чужой сервер, то на 127.0.0.1) она читает и меняет настройки, в том числе подменяет адрес SM-вкладки и получает
/// её токен. Две проверки закрывают оба пути:
///  - заголовок Host обязан быть адресом самого приложения (localhost, 127.0.0.1, [::1] — а при прослушивании сети ещё
///    IP-адреса и имя машины); чужое доменное имя, даже указывающее на 127.0.0.1, отклоняется;
///  - заголовок Origin (его добавляют браузеры к запросам с других сайтов и ко всем POST/PATCH/DELETE и WebSocket)
///    обязан совпасть с Host, иначе кросс-сайтовая форма или fetch отклоняется.
/// Запросы без Origin (curl, тесты, сам фронтенд при обычном GET) проходят: подделать их из страницы нельзя.
/// </summary>
public static class LocalApiGuard
{
    public static void Use(WebApplication app, string bindHost)
    {
        var allowAnyIpLiteral = !IsLoopbackHost(bindHost);
        app.Use(async (ctx, next) =>
        {
            var (ok, reason) = Check(ctx.Request.Host, ctx.Request.Headers.Origin.ToString(), allowAnyIpLiteral);
            if (!ok)
            {
                ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                ctx.Response.ContentType = "text/plain; charset=utf-8";
                await ctx.Response.WriteAsync(reason);
                return;
            }
            await next();
        });
    }

    internal static (bool Ok, string Reason) Check(HostString host, string origin, bool allowAnyIpLiteral)
    {
        if (!HostAllowed(host.Host, allowAnyIpLiteral))
            return (false, "Host не разрешён: приложение отвечает только по localhost/IP-адресу");
        if (!string.IsNullOrEmpty(origin) && !OriginMatches(origin, host))
            return (false, "Origin не совпадает с Host: запрос с другого сайта отклонён");
        return (true, "");
    }

    internal static bool HostAllowed(string host, bool allowAnyIpLiteral)
    {
        if (string.IsNullOrEmpty(host)) return false;
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase))
            return true;
        if (System.Net.IPAddress.TryParse(host.Trim('[', ']'), out var ip))
            return allowAnyIpLiteral || System.Net.IPAddress.IsLoopback(ip);
        // имя машины — только если приложение слушает сеть (иначе оно не нужно, а ребиндинг на чужое имя недопустим)
        return allowAnyIpLiteral && host.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase);
    }

    internal static bool OriginMatches(string origin, HostString host)
    {
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return false;
        var originHost = uri.IdnHost;
        var requestHost = host.Host.Trim('[', ']');
        if (!string.Equals(originHost, requestHost, StringComparison.OrdinalIgnoreCase)) return false;
        // порт: у Host может быть не указан (стандартный порт схемы)
        var requestPort = host.Port ?? uri.Port;
        return uri.Port == requestPort;
    }

    private static bool IsLoopbackHost(string host) =>
        host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
        (System.Net.IPAddress.TryParse(host, out var ip) && System.Net.IPAddress.IsLoopback(ip));
}
