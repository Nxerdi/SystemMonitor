using System.Diagnostics;
using System.Globalization;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Session;
using SystemMonitor.Configuration;

namespace SystemMonitor.Services;

public sealed record FpsProcessStat(
    int Pid,
    string ProcessName,
    double Fps,
    double FrametimeMs,
    double? Low1PctFps,
    double? Low01PctFps,
    int SampleCount,
    IReadOnlyList<FrameTimeSample> FrameTimes);

public sealed record FpsStatus(
    bool Supported,
    string? Error,
    IReadOnlyList<FpsProcessStat> Processes,
    long CollectedAt,
    int? GameProcessId = null);

/// <summary>
/// FPS/frametime по процессам через ETW (подход PresentMon: подписка на события
/// Microsoft-Windows-DXGI/D3D9, которые графическая подсистема Windows и так пишет),
/// БЕЗ инъекции в чужие процессы — инъекция сломала бы анти-читы (см. GameModeService).
///
/// Считает интервалы вызовов Present отдельно для каждой swap chain.
/// Это не полная реконструкция показанных дисплеем кадров PresentMon.
/// Текущий FPS использует окно 1с, lows — 30с; буферы ограничены.
///
/// ETW-сессия реального времени требует прав администратора: без них EnableProvider
/// падает с UnauthorizedAccessException. Приложение уже поднимает права при старте
/// (RequireElevation), так что в норме это не создаёт лишних UAC-запросов; без
/// прав сервис просто сообщает Supported=false, не роняя остальной сбор.
/// </summary>
public sealed class FpsService : BackgroundService
{
    private static readonly string SessionName = $"SM-Fps-{Environment.ProcessId}";
    private static readonly Guid DxgiProvider = new("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");
    private static readonly Guid D3d9Provider = new("783ACA0A-790E-4D7F-8451-AA850511C6B9");
    private static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(5);

    // системные процессы, которые тоже вызывают Present, но не то, что пользователь
    // хочет увидеть как «FPS игры» — сам композитор и вырожденный «никто не рисует»
    private static readonly HashSet<string> NoiseNames = new(StringComparer.OrdinalIgnoreCase)
    { "dwm", "Idle", "System", "csrss", "SystemMonitor" };

    private readonly object _gate = new();
    private readonly Dictionary<(int Pid, Guid Provider, ulong SwapChain), FpsWindow> _frames = new();
    private readonly AppConfig _config;
    private double _lastTraceMs;
    private long _lastTraceClock;
    private long _lastPruneClock;

    public FpsService(AppConfig config) => _config = config;
    private readonly Dictionary<int, DateTime> _lastSeen = new();
    private readonly Dictionary<int, string> _nameCache = new();

    private TraceEventSession? _session;
    private string? _error;
    private volatile bool _supported;

    public bool Supported => _supported;

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (!OperatingSystem.IsWindows())
        {
            _error = "windows-only";
            return;
        }

