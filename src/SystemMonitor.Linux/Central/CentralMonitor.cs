using System.Diagnostics;
using System.Text.Json;
using SystemMonitor.Configuration;
using SystemMonitor.Monitoring;
using SystemMonitor.Models;
using SystemMonitor.Services;

namespace SystemMonitor.Central;

public sealed class CentralMonitor(TelegramSettings telegram, CentralSettingsStore settings, IncidentStore store, AppConfig config, TabRegistry tabs, NetworkHealthMonitor network, ProxmoxMonitor proxmox, MiningMonitor mining, BroadcastService broadcast) : BackgroundService
{
    private readonly object _gate = new();
    private List<RouterPort> _ports = [];
    private string? _routerError;
    private long? _routerAt;
    private Dictionary<string, (double Rx, double Tx)> _previous = [];
    private double _uptime;
    private string? _routerHost;
    private long _proxmoxTick;
    public object RouterStatus() { lock (_gate) return new { collected_at = _routerAt, error = _routerError, ports = _ports.ToList() }; }
    public bool TelegramConfigured => !string.IsNullOrEmpty(telegram.Value.Token);
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        long purgeAt = 0;
        while (!ct.IsCancellationRequested)
        {
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            try
            {
                store.ReconcileMonitoredTabs(config.Remotes.Select(r => r.Id).Concat(tabs.All().Select(t => t.Id)), now);
                if (settings.Value.Enabled)
                {
                    foreach (var tab in tabs.All())
                    {
                        if (tab.Kind == "infrastructure") continue;
                        var snapshot = tab.Bus.Latest;
                        var remote = config.Remotes.FirstOrDefault(r => r.Id == tab.Id);
                        string ip = remote is null ? "127.0.0.1" : new Uri(remote.Url).Host;
                        bool online = snapshot.Online && snapshot.Timestamp > now - 20;
                        store.Sample(tab.Id + ":offline", tab.Name, ip, "Сервер недоступен", "unavailable", online ? 0 : 1, .5, 0, 30, 10, now);
                        // An unavailable source must not clear existing temperature/load incidents.
                        var values = online ? MetricKeys.Values(snapshot) : new Dictionary<string, double?>();
                        void Metric(string key, string title, double threshold, int hold, double hysteresis)
                        {
                            values.TryGetValue(key, out var value);
                            store.Sample(tab.Id + ":" + key, tab.Name, ip, title, key, value, threshold, hysteresis, hold, 30, now);
                        }
                        Metric("cpu.temperature", $"Температура CPU выше {settings.Value.CpuTemperature} °C", settings.Value.CpuTemperature, 10, 3);
                        Metric("cpu.load", $"Загрузка CPU выше {settings.Value.CpuLoad}%", settings.Value.CpuLoad, 60, 5);
                        // Keep tracking previously observed GPU indices during an outage.
                        var gpuKeys = values.Keys.Where(k => k.StartsWith("gpu") && k.EndsWith(".temperature")).ToHashSet();
                        foreach (var incident in store.List(true).Where(i => i.Key.StartsWith(tab.Id + ":") && i.Metric.StartsWith("gpu"))) gpuKeys.Add(incident.Metric);
                        foreach (string key in gpuKeys) Metric(key, $"Температура GPU выше {settings.Value.GpuTemperature} °C", settings.Value.GpuTemperature, 10, 3);
                    }
                    await Task.WhenAll(SampleRouter(now, ct), network.PollAsync(now, ct), SampleProxmox(now, ct), mining.Poll(now, ct));
                }
                if (now >= purgeAt) { store.Purge(now, settings.Value.RetentionDays); purgeAt = now + 3600; }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex) { AppLog.Warn("central monitor: " + Redact(ex.Message)); }
            try { await Task.Delay(TimeSpan.FromSeconds(5), ct); } catch (OperationCanceledException) { break; }
        }
    }
    private async Task SampleProxmox(long now, CancellationToken ct)
    {
        if (proxmox.Address is not { } address || now < _proxmoxTick) return;
        _proxmoxTick = now + 15;
        await proxmox.Poll(now, ct);
        var tab = tabs.Infrastructure("infra-proxmox", "Proxmox · " + new Uri(address).Host, address);
        Publish(tab, await proxmox.Snapshot(now, ct));
    }

    private void PublishRouter(long now, bool online, IReadOnlyList<RouterPort> ports, CentralSettings cfg)
    {
        var tab = tabs.Infrastructure("infra-router", "OpenWrt · " + cfg.RouterHost, "http://" + cfg.RouterHost);
        Publish(tab, new SystemSnapshot
        {
            Source = "openwrt", Timestamp = now, Online = online,
            Network = ports.Select(p => new NetworkSnapshot
            {
                Id = p.Name, Name = p.Label + " · " + p.Name, Kind = "ethernet", Up = online ? p.Link : null,
                DownloadBytesSec = p.RxBps / 8, UploadBytesSec = p.TxBps / 8,
                UtilizationPct = p.RxPercent is double rx && p.TxPercent is double tx ? Math.Max(rx, tx) : null,
                LinkSpeedBps = p.Name == "wan" ? cfg.WanCapacityBps : p.SpeedBps
            }).ToList()
        });
    }

    private void Publish(TabContext tab, SystemSnapshot snapshot)
    {
        tab.Bus.Publish(snapshot, [], []);
        tab.History.AppendSnapshot(snapshot);
        broadcast.PublishToTab(tab.Id, snapshot);
    }

    internal static async Task<JsonDocument> ReadRouter(string host, string key, string knownHosts, CancellationToken ct)
    {
        var start = new ProcessStartInfo("ssh") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (string arg in new[] { "-i", key, "-o", "BatchMode=yes", "-o", "IdentitiesOnly=yes", "-o", "GlobalKnownHostsFile=/dev/null", "-o", "ClearAllForwardings=yes", "-o", "ConnectTimeout=4", "-o", "StrictHostKeyChecking=yes", "-o", "UserKnownHostsFile=" + knownHosts, "root@" + host }) start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new IOException("Не удалось запустить SSH роутера.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct); timeout.CancelAfter(TimeSpan.FromSeconds(8));
        var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var error = process.StandardError.ReadToEndAsync(timeout.Token);
        try { await process.WaitForExitAsync(timeout.Token); } catch { if (!process.HasExited) process.Kill(true); throw; }
        string json = await output;
        await error;
        if (process.ExitCode != 0) throw new IOException("Нет данных OpenWrt. Проверьте SSH-ключ хоста и команду сбора.");
        return JsonDocument.Parse(json);
    }

    private async Task SampleRouter(long now, CancellationToken ct)
    {
        var cfg = settings.Value;
        if (string.IsNullOrWhiteSpace(cfg.RouterHost)) return;
        if (_routerHost != cfg.RouterHost)
        {
            _routerHost = cfg.RouterHost;
            _previous.Clear();
            _uptime = 0;
        }
        try
        {
            using var doc = await ReadRouter(cfg.RouterHost, cfg.RouterKey, cfg.RouterKnownHosts, ct); double uptime = doc.RootElement.GetProperty("uptime").GetDouble();
            double elapsed = uptime - _uptime; var next = new Dictionary<string, (double Rx, double Tx)>(); var ports = new List<RouterPort>();
            foreach (var p in doc.RootElement.GetProperty("ports").EnumerateArray())
            {
                string name = p.GetProperty("name").GetString()!; if (!cfg.Ports.Contains(name)) continue;
                double rx = p.GetProperty("rx").GetDouble(), tx = p.GetProperty("tx").GetDouble(); bool link = p.GetProperty("link").GetInt32() == 1;
                long speed = p.GetProperty("speed_mbps").GetInt64() * 1_000_000; long capacity = name == "wan" ? cfg.WanCapacityBps : speed;
                bool seen = _previous.TryGetValue(name, out var old);
                double? rxRate = PortRate.BitsPerSecond(link, elapsed, rx, seen ? old.Rx : null);
                double? txRate = PortRate.BitsPerSecond(link, elapsed, tx, seen ? old.Tx : null);
                double? rxPercent = capacity > 0 ? rxRate / capacity * 100 : null, txPercent = capacity > 0 ? txRate / capacity * 100 : null;
                string label = name == "wan" ? "WAN" : $"LAN{Array.IndexOf(cfg.Ports, name) + 1}";
                ports.Add(new(name, label, link, speed, rxRate, txRate, rxPercent, txPercent)); next[name] = (rx, tx);
                foreach (var (direction, value) in new[] { ("rx", rxPercent), ("tx", txPercent) })
                    store.Sample($"router:{name}:{direction}", "OpenWrt · " + label, cfg.RouterHost, $"Нагрузка {label} {direction.ToUpperInvariant()} выше {cfg.NetworkLoad}%", "net." + name + "." + direction, value, cfg.NetworkLoad, 5, 30, 30, now);
            }
            if (ports.Count != 4) throw new IOException("Получены не все четыре физических порта.");
            _previous = next; _uptime = uptime; store.Ports(now, ports);
            store.Sample("router:offline", "OpenWrt", cfg.RouterHost, "Роутер недоступен", "unavailable", 0, .5, 0, 30, 10, now);
            lock (_gate) { _ports = ports; _routerError = null; _routerAt = now; }
            PublishRouter(now, true, ports, cfg);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _previous.Clear(); _uptime = 0;
            store.Sample("router:offline", "OpenWrt", cfg.RouterHost, "Роутер недоступен", "unavailable", 1, .5, 0, 30, 10, now);
            foreach (var name in cfg.Ports) foreach (var direction in new[] { "rx", "tx" })
                store.Sample($"router:{name}:{direction}", "OpenWrt", cfg.RouterHost, "Нет данных порта", "net." + name + "." + direction, null, cfg.NetworkLoad, 5, 30, 30, now);
            lock (_gate) { _routerError = Redact(ex.Message); _ports = cfg.Ports.Select((name, index) => new RouterPort(name, name == "wan" ? "WAN" : $"LAN{index + 1}", false, 0, null, null, null, null)).ToList(); }
            PublishRouter(now, false, _ports, cfg);
        }
    }
    private string Redact(string text) => string.IsNullOrEmpty(telegram.Value.Token) ? text : text.Replace(telegram.Value.Token, "[redacted]");
}
