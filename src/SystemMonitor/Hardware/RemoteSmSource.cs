using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using SystemMonitor.Services;

namespace SystemMonitor.Hardware;

/// <summary>То, что нужно удалённой вкладке от источника: опрос по сети и последнее дерево датчиков.</summary>
public interface IRemoteSource : IDisposable
{
    string RemoteName { get; }
    /// true — последний опрос удался и данные свежие.
    bool Online { get; }
    /// Почему источник молчит (для журнала и подсказок), либо null.
    string? LastError { get; }
    /// Через сколько спрашивать снова после неудачи (отказ в доступе, блокировка); null — обычный интервал.
    TimeSpan? RetryAfter { get; }
    Task UpdateAsync(CancellationToken ct);
    IReadOnlyList<HardwareDto> EnumerateTree();
}

/// <summary>
/// Клиент протокола SM v1 (<see cref="SmProtocol"/>): забирает дерево датчиков у SM-server по токену.
/// В отличие от LHM Web Server значения приходят числами — разбирать строки с единицами не нужно.
/// Сервер в сети не обязан быть добросовестным: ответ читается с ограничением размера и времени и очищается от
/// неподходящих значений, а свежесть данных определяется по тому, обновляется ли снимок, а не по часам сервера.
/// </summary>
public sealed class RemoteSmSource : IRemoteSource
{
    /// Дерево датчиков обычной машины — сотни КБ; 8 МБ с большим запасом, дальше — не наш сервер или атака.
    internal const int MaxResponseBytes = 8 * 1024 * 1024;
    internal const int MaxInfoBytes = 256 * 1024;
    internal const int MaxSensors = 20_000;
    private const int MaxDepth = 6;
    private static readonly TimeSpan OperationTimeout = TimeSpan.FromSeconds(5);

    private readonly HttpClient _http;
    private readonly string _name;
    private readonly string _base;
    private readonly Func<DateTimeOffset> _clock;
    private readonly object _gate = new();
    private List<HardwareDto> _tree = new();
    private bool _online;
    private string? _lastError;
    private TimeSpan? _retryAfter;
    private int _failures;
    private DateTime _lastErrorLog = DateTime.MinValue;

    // Свежесть: меняется ли снимок (seq, collected_at) по МЕСТНЫМ часам. Часы сервера и клиента не сравниваются:
    // сервер без NTP, отстающий на минуту, иначе вечно считался бы зависшим, а спешащий скрывал бы настоящее зависание.
    private (long Seq, long CollectedAt)? _fingerprint;
    private DateTimeOffset _fingerprintChangedAt;

    public string RemoteName => _name;
    public bool Online => _online;
    public string? LastError => _lastError;
    public TimeSpan? RetryAfter => _retryAfter;

    public RemoteSmSource(string name, string baseUrl, string token, HttpMessageHandler? handler = null, Func<DateTimeOffset>? clock = null)
    {
        _name = string.IsNullOrWhiteSpace(name) ? baseUrl : name;
        _base = baseUrl.TrimEnd('/');
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
        _http = Create(handler, token);
    }

