using SystemMonitor.Configuration;
using SystemMonitor.Hardware;
using SystemMonitor.Monitoring;
using SystemMonitor.Models;

namespace SystemMonitor.Services;

public sealed class CollectorService : BackgroundService
{
    private readonly AppConfig _config;
    private readonly TabContext _tab;
    private readonly BroadcastService _broadcast;
    private readonly bool _elevated;
    private readonly SourceResolverHolder _holder;
    private readonly AlertService _alerts;
    /// Источник пересоздаётся на лету (игровой режим) — тик и пересоздание не должны пересечься.
    private readonly object _sourceGate = new();

    public const int MinIntervalMs = 250;
    public const int MaxIntervalMs = 10_000;

    public IHardwareSource? Source { get; private set; }
    public string SourceKind => Source?.Kind ?? "pending";

    /// true — источник с кольцевым драйвером выгружен (игровой режим).
    public bool DriverSuspended { get; private set; }

    /// true — сбор данных приостановлен целиком.
    public bool Paused { get; private set; }

    public CollectorService(AppConfig config, TabContext tab, BroadcastService broadcast, RuntimeInfo runtime,
                            SourceResolverHolder holder, AlertService alerts)
    {
        _config = config;
        _tab = tab;
        _broadcast = broadcast;
        _elevated = runtime.Elevated;
        _holder = holder;
        _alerts = alerts;
    }

    /// <summary>Выгружает/возвращает источник, которому нужен кольцевой драйвер.</summary>
    public void SetDriverSuspended(bool suspended)
    {
        lock (_sourceGate)
        {
            if (DriverSuspended == suspended) return;
            DriverSuspended = suspended;
            RebuildSourceLocked();
        }
    }

    /// true — идёт пересоздание источника по просьбе настроек (поднятие LHM занимает десятки секунд).
    public volatile bool Reloading;

    /// <summary>
    /// Пересоздаёт источник по текущему конфигу (смена источника/набора модулей в настройках) в фоне:
    /// HTTP-запрос не должен ждать, пока поднимется драйвер. Идущая перезагрузка повторно не запускается.
    /// </summary>
    public void ReloadSourceAsync()
    {
        if (Reloading) return;
        Reloading = true;
        _ = Task.Run(() =>
        {
            try { lock (_sourceGate) RebuildSourceLocked(); }
            catch (Exception ex) { AppLog.Error("source reload failed", ex); }
            finally { Reloading = false; }
        });
    }

    /// <summary>Полная пауза сбора: тики пропускаются, источник закрыт.</summary>
    public void SetPaused(bool paused)
    {
        lock (_sourceGate)
        {
            if (Paused == paused) return;
            Paused = paused;
            if (paused)
            {
                DisposeSourceLocked();
                AppLog.Info("collector paused");
            }
            else
            {
                RebuildSourceLocked();
                AppLog.Info("collector resumed");
            }
        }
    }

    private void RebuildSourceLocked()
    {
        DisposeSourceLocked();
        if (Paused) return;
        try
        {
            Source = SourceResolver.Create(_config, _elevated, allowKernelDriver: !DriverSuspended);
            _holder.LocalSource = Source;
            AppLog.Info($"collector source is now '{Source.Kind}' (driver_suspended={DriverSuspended})");
        }
        catch (Exception ex)
        {
            AppLog.Error("failed to rebuild hardware source", ex);
        }
    }

    private void DisposeSourceLocked()
    {
        try { Source?.Dispose(); }
        catch (Exception ex) { AppLog.Error("failed to dispose hardware source", ex); }
        Source = null;
        _holder.LocalSource = null;
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await Task.Yield();

        lock (_sourceGate)
        {
            try
            {
                Source = SourceResolver.Create(_config, _elevated, allowKernelDriver: !DriverSuspended);
                _holder.LocalSource = Source;
            }
            catch (Exception ex)
            {
                AppLog.Error("failed to create hardware source", ex);
                return;
            }
        }

        var builder = new SnapshotBuilder(local: true);
        // интервал читается на каждом круге: настройки меняют его без перезапуска
        TimeSpan Interval() => TimeSpan.FromMilliseconds(Math.Clamp(_config.Collector.RefreshIntervalMs, MinIntervalMs, MaxIntervalMs));
        AppLog.Info($"collector started: tab='{_tab.Id}' source={SourceKind}, interval={Interval().TotalMilliseconds:0}ms");

        while (!ct.IsCancellationRequested)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                Tick(builder);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                AppLog.Error("collector iteration failed", ex);
            }

            var remaining = (int)(Interval().TotalMilliseconds - sw.ElapsedMilliseconds);
            try
            {
                if (remaining > 0) await Task.Delay(remaining, ct); else await Task.Delay(1, ct);
            }
            catch (OperationCanceledException) { break; }
        }

        AppLog.Info("collector stopped");
    }

    private void Tick(SnapshotBuilder builder)
    {
        SystemSnapshot snap;
        IReadOnlyList<HardwareDto> tree;
        List<FlatSensor> flat;

        lock (_sourceGate)
        {
            if (Paused || Source == null) return;
            Source.Update();
            tree = Source.EnumerateTree();
            flat = TreeScanner.Scan(tree);
            snap = builder.Build(tree, Source.Kind, _elevated, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        }

        _tab.Bus.Publish(snap, tree, flat);
        _tab.History.AppendSnapshot(snap);
        _alerts.Evaluate(_tab.Id, _tab.Name, snap);
        _broadcast.PublishToTab(_tab.Id, snap);
    }

    public override void Dispose()
    {
        lock (_sourceGate) DisposeSourceLocked();
        base.Dispose();
    }
}

/// Lets other services reach the local source (e.g. for /api/tabs status).
public sealed class SourceResolverHolder
{
    public IHardwareSource? LocalSource { get; set; }
}