        await Task.Run(() => RunSession(ct), ct);
    }

    private void RunSession(CancellationToken ct)
    {
        try
        {
            StopStaleSessions();
            using var session = new TraceEventSession(SessionName) { StopOnDispose = true };
            _session = session;
            session.EnableProvider(DxgiProvider, TraceEventLevel.Verbose, ulong.MaxValue);
            session.EnableProvider(D3d9Provider, TraceEventLevel.Verbose, ulong.MaxValue);
            _supported = true;
            AppLog.Info("fps service: ETW-сессия поднята (DXGI + D3D9)");

            session.Source.Dynamic.All += OnEvent;
            using var cancellation = ct.Register(() => { try { session.Stop(); } catch { } });

            session.Source.Process(); // блокирует поток до Stop()/отмены
        }
        catch (Exception ex)
        {
            _supported = false;
            _error = ex is UnauthorizedAccessException
                ? "нужны права администратора"
                : $"{ex.GetType().Name}: {ex.Message}";
            AppLog.Warn($"fps service: ETW-сессия недоступна — {_error}");
        }
        finally
        {
            _supported = false;
            _session = null;
        }
    }

    /// Сессии «SM-Fps-{pid}» умерших процессов: при падении или kill ETW-сессия сама не останавливается
    /// и копит события до перезагрузки. Сессию живого процесса и собственную не трогаем.
    internal static IReadOnlyList<string> StaleSessionNames(IEnumerable<string?> activeNames, Func<int, bool> isProcessAlive)
    {
        const string prefix = "SM-Fps-";
        var result = new List<string>();
        foreach (var name in activeNames)
        {
            if (name is null || !name.StartsWith(prefix, StringComparison.Ordinal)) continue;
            if (!int.TryParse(name.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var pid)) continue;
            if (pid == Environment.ProcessId || isProcessAlive(pid)) continue;
            result.Add(name);
        }
        return result;
    }

    private static void StopStaleSessions()
    {
        try
        {
            var count = 0;
            foreach (var name in StaleSessionNames(TraceEventSession.GetActiveSessionNames(), IsProcessAlive))
            {
                try
                {
                    using var old = new TraceEventSession(name, TraceEventSessionOptions.Attach);
                    old.Stop();
                    count++;
                }
                catch { /* best effort */ }
            }
            if (count > 0)
                AppLog.Info($"fps service: stopped {count} stale ETW session(s) of dead processes");
        }
        catch (Exception ex)
        {
            AppLog.Warn($"fps service: cannot clean stale ETW sessions: {ex.Message}");
        }
    }

    /// Не уверены — считаем живым: чужую работающую сессию останавливать нельзя.
    private static bool IsProcessAlive(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            return !p.HasExited;
        }
        catch (ArgumentException) { return false; }
        catch { return true; }
    }

    private void OnEvent(TraceEvent e)
    {
        // Only runtime Present starts, not similarly named diagnostics or stops.
        if (e.Opcode != TraceEventOpcode.Start ||
            (e.EventName != "Present/Start" && e.EventName != "PresentMultiplaneOverlay/Start")) return;
        ulong chain;
        try
        {
            if (e.ProviderGuid == DxgiProvider && (Convert.ToUInt32(e.PayloadByName("Flags")) & 1) != 0) return;
            chain = Convert.ToUInt64(e.PayloadByName(e.ProviderGuid == DxgiProvider ? "pIDXGISwapChain" : "pSwapchain"));
        }
        catch { return; }
        var key = (e.ProcessID, e.ProviderGuid, chain);
        var now = DateTime.UtcNow;
        lock (_gate)
        {
            if (!_frames.TryGetValue(key, out var window))
                _frames[key] = window = new FpsWindow();
            window.Add(e.TimeStampRelativeMSec);
            if (e.TimeStampRelativeMSec >= _lastTraceMs)
            {
                _lastTraceMs = e.TimeStampRelativeMSec;
                _lastTraceClock = Stopwatch.GetTimestamp();
            }
            _lastSeen[e.ProcessID] = now;
            if (Stopwatch.GetElapsedTime(_lastPruneClock) >= StaleAfter)
            {
                _lastPruneClock = Stopwatch.GetTimestamp();
                PruneStale();
            }
        }
    }

    /// <summary>Текущий снимок: до <paramref name="top"/> процессов с активными кадрами, по убыванию сэмплов.</summary>
    public FpsStatus GetSnapshot(int top = 8)
    {
        if (!_supported)
            return new FpsStatus(false, _error, Array.Empty<FpsProcessStat>(), DateTimeOffset.UtcNow.ToUnixTimeSeconds());

        // Копия сырых меток — под локом, но быстро (просто копия массива на каждую
        // swap chain). Сортировку/усреднение считаем уже вне лока: иначе ETW-поток
        // (десятки-сотни Present/с во время реальной игры) блокируется на всё время
        // агрегации по ВСЕМ swap chain разом, а не на одну короткую копию — именно
        // это подвешивало приложение при открытой плитке FPS во время игры.
        (int Pid, string Name, double[] Stamps, double Last)[] raw;
        double now;
        lock (_gate)
        {
            PruneStale();
            now = _lastTraceMs + Stopwatch.GetElapsedTime(_lastTraceClock).TotalMilliseconds;
            raw = _frames.Select(kv =>
            {
                var (stamps, last) = kv.Value.RawSnapshot();
                return (kv.Key.Pid, ProcessNameOf(kv.Key.Pid), stamps, last);
            }).ToArray();
        }

        var byPid = new Dictionary<int, FpsProcessStat>();
        foreach (var (pid, name, stamps, last) in raw)
        {
            var stat = FpsWindow.Compute(stamps, pid, name, now, last);
            if (stat == null) continue;
            if (!byPid.TryGetValue(pid, out var existing) || stat.SampleCount > existing.SampleCount)
                byPid[pid] = stat;
        }

        var games = _config.GameMode.Processes.Select(GameModeService.Normalize).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var processes = byPid.Values
            .Where(p => !NoiseNames.Contains(p.ProcessName))
            .OrderByDescending(p => games.Contains(p.ProcessName)).ThenByDescending(p => p.SampleCount)
            .Take(top)
            .ToList();

        return new FpsStatus(true, null, processes, DateTimeOffset.UtcNow.ToUnixTimeSeconds(), processes.FirstOrDefault(p => games.Contains(p.ProcessName))?.Pid);
    }

    /// <summary>Убирает буферы процессов, от которых давно не было кадров (закрылись/свернулись).</summary>
    private void PruneStale()
    {
        var traceNow = _lastTraceMs + Stopwatch.GetElapsedTime(_lastTraceClock).TotalMilliseconds;
        foreach (var key in _frames.Where(p => traceNow - p.Value.Last > 30_000).Select(p => p.Key).ToArray())
            _frames.Remove(key);
        var cutoff = DateTime.UtcNow - StaleAfter;
        var deadPids = _lastSeen.Where(kv => kv.Value < cutoff).Select(kv => kv.Key).ToList();
        if (deadPids.Count == 0) return;
        foreach (var pid in deadPids)
        {
            _lastSeen.Remove(pid);
            _nameCache.Remove(pid);
        }
        var deadKeys = _frames.Keys.Where(k => deadPids.Contains(k.Pid)).ToList();
        foreach (var k in deadKeys) _frames.Remove(k);
    }

    private string ProcessNameOf(int pid)
    {
        if (_nameCache.TryGetValue(pid, out var n)) return n;
        try { using var p = Process.GetProcessById(pid); n = p.ProcessName; }
        catch { n = $"pid {pid}"; }
        _nameCache[pid] = n;
        return n;
    }

    public override void Dispose()
    {
        try { _session?.Stop(); } catch { }
        base.Dispose();
    }
}
