using System.Text.Json;
using SystemMonitor.Hardware;
using SystemMonitor.Hardware.Native;
using SystemMonitor.Hardware.Native.Pawn;
using SystemMonitor.Services;

namespace SystemMonitor.Server;

/// <summary>Последний снятый снимок: JSON дерева уже сериализован, запросам остаётся только отдать байты.</summary>
public sealed record SensorSnapshot(
    byte[] TreeJson, long CollectedAt, long Seq, string SourceKind, IReadOnlyList<SmModuleInfo> Modules,
    IReadOnlyList<HardwareDto>? Disks = null);

public sealed class SnapshotStore
{
    private volatile SensorSnapshot? _latest;
    public SensorSnapshot? Latest => _latest;
    public void Publish(SensorSnapshot snapshot) => _latest = snapshot;
}

/// <summary>Создаёт источник датчиков по настройке сервера. Игрового режима здесь нет: сервер всегда читает железо.</summary>
public static class SourceFactory
{
    public static IHardwareSource Create(ServerConfig cfg)
    {
        switch ((cfg.Source ?? "pawn").Trim().ToLowerInvariant())
        {
            case "mock":
                return new MockHardwareSource();
            case "native":
                return new WindowsNativeSource();
            default:
                var pawn = PawnHardwareSource.CreateDefault(cfg.DisabledModules);
                var opened = pawn.Open();
                AppLog.Info($"источник pawn: модули {(opened.Count == 0 ? "не найдены" : string.Join(", ", opened))}");
                return new CompositeSource(pawn, new WindowsNativeSource());
        }
    }
}

/// <summary>Раз в интервал опрашивает железо и публикует дерево датчиков.</summary>
public sealed class SensorCollector : BackgroundService
{
    private readonly ServerConfig _config;
    private readonly SnapshotStore _store;
    private readonly Func<ServerConfig, IHardwareSource> _create;
    private long _seq;

    public SensorCollector(ServerConfig config, SnapshotStore store, Func<ServerConfig, IHardwareSource>? create = null)
    {
        _config = config;
        _store = store;
        _create = create ?? SourceFactory.Create;
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await Task.Yield();
        IHardwareSource source;
        try { source = _create(_config); }
        catch (Exception ex)
        {
            AppLog.Error("не удалось создать источник датчиков", ex);
            return;
        }

        using (source)
        {
            AppLog.Info($"сборщик запущен: источник {source.Kind}, интервал {_config.EffectiveIntervalMs} мс");
            while (!ct.IsCancellationRequested)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                try { Tick(source); }
                catch (Exception ex) { AppLog.Error("сбой опроса датчиков", ex); }

                var wait = _config.EffectiveIntervalMs - (int)sw.ElapsedMilliseconds;
                try { await Task.Delay(Math.Max(wait, 1), ct); }
                catch (OperationCanceledException) { break; }
            }
        }
        AppLog.Info("сборщик остановлен");
    }

    /// <summary>Один опрос. Вынесен отдельно, чтобы тесты могли делать его без таймера.</summary>
    internal void Tick(IHardwareSource source)
    {
        source.Update();
        var tree = source.EnumerateTree();
        var collectedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var seq = Interlocked.Increment(ref _seq);

        var envelope = new SmTreeEnvelope
        {
            Machine = _config.EffectiveName,
            CollectedAt = collectedAt,
            Seq = seq,
            Hardware = tree.ToList()
        };
        var json = JsonSerializer.SerializeToUtf8Bytes(envelope, SmProtocol.Json);
        _store.Publish(new SensorSnapshot(json, collectedAt, seq, source.Kind, ModulesOf(source), tree.Where(h => h.Type == "storage").ToArray()));
    }

    private static IReadOnlyList<SmModuleInfo> ModulesOf(IHardwareSource source)
    {
        var pawn = (source as CompositeSource)?.Primary as PawnHardwareSource ?? source as PawnHardwareSource;
        if (pawn == null) return Array.Empty<SmModuleInfo>();
        return pawn.Modules().Select(m => new SmModuleInfo
        {
            Id = m.Id,
            Status = StatusName(m.Status),
            Detail = m.Detail,
            Sensors = m.Sensors
        }).ToList();
    }

    internal static string StatusName(PawnModuleStatus s) => s switch
    {
        PawnModuleStatus.Active => "active",
        PawnModuleStatus.NotApplicable => "not_applicable",
        PawnModuleStatus.DisabledByUser => "disabled",
        PawnModuleStatus.Failed => "failed",
        _ => "pending",
    };
}
