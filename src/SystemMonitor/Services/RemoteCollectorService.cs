using SystemMonitor.Configuration;
using SystemMonitor.Hardware;
using SystemMonitor.Monitoring;
using SystemMonitor.Models;

namespace SystemMonitor.Services;

/// Опрашивает один удалённый источник (SM-server или сторонний LibreHardwareMonitor Web Server) в своей вкладке.
public sealed class RemoteCollectorService : BackgroundService
{
    private readonly TabContext _tab;
    private readonly BroadcastService _broadcast;
    private readonly IRemoteSource _source;
    private readonly AlertService? _alerts;

    public RemoteCollectorService(TabContext tab, BroadcastService broadcast, RemoteConfig remote, AlertService? alerts = null)
    {
        _tab = tab;
        _broadcast = broadcast;
        _source = RemoteKinds.Normalize(remote.Kind) == RemoteKinds.Sm
            ? new RemoteSmSource(remote.Name, remote.Url, remote.Token)
            : new RemoteLhmSource(remote.Name, remote.Url);
        _alerts = alerts;
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await Task.Yield();
        var builder = new SnapshotBuilder();
        var interval = TimeSpan.FromSeconds(1);
        AppLog.Info($"remote collector started: tab='{_tab.Id}'");

        while (!ct.IsCancellationRequested)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                await _source.UpdateAsync(ct);
                var tree = _source.EnumerateTree();
                var flat = TreeScanner.Scan(tree);
                var snap = builder.Build(tree, "remote", false, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                snap.Source = "remote";
                snap.Online = _source.Online;
                _tab.Bus.Publish(snap, tree, flat);
                _tab.History.AppendSnapshot(snap);
                // молчащий источник не должен взводить тревоги: значения там пустые
                if (snap.Online) _alerts?.Evaluate(_tab.Id, _tab.Name, snap);
                _broadcast.PublishToTab(_tab.Id, snap);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                AppLog.Error($"remote collector '{_tab.Id}' iteration failed", ex);
            }

            // после отказа в доступе или блокировки сервер просит подождать — повторять раз в секунду значит самим держать блокировку
            var wait = _source.Online ? interval : (_source.RetryAfter ?? interval);
            var remaining = (int)(wait.TotalMilliseconds - sw.ElapsedMilliseconds);
            try
            {
                if (remaining > 0) await Task.Delay(remaining, ct); else await Task.Delay(1, ct);
            }
            catch (OperationCanceledException) { break; }
        }
    }

    public override void Dispose()
    {
        _source.Dispose();
        base.Dispose();
    }
}
