using System.Net;
using System.Text.Json;
using SystemMonitor.Api;
using SystemMonitor.Models;
using SystemMonitor.Services;

namespace SystemMonitor.Central;

public sealed class MiningMonitor : IDisposable
{
    public sealed record Source(string Id, string Name, string Tab, string Host, int Port = 21550, string Adapter = "srbminer", Dictionary<string, string>? GpuMap = null, bool AllowIdle = false);
    public sealed record Worker(string MinerId, double? Hashrate, double? Accepted, double? Rejected, double? Errors, double? Average = null);
    public sealed record Algorithm(string Name, double? Hashrate, double? Average, double? Accepted, double? Rejected, double? Stale, Worker[] Workers);
    public sealed record Stats(double? Uptime, Algorithm[] Algorithms);
    public sealed record Reading(string Id, string Name, string Tab, string Host, bool Online, long CheckedAt, Stats? Stats, GpuSnapshot[] Gpus, Dictionary<string, string>? GpuMap);
    public sealed record PearlYield(double PrlPerThDay, long CheckedAt);
    private readonly Source[] _sources;
    private readonly TabRegistry _tabs;
    private readonly IncidentStore _store;
    private readonly HttpClient _http = new(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
        { Timeout = TimeSpan.FromSeconds(3), MaxResponseContentBufferSize = 256_000 };
    private readonly Dictionary<(string, string), Algorithm> _previous = new();
    private volatile Reading[] _latest = [];
    private long _next;
    private long _nextYield;
    private volatile PearlYield? _pearlYield;
    public IReadOnlyList<Reading> Status => _latest;
    public bool Configured => _sources.Length > 0;
    public PearlYield? Yield => _pearlYield is { } rate && DateTimeOffset.UtcNow.ToUnixTimeSeconds() - rate.CheckedAt < 3600 ? rate : null;
    public string? ConfigurationError { get; }

    public MiningMonitor(TabRegistry tabs, IncidentStore store)
    {
        _tabs = tabs; _store = store;
        var file = Environment.GetEnvironmentVariable("SM_MINING_CONFIG") ?? "/etc/systemmonitor/mining.json";
        try
        {
            var sources = File.Exists(file) ? JsonSerializer.Deserialize<Source[]>(File.ReadAllText(file), JsonOpts.Default) ?? [] : [];
            if (sources.Length > 32 || sources.Any(source => source is null ||
            string.IsNullOrWhiteSpace(source.Id) || source.Id.Length > 64 || string.IsNullOrWhiteSpace(source.Tab) ||
            source.Port is < 1 or > 65535 || source.Adapter != "srbminer" ||
            !IPAddress.TryParse(source.Host, out var address) || address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) ||
                sources.Select(source => source.Id).Distinct().Count() != sources.Length)
                throw new InvalidDataException();
            _sources = sources;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
        {
            _sources = [];
            ConfigurationError = "Проверьте адреса, адаптеры и уникальность ID в mining.json.";
        }
    }

    public async Task Poll(long now, CancellationToken ct)
    {
        if (now < _next || !Configured) return;
        _next = now + 15;
        var readings = await Task.WhenAll(_sources.Select(async source =>
        {
            Stats? stats = null;
            try
            {
                var payload = await _http.GetByteArrayAsync(new UriBuilder("http", source.Host, source.Port).Uri, ct);
                using var document = JsonDocument.Parse(payload);
                stats = SrbMiner(document.RootElement);
            }
            catch (Exception error) when (!ct.IsCancellationRequested && error is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException) { }
            var tab = _tabs.Resolve(source.Tab);
            if (stats is not null && tab is not null)
            {
                stats = stats with { Algorithms = stats.Algorithms.Select(algorithm => algorithm with {
                    Workers = algorithm.Workers.Select(worker =>
                    {
                        string key = HistoryKey(source.Id, algorithm.Name) + "." + worker.MinerId;
                        tab.History.Append(key, now, worker.Hashrate);
                        var data = tab.History.SnapshotWindow([key]).GetValueOrDefault(key) ?? [];
                        var values = data.Where(point => point.Ts >= now - 900 && point.Value.HasValue).Select(point => point.Value).ToArray();
                        return worker with { Average = values.Length < 2 ? null : values.Average() };
                    }).ToArray()
                }).ToArray() };
            }
            var snapshot = tab?.Bus.Latest;
            var gpus = snapshot is { Online: true } && snapshot.Timestamp >= now - 20 ? snapshot.Gpus.ToArray() : [];
            if (source.GpuMap is { Count: > 0 }) gpus = gpus.Where(gpu => source.GpuMap.ContainsValue(gpu.Id)).ToArray();
            return new Reading(source.Id, source.Name, source.Tab, source.Host, stats is not null, now, stats, gpus, source.GpuMap);
        }));
        _latest = readings;
        if (now >= _nextYield && readings.Any(r => r.Stats?.Algorithms.Any(a => a.Name == "pearlhash") == true))
            await UpdateYield(now, ct);
        foreach (var (reading, source) in readings.Zip(_sources))
        {
            void Sample(string key, string title, double? value, double threshold, int hold = 30) =>
                _store.Sample("miner:" + source.Id + ":" + key, source.Name, source.Host, title, "mining." + key,
                    value, threshold, 0, hold, 30, now);
            Sample("offline", "Нет ответа от API майнера", reading.Online || source.AllowIdle ? 0 : 1, .5);
            var live = reading.Stats?.Algorithms.ToDictionary(a => a.Name) ?? [];
            double? idle = reading.Stats is null ? null : live.Count == 0 ? 1 :
                live.Values.Any(algorithm => algorithm.Hashrate > 0) ? 0 :
                live.Values.All(algorithm => algorithm.Hashrate.HasValue) ? 1 : null;
            Sample("idle", "Майнер не выдаёт хешрейт", source.AllowIdle ? 0 : idle, .5, 45);
            var algorithms = live.Keys.Concat(_previous.Keys.Where(k => k.Item1 == source.Id).Select(k => k.Item2)).Distinct().ToArray();
            foreach (string name in algorithms)
            {
                live.TryGetValue(name, out var algorithm);
                _previous.TryGetValue((source.Id, name), out var previous);
                var history = _tabs.Resolve(source.Tab)?.History;
                history?.Append(HistoryKey(source.Id, name), now, algorithm?.Hashrate);
                double? low = algorithm?.Hashrate is double rate ? (rate <= 0 || algorithm.Average is > 0 && rate < algorithm.Average * .7 ? 1 : 0) : null;
                Sample(name + ".low", "Падение хешрейта · " + name, low, .5, 45);
                double? errors = algorithm?.Workers is { Length: > 0 } current && previous?.Workers is { Length: > 0 } before &&
                    current.All(w => w.Errors.HasValue) && before.All(w => w.Errors.HasValue)
                    ? Delta(current.Sum(w => w.Errors), before.Sum(w => w.Errors)) : null;
                double? rejected = Delta(algorithm?.Rejected, previous?.Rejected), accepted = Delta(algorithm?.Accepted, previous?.Accepted);
                Sample(name + ".errors", "Ошибки вычислений майнера · " + name, errors is null ? null : errors > 0 ? 1 : 0, .5, 0);
                double? rejectedPct = rejected + accepted > 0 ? rejected / (rejected + accepted) * 100 : rejected.HasValue && accepted.HasValue ? 0 : null;
                Sample(name + ".rejected", "Доля отклонённых шар выше 10% · " + name, rejectedPct, 10, 0);
                if (algorithm is not null) _previous[(source.Id, name)] = algorithm;
            }
        }
    }

    private async Task UpdateYield(long now, CancellationToken ct)
    {
        _nextYield = now + 60;
        try
        {
            var body = await _http.GetByteArrayAsync("https://pool.kryptex.com/api/v1/daily-revenue/prl?hashrate=1000000000000", ct);
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind != JsonValueKind.Number ||
                !document.RootElement.TryGetDouble(out double value) || !double.IsFinite(value) || value <= 0) return;
            _pearlYield = new(value, now);
            _nextYield = now + 300;
        }
        catch (Exception error) when (!ct.IsCancellationRequested && error is HttpRequestException or TaskCanceledException or JsonException) { }
    }

    private static double? Delta(double? newer, double? older) => newer >= older ? newer - older : null;
    private static string HistoryKey(string source, string algorithm) => "mining." + source + "." + algorithm;
    public object History(string id, string algorithm)
    {
        var source = _sources.SingleOrDefault(source => source.Id == id);
        string key = HistoryKey(id, algorithm);
        return source is null ? Array.Empty<object>() : _tabs.Resolve(source.Tab)?.History.SnapshotWindow([key]).GetValueOrDefault(key) ?? [];
    }

    public static Stats SrbMiner(JsonElement root)
    {
        if (!root.TryGetProperty("algorithms", out var algorithms) || algorithms.ValueKind != JsonValueKind.Array)
            throw new JsonException("Неподдерживаемый ответ SRBMiner.");
        var stats = new Dictionary<string, Algorithm>(StringComparer.Ordinal);
        foreach (var item in algorithms.EnumerateArray())
        {
            if (!item.TryGetProperty("name", out var nameValue) || nameValue.ValueKind != JsonValueKind.String ||
                nameValue.GetString() is not { Length: > 0 and <= 64 } name) continue;
            var rates = Property(item, "hashrate");
            var gpu = Property(rates, "gpu");
            var shares = Property(item, "shares");
            Worker[] workers = gpu.ValueKind != JsonValueKind.Object ? [] : gpu.EnumerateObject()
                .Where(p => p.Name.StartsWith("gpu", StringComparison.Ordinal) && int.TryParse(p.Name.AsSpan(3), out _))
                .Select(p => new Worker(p.Name, Number(gpu, p.Name), Number(Property(item, "gpu_accepted_shares"), p.Name),
                    Number(Property(item, "gpu_rejected_shares"), p.Name), Number(Property(item, "gpu_compute_errors"), p.Name))).ToArray();
            stats.TryAdd(name, new(name, Number(rates, "1min"), Number(rates, "15min"), Number(shares, "accepted"), Number(shares, "rejected"), Number(shares, "stale"), workers));
        }
        return new(Number(root, "mining_time"), stats.Values.ToArray());
    }
    private static JsonElement Property(JsonElement row, string key) => row.ValueKind == JsonValueKind.Object && row.TryGetProperty(key, out var value) ? value : default;
    private static double? Number(JsonElement row, string key) => Property(row, key) is { ValueKind: JsonValueKind.Number } value &&
        value.TryGetDouble(out double d) && double.IsFinite(d) && d >= 0 ? d : null;
    public void Dispose() => _http.Dispose();
}
