using System.Net.Sockets;
using System.Text.Json;
using SystemMonitor.Api;

namespace SystemMonitor.Central;

public sealed class NetworkHealthMonitor(CentralSettingsStore settings, IncidentStore store)
{
    private readonly object _gate = new();
    private long _nextVpn, _lastArp;
    private VpnHealth _vpn = new(null, null, null);
    private LanHealth _lan = new(null, "", 0, [], "Ожидается первый ARP-опрос");
    public object Status() { lock (_gate) return new { vpn = _vpn, lan = _lan }; }

    public async Task PollAsync(long now, CancellationToken ct)
    {
        var cfg = settings.Value;
        if (cfg.VpnEnabled && now >= _nextVpn)
        {
            _nextVpn = now + 15;
            bool online = await CanConnect(cfg.VpnHost, cfg.VpnPort, ct);
            store.Sample("vpn:unavailable", $"{cfg.VpnHost}:{cfg.VpnPort}", cfg.VpnHost, $"Нет связи с VPN: {cfg.VpnHost}:{cfg.VpnPort}", "vpn.unavailable", online ? 0 : 1, .5, 0, 30, 10, now);
            if (!online) store.Remind("vpn:unavailable", 300, now);
            lock (_gate) _vpn = new(online, now, online ? null : $"Не удалось установить TCP-соединение с {cfg.VpnHost}:{cfg.VpnPort}");
        }
        if (cfg.DuplicateIpEnabled) SampleLan(now);
    }

    public static async Task<bool> CanConnect(string host, int port, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct); timeout.CancelAfter(TimeSpan.FromSeconds(4));
        try { using var client = new TcpClient(); await client.ConnectAsync(host, port, timeout.Token); return true; }
        catch (Exception ex) when (!ct.IsCancellationRequested && ex is SocketException or OperationCanceledException or ArgumentException) { return false; }
    }

    private void SampleLan(long now)
    {
        var cfg = settings.Value;
        try
        {
            var report = JsonSerializer.Deserialize<ArpScan>(File.ReadAllText(cfg.ArpSnapshotPath), JsonOpts.Default)
                ?? throw new InvalidDataException("Пустой результат ARP");
            if (report.Error is not null || report.CollectedAt < now - 90 || report.CollectedAt > now + 10)
                throw new InvalidDataException(report.Error ?? "Данные ARP устарели");
            var conflicts = IpConflictDetector.Detect(report.Replies.Select(r => (r.Ip, r.Mac)));
            lock (_gate) _lan = new(report.CollectedAt, report.Cidr, report.Replies.Select(r => r.Ip).Distinct().Count(), conflicts, null);
            if (report.CollectedAt == _lastArp) return;
            _lastArp = report.CollectedAt;
            var addresses = conflicts.Select(c => c.Ip).ToHashSet();
            foreach (var active in store.List(true).Where(i => i.Metric == "ip.duplicate")) addresses.Add(active.Ip);
            foreach (string ip in addresses)
            {
                var conflict = conflicts.FirstOrDefault(c => c.Ip == ip);
                string title = $"Дублирование IP {ip}" + (conflict is null ? "" : " · MAC: " + string.Join(", ", conflict.Macs));
                store.Sample("ip:" + ip, "Локальная сеть", ip, title, "ip.duplicate", conflict is null ? 0 : 1, .5, 0, 0, 30, report.CollectedAt);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or NullReferenceException)
        {
            lock (_gate) _lan = _lan with { Error = "Нет актуальных результатов ARP-опроса. Конфликты IP не проверяются." };
            foreach (var active in store.List(true).Where(i => i.Metric == "ip.duplicate"))
                store.Sample(active.Key, active.Host, active.Ip, active.Title, active.Metric, null, .5, 0, 0, 30, now);
        }
    }
    public sealed record VpnHealth(bool? Reachable, long? CheckedAt, string? Error);
    public sealed record LanHealth(long? CollectedAt, string Cidr, int HostsChecked, List<IpConflict> Conflicts, string? Error);
}
