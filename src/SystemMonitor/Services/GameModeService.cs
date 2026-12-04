using System.Diagnostics;
using SystemMonitor.Configuration;

namespace SystemMonitor.Services;

/// <summary>
/// Следит за запуском игр и на это время убирает из сборщика источник,
/// которому нужен кольцевой драйвер. Причина в анти-читах: Dota 2 (VAC),
/// EAC и BattlEye отказываются стартовать, когда рядом работает монитор,
/// читающий MSR через драйвер (та же беда у RivaTuner/HWiNFO).
/// Нативный слой драйвера не требует и продолжает работать.
/// </summary>
public sealed class GameModeService : BackgroundService
{
    private readonly AppConfig _config;
    private readonly CollectorService? _collector;
    private readonly Func<IEnumerable<string>> _runningProcesses;
    private readonly object _gate = new();

    private bool _manual;
    private string? _trigger;
    private string? _detectedGame;

    /// Запущенная игра независимо от включения защиты датчиков и ручного режима.
    public string? DetectedGame { get { lock (_gate) return _detectedGame; } }

    public GameModeService(AppConfig config, CollectorService collector)
        : this(config, collector, null) { }

    public GameModeService(AppConfig config, CollectorService? collector,
                           Func<IEnumerable<string>>? runningProcesses)
    {
        _config = config;
        _collector = collector;
        _runningProcesses = runningProcesses ?? RunningProcessNames;
    }

    /// Состояние изменилось — Program рассылает его клиентам по WebSocket.
    public event Action? Changed;

    /// Режим включён (автоматически по игре или вручную).
    public bool Active { get; private set; }

    /// Что его включило: имя процесса игры или "manual".
    public string? Trigger { get { lock (_gate) return _trigger; } }

    public bool ManualOverride { get { lock (_gate) return _manual; } }

    /// <summary>Ручное включение/выключение. Автоматика продолжает работать поверх.</summary>
    public void SetManual(bool on)
    {
        lock (_gate) _manual = on;
        Reevaluate();
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await Task.Yield();
        AppLog.Info($"game mode watcher: enabled={_config.GameMode.Enabled}, action={_config.GameMode.Action}, " +
                    $"processes=[{string.Join(", ", _config.GameMode.Processes)}]");

        while (!ct.IsCancellationRequested)
        {
            try { Reevaluate(); }
            catch (Exception ex) { AppLog.Error("game mode check failed", ex); }

            var delay = TimeSpan.FromSeconds(Math.Clamp(_config.GameMode.PollSeconds, 1, 60));
            try { await Task.Delay(delay, ct); }
            catch (OperationCanceledException) { break; }
        }
    }

    /// <summary>Пересчитывает состояние режима и применяет его к сборщику.</summary>
    public void Reevaluate()
    {
        bool active;
        bool modeChanged;
        string? trigger;

        lock (_gate)
        {
            var game = DetectGame();
            trigger = _manual ? "manual" : _config.GameMode.Enabled ? game : null;
            active = _manual || (_config.GameMode.Enabled && game != null);

            modeChanged = active != Active || trigger != _trigger;
            if (!modeChanged && game == _detectedGame) return;
            var was = Active;
            Active = active;
            _trigger = trigger;
            _detectedGame = game;

            if (active != was)
                AppLog.Info(active
                    ? $"game mode ON (источник: {trigger}), действие: {GameModeAction.Normalize(_config.GameMode.Action)}"
                    : "game mode OFF, возвращаем полный источник");
        }

        if (modeChanged) Apply(active);
        try { Changed?.Invoke(); } catch (Exception ex) { AppLog.Debug($"game mode notify failed: {ex.Message}"); }
    }

    private void Apply(bool active)
    {
        if (_collector == null) return;
        switch (GameModeAction.Normalize(_config.GameMode.Action))
        {
            case GameModeAction.Pause:
                _collector.SetDriverSuspended(false);
                _collector.SetPaused(active);
                break;
            case GameModeAction.Off:
                _collector.SetPaused(false);
                _collector.SetDriverSuspended(false);
                break;
            default:
                _collector.SetPaused(false);
                _collector.SetDriverSuspended(active);
                break;
        }
    }

    /// Имя запущенной игры из списка либо null.
    private string? DetectGame()
    {
        var wanted = _config.GameMode.Processes
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => Normalize(p))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (wanted.Count == 0) return null;

        foreach (var name in _runningProcesses())
        {
            var n = Normalize(name);
            if (wanted.Contains(n)) return n;
        }
        return null;
    }

    internal static string Normalize(string processName)
    {
        var n = processName.Trim();
        if (n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) n = n[..^4];
        return n;
    }

    private static IEnumerable<string> RunningProcessNames()
    {
        var names = new List<string>(256);
        try
        {
            foreach (var p in Process.GetProcesses())
            {
                // процесс мог завершиться между перечислением и чтением имени
                try { names.Add(p.ProcessName); }
                catch { /* уже нет */ }
                finally { p.Dispose(); }
            }
        }
        catch (Exception ex)
        {
            AppLog.Debug($"cannot enumerate processes: {ex.Message}");
        }
        return names;
    }
}