    /// Ответ-перенаправление не выполняем: иначе заголовок с токеном ушёл бы на адрес, который указал сам сервер.
    private static HttpClient Create(HttpMessageHandler? handler, string token)
    {
        if (handler == null) handler = new SocketsHttpHandler { AllowAutoRedirect = false };
        var http = new HttpClient(handler);
        http.Timeout = OperationTimeout;
        http.MaxResponseContentBufferSize = MaxResponseBytes;
        http.DefaultRequestHeaders.UserAgent.ParseAdd("SystemMonitor/2.x");
        // ключ у сервера необязателен: пустой или из одних пробелов токен значит «заголовка нет», а не «Bearer » с пустым значением
        if (!string.IsNullOrWhiteSpace(token)) http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());
        return http;
    }

    public async Task UpdateAsync(CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(OperationTimeout);   // один срок на заголовки, тело и разбор
        try
        {
            using var resp = await _http.GetAsync(_base + "/api/v1/tree", HttpCompletionOption.ResponseHeadersRead, cts.Token);
            if (!resp.IsSuccessStatusCode) throw new SmRemoteException(Describe(resp.StatusCode), resp);
            var env = await ReadJsonAsync<SmTreeEnvelope>(resp, MaxResponseBytes, cts.Token)
                      ?? throw new SmRemoteException("пустой ответ сервера");
            if (env.Protocol != SmProtocol.Version)
                throw new SmRemoteException($"сервер говорит на протоколе SM v{env.Protocol}, а приложение понимает v{SmProtocol.Version}");

            var tree = Sanitize(env.Hardware);
            var now = _clock();
            lock (_gate)
            {
                _tree = tree;
                var fp = (env.Seq, env.CollectedAt);
                if (_fingerprint != fp)
                {
                    _fingerprint = fp;
                    _fingerprintChangedAt = now;
                }
            }

            // порт отвечает, а сборщик на сервере завис: снимок не меняется — такая вкладка не должна выглядеть живой
            var stagnant = now - _fingerprintChangedAt;
            if (stagnant > SmProtocol.StaleAfter)
            {
                Fail($"сервер отвечает, но данные не обновляются уже {(int)stagnant.TotalSeconds} с", null, countFailure: false);
                return;
            }
            _lastError = null;
            _retryAfter = null;
            _failures = 0;
            _online = true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (OperationCanceledException)
        {
            Fail($"сервер не ответил за {(int)OperationTimeout.TotalSeconds} с", null);
        }
        catch (SmRemoteException ex)
        {
            Fail(ex.Message, ex.Response);
        }
        catch (Exception ex)
        {
            Fail($"{ex.GetType().Name}: {ex.Message}", null);
        }
    }

    private void Fail(string message, HttpResponseMessage? response, bool countFailure = true)
    {
        _online = false;
        _lastError = message;
        if (countFailure) _failures++;
        _retryAfter = BackoffFor(response?.StatusCode, response?.Headers.RetryAfter?.Delta, _failures);
        if ((DateTime.UtcNow - _lastErrorLog).TotalSeconds > 60)
        {
            _lastErrorLog = DateTime.UtcNow;
            AppLog.Warn($"SM-server '{_name}' недоступен: {_lastError}");
        }
    }

    /// <summary>
    /// Пауза перед следующей попыткой. Отказ в токене/сети и блокировка (429) повторами не лечатся, а каждая неверная
    /// попытка приближает блокировку адреса на сервере — поэтому ждём всё дольше. Обрыв связи пробуем почаще.
    /// </summary>
    internal static TimeSpan? BackoffFor(HttpStatusCode? status, TimeSpan? retryAfterHeader, int failures)
    {
        if (status == HttpStatusCode.TooManyRequests)
            return Clamp(retryAfterHeader ?? TimeSpan.FromSeconds(60), 5, 120);
        if (status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            return TimeSpan.FromSeconds(Math.Min(60, 5 * Math.Pow(2, Math.Min(failures - 1, 4))));   // 5, 10, 20, 40, 60 с
        if (failures >= 3) return TimeSpan.FromSeconds(Math.Min(10, failures));                      // связь пропала: реже, но не забываем
        return null;
    }

    private static TimeSpan Clamp(TimeSpan v, double minSec, double maxSec) =>
        TimeSpan.FromSeconds(Math.Clamp(v.TotalSeconds, minSec, maxSec));

    public IReadOnlyList<HardwareDto> EnumerateTree()
    {
        lock (_gate) return _tree;
    }

    internal static string Describe(HttpStatusCode code) => code switch
    {
        HttpStatusCode.Unauthorized => "сервер требует ключ (токен): введите его в поле «Ключ»",
        HttpStatusCode.Forbidden => "сервер не принимает соединения из этой сети (allowedNetworks)",
        HttpStatusCode.TooManyRequests => "сервер временно блокирует этот адрес после неверных ключей",
        HttpStatusCode.ServiceUnavailable => "сервер ещё собирает первые данные",
        _ when (int)code is >= 300 and < 400 => "сервер перенаправляет запрос на другой адрес — укажите конечный адрес SM-server",
        _ => $"HTTP {(int)code}"
    };

    /// <summary>Читает тело ответа не больше <paramref name="limit"/> байт и разбирает его как JSON.</summary>
    internal static async Task<T?> ReadJsonAsync<T>(HttpResponseMessage resp, int limit, CancellationToken ct)
    {
        var declared = resp.Content.Headers.ContentLength;
        if (declared > limit) throw new SmRemoteException($"ответ сервера слишком большой ({declared / 1024} КБ)");
        await using var stream = await resp.Content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int read;
        while ((read = await stream.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > limit) throw new SmRemoteException($"ответ сервера больше допустимых {limit / 1024} КБ");
            buffer.Write(chunk, 0, read);
        }
        buffer.Position = 0;
        return JsonSerializer.Deserialize<T>(buffer, SmProtocol.Json);
    }

    /// <summary>
    /// Дерево от чужого сервера в тот вид, с которым безопасно работает остальной код: без null-узлов и null-списков,
    /// без NaN/∞ (они ломали бы JSON для интерфейса), с ограничением глубины и числа датчиков.
    /// </summary>
    internal static List<HardwareDto> Sanitize(List<HardwareDto>? nodes)
    {
        var budget = MaxSensors;
        return Clean(nodes, 0, ref budget);
    }

    private static List<HardwareDto> Clean(List<HardwareDto>? nodes, int depth, ref int budget)
    {
        var result = new List<HardwareDto>();
        if (nodes == null || depth > MaxDepth) return result;
        foreach (var n in nodes)
        {
            if (n == null) continue;
            var clean = new HardwareDto
            {
                Identifier = n.Identifier ?? "",
                Parent = n.Parent ?? "",
                Name = n.Name ?? "",
                Type = n.Type ?? "",
                Meta = n.Meta
            };
            foreach (var s in n.Sensors ?? new List<SensorDto>())
            {
                if (s == null) continue;
                if (--budget < 0) throw new SmRemoteException($"в ответе сервера больше {MaxSensors} датчиков");
                clean.Sensors.Add(new SensorDto
                {
                    Identifier = s.Identifier ?? "",
                    Parent = s.Parent ?? "",
                    Name = s.Name ?? "",
                    Type = s.Type ?? "",
                    Value = s.Value is { } v && double.IsFinite(v) ? v : null
                });
            }
            clean.SubHardware.AddRange(Clean(n.SubHardware, depth + 1, ref budget));
            result.Add(clean);
        }
        return result;
    }

    /// <summary>Проверка при добавлении вкладки: адрес достижим, протокол совпадает, а если на сервере включён ключ — токен верен.</summary>
    public static async Task<ProbeResult> ProbeAsync(string baseUrl, string token, CancellationToken ct, HttpMessageHandler? handler = null)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(OperationTimeout);
        try
        {
            using var http = Create(handler, token);
            using var resp = await http.GetAsync(baseUrl.TrimEnd('/') + "/api/v1/info", HttpCompletionOption.ResponseHeadersRead, cts.Token);
            if (!resp.IsSuccessStatusCode) return new ProbeResult(false, Describe(resp.StatusCode));
            var info = await ReadJsonAsync<SmInfo>(resp, MaxInfoBytes, cts.Token);
            if (info == null || info.Protocol != SmProtocol.Version)
                return new ProbeResult(false, "это не SM-server или другая версия протокола");
            return new ProbeResult(true, $"{info.Server} {info.Version} на {info.Machine}");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new ProbeResult(false, $"таймаут {(int)OperationTimeout.TotalSeconds} с");
        }
        catch (SmRemoteException ex)
        {
            return new ProbeResult(false, ex.Message);
        }
        catch (JsonException)
        {
            return new ProbeResult(false, "ответ не похож на SM-server");
        }
        catch (Exception ex)
        {
            return new ProbeResult(false, $"{ex.GetType().Name}: {ex.Message}");
        }
    }

    public void Dispose() => _http.Dispose();

    internal sealed class SmRemoteException(string message, HttpResponseMessage? response = null) : Exception(message)
    {
        public HttpResponseMessage? Response { get; } = response;
    }
}
