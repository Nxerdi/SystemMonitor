using System.Text.Json;
using System.Text.RegularExpressions;
using SystemMonitor.Api;

namespace SystemMonitor.Central;

public static class IntegrationEndpoints
{
    public sealed record ProxmoxInput(string? Address, string? ReadToken, string? ControlToken, string? Fingerprint, bool Save);
    public sealed record RouterInput(string? Address, long WanMbps, string? HostKey, bool Save);

    public static void Map(WebApplication app)
    {
        var endpoints = app.MapGroup("/api/central/integrations");
        endpoints.MapGet("/openwrt/script", () =>
        {
            using var stream = typeof(IntegrationEndpoints).Assembly.GetManifestResourceStream("SystemMonitor.OpenWrt.Script")!;
            using var reader = new StreamReader(stream);
            return Results.File(System.Text.Encoding.UTF8.GetBytes(reader.ReadToEnd().Replace("\r\n", "\n")),
                "text/plain; charset=utf-8", "sm-port-stats.sh");
        });
        endpoints.MapGet("", (CentralSettingsStore settings, ProxmoxMonitor pve) =>
        {
            var cfg = settings.Value;
            var publicKey = File.Exists(cfg.RouterKey + ".pub") ? File.ReadAllText(cfg.RouterKey + ".pub").Trim() : null;
            return Results.Json(new
            {
                proxmox = new { address = pve.Address, configured = pve.Status.Configured, pve.Status.CanManage },
                openwrt = new { address = cfg.RouterHost, wan_mbps = cfg.WanCapacityBps / 1_000_000, public_key = publicKey }
            }, JsonOpts.Default);
        });
        endpoints.MapPost("/proxmox", (ProxmoxInput input, ProxmoxMonitor pve, CancellationToken ct) =>
            Run(async () =>
            {
                int count = await pve.Setup(input.Address?.Trim(), input.ReadToken, input.ControlToken, input.Fingerprint, input.Save, ct);
                return input.Save ? $"Proxmox подключён. Узлов доступно: {count}." : $"Проверка успешна. Узлов доступно: {count}.";
            }, "Не удалось прочитать Proxmox API. Проверьте адрес, права токена и отпечаток TLS.", ct));
        endpoints.MapPost("/openwrt", (RouterInput input, CentralSettingsStore settings, CancellationToken ct) =>
            Run(() => SetupRouter(input, settings, ct), "OpenWrt не вернул статистику. Проверьте ключ хоста и команду сбора на роутере.", ct));
    }

    private static async Task<string> SetupRouter(RouterInput input, CentralSettingsStore settings, CancellationToken ct)
    {
        string host = input.Address?.Trim() ?? "";
        if (!IntegrationSetup.IsPrivateIp(host) || input.WanMbps is < 1 or > 100_000)
            throw new ArgumentException("Укажите локальный IPv4 и скорость WAN от 1 до 100000 Мбит/с.");
        var cfg = settings.Value;
        string knownHosts = cfg.RouterKnownHosts;
        string? temp = null;
        bool keep = false;
        try
        {
            if (!string.IsNullOrWhiteSpace(input.HostKey))
            {
                var line = input.HostKey.Trim();
                var key = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (key.Length < 2 || line.Contains('\n') || line.Contains('\r') || !Regex.IsMatch(key[0], @"^(ssh-ed25519|ssh-rsa|ecdsa-sha2-nistp(256|384|521))$") ||
                    key[1].Length is < 30 or > 4096 || !Regex.IsMatch(key[1], @"^[A-Za-z0-9+/]+={0,2}$"))
                    throw new ArgumentException("Вставьте одну строку публичного ключа хоста OpenWrt, начиная с типа, например ssh-ed25519.");
                temp = Path.Combine(Path.GetDirectoryName(cfg.RouterKnownHosts)!, $"router-host-{Guid.NewGuid():N}");
                await File.WriteAllTextAsync(temp, $"{host} {key[0]} {key[1]}\n", ct);
                knownHosts = temp;
            }
            else if (host != cfg.RouterHost)
                throw new ArgumentException("Для нового адреса укажите доверенный публичный ключ хоста OpenWrt.");
            using var data = await CentralMonitor.ReadRouter(host, cfg.RouterKey, knownHosts, ct);
            _ = data.RootElement.GetProperty("uptime").GetDouble();
            var ports = data.RootElement.GetProperty("ports").EnumerateArray().Where(p => cfg.Ports.Contains(p.GetProperty("name").GetString())).ToArray();
            if (ports.Length != cfg.Ports.Length || ports.Select(p => p.GetProperty("name").GetString()).Distinct().Count() != ports.Length)
                throw new ArgumentException("Команда сбора должна отдавать порты: " + string.Join(", ", cfg.Ports));
            foreach (var port in ports)
            {
                _ = port.GetProperty("rx").GetDouble();
                _ = port.GetProperty("tx").GetDouble();
                _ = port.GetProperty("link").GetInt32();
                _ = port.GetProperty("speed_mbps").GetInt64();
            }
            if (input.Save)
            {
                settings.SaveRouter(host, input.WanMbps * 1_000_000, knownHosts);
                keep = true;
            }
            return input.Save ? $"OpenWrt подключён. Получены данные {ports.Length} портов." : $"Проверка успешна. Получены данные {ports.Length} портов.";
        }
        finally { if (!keep && temp is not null && File.Exists(temp)) File.Delete(temp); }
    }

    private static async Task<IResult> Run(Func<Task<string>> action, string fallback, CancellationToken ct)
    {
        try { return Results.Json(new { message = await action() }); }
        catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
        catch (Exception ex) when (!ct.IsCancellationRequested && ex is IOException or UnauthorizedAccessException or HttpRequestException or
            TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
        { return Results.BadRequest(new { error = fallback }); }
    }
}
