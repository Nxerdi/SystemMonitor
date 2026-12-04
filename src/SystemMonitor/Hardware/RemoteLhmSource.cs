using System.Globalization;
using System.Text.RegularExpressions;
using SystemMonitor.Services;

namespace SystemMonitor.Hardware;

/// Reads a remote LibreHardwareMonitor Web Server (Options -> Remote Web Server,
/// default port 8085, endpoint /data.json). No admin rights required here.
public sealed class RemoteLhmSource : IHardwareSource, IRemoteSource
{
    private readonly HttpClient _http;
    private readonly string _name;
    private readonly string _base;
    private readonly object _gate = new();
    private List<HardwareDto> _tree = new();
    private bool _online;
    private DateTime _lastErrorLog = DateTime.MinValue;

    public string Kind => "remote";
    public bool ElevatedRecommended => false;
    public string RemoteName => _name;
    public bool Online => _online;
    /// Стороннему LHM Web Server блокировать нас нечем: ждём обычный интервал.
    public TimeSpan? RetryAfter => null;

    public string? LastError { get; private set; }

    /// Потолок размера ответа удалённой машины: чужой сервер не должен забирать память процесса.
    internal const int MaxBodyBytes = 8 * 1024 * 1024;

    /// Клиент для чужого сервера: без редиректов (иначе ответ можно перенаправить на любой внутренний адрес) и с лимитом тела.
    internal static HttpClient CreateClient()
    {
        var client = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false })
        {
            Timeout = TimeSpan.FromSeconds(4),
            MaxResponseContentBufferSize = MaxBodyBytes
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("SystemMonitor/1.0");
        return client;
    }

    /// Запрос с переходом по редиректам только в пределах ТОГО ЖЕ хоста (не больше maxHops). Редирект на другой хост
    /// не выполняется: вызывающий увидит 3xx как ошибку. Так безопасные случаи (http -> https, косая черта в конце)
    /// продолжают работать, а чужой сервер не может направить запрос на произвольный внутренний адрес.
    internal static async Task<HttpResponseMessage> GetFollowingSameHostAsync(HttpClient http, Uri url, CancellationToken ct, int maxHops = 3)
    {
        for (var hops = 0; ; hops++)
        {
            var resp = await http.GetAsync(url, ct);
            var code = (int)resp.StatusCode;
            if ((code is 301 or 302 or 303 or 307 or 308) && resp.Headers.Location is { } loc && hops < maxHops)
            {
                var target = loc.IsAbsoluteUri ? loc : new Uri(url, loc);
                if ((target.Scheme == Uri.UriSchemeHttp || target.Scheme == Uri.UriSchemeHttps) &&
                    string.Equals(target.Host, url.Host, StringComparison.OrdinalIgnoreCase))
                {
                    resp.Dispose();
                    url = target;
                    continue;
                }
            }
            return resp;
        }
    }

    public RemoteLhmSource(string name, string baseUrl)
    {
        _name = string.IsNullOrWhiteSpace(name) ? baseUrl : name;
        _base = baseUrl.TrimEnd('/');
        _http = CreateClient();
    }

    public async Task UpdateAsync(CancellationToken ct)
    {
        try
        {
            using var resp = await GetFollowingSameHostAsync(_http, new Uri(_base + "/data.json"), ct);
            resp.EnsureSuccessStatusCode();
            var json = await resp.Content.ReadAsStringAsync(ct);
            var tree = Parse(json);
            lock (_gate)
            {
                _tree = tree;
                _online = true;
            }
            LastError = null;
        }
        catch (Exception ex)
        {
            _online = false;
            LastError = ex.Message;
            if ((DateTime.UtcNow - _lastErrorLog).TotalSeconds > 60)
            {
                _lastErrorLog = DateTime.UtcNow;
                AppLog.Warn($"remote '{_name}' unreachable: {ex.Message}");
            }
        }
    }

    public void Update()
    {
        try { UpdateAsync(CancellationToken.None).GetAwaiter().GetResult(); }
        catch { }
    }

    public IReadOnlyList<HardwareDto> EnumerateTree()
    {
        lock (_gate) return _tree;
    }

    public List<HardwareDto> Parse(string json)
    {
        // всё нужное копируется в строки и числа до выхода из метода, поэтому документ можно освободить
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        var node = doc.RootElement;
        var roots = new List<HardwareDto>();
        if (!node.TryGetProperty("Children", out var top)) return roots;
        foreach (var machine in top.EnumerateArray())
        {
            if (machine.TryGetProperty("Children", out var hws))
                foreach (var hw in hws.EnumerateArray())
                    WalkHardware(hw, roots, parent: null);
        }
        return roots;
    }

    private static string Str(System.Text.Json.JsonElement e, string prop) =>
        e.TryGetProperty(prop, out var v) ? v.ToString() ?? "" : "";

    private void WalkHardware(System.Text.Json.JsonElement node, List<HardwareDto> roots, HardwareDto? parent)
    {
        var text = Str(node, "Text");
        var hwId = Str(node, "HardwareId");

        if (hwId.Length > 0)
        {
            var dto = new HardwareDto { Identifier = hwId, Name = text, Type = MapHardwareId(hwId), Parent = parent?.Identifier ?? "" };
            CollectChildren(node, dto);
            if (parent != null) parent.SubHardware.Add(dto);
            else roots.Add(dto);
            return;
        }

        // group node (Voltages / Clocks / ...) - sensors go into current parent hardware
        if (parent == null) return;
        CollectChildren(node, parent, intoRoots: roots);
    }

    private void CollectChildren(System.Text.Json.JsonElement node, HardwareDto owner, List<HardwareDto>? intoRoots = null)
    {
        if (!node.TryGetProperty("Children", out var children)) return;
        foreach (var c in children.EnumerateArray())
        {
            var sensorId = Str(c, "SensorId");
            if (sensorId.Length > 0)
            {
                owner.Sensors.Add(new SensorDto
                {
                    Identifier = sensorId,
                    Parent = owner.Identifier,
                    Name = Str(c, "Text"),
                    Type = Str(c, "Type"),
                    Value = ParseValue(Str(c, "RawValue") is { Length: > 0 } raw ? raw : Str(c, "Value"))
                });
                continue;
            }
            WalkHardware(c, intoRoots ?? new List<HardwareDto>(), owner);
        }
    }

    internal static string MapHardwareId(string hwId)
    {
        var id = hwId.ToLowerInvariant();
        if (id.StartsWith("/motherboard")) return "motherboard";
        if (id.StartsWith("/lpc")) return "superio";
        if (id.Contains("cpu")) return "cpu";
        // "/gpu-ati" — старое имя (OHM и LHM до 0.9.6), сейчас приходит "/gpu-amd".
        // Вендор берём из самого идентификатора, а не списком: неизвестный вендор
        // раньше сваливался в "gpu-generic" и терял подпись AMD/NVIDIA в карточке.
        if (id.StartsWith("/gpu-ati")) return "gpu-amd";
        if (id.StartsWith("/gpu-")) return "gpu-" + id[5..].Split('/')[0];
        if (id.StartsWith("/gpu")) return "gpu-generic";
        // накопители LHM различает по типу прямо в идентификаторе: /hdd, /ssd, /nvme.
        // Без /ssd SATA-диск получал тип "ssd", а BuildStorage берёт ровно "storage" —
        // и диск исчезал из дашборда вместе с температурой, здоровьем и скоростями.
        if (id.StartsWith("/nvme") || id.StartsWith("/hdd") || id.StartsWith("/ssd")) return "storage";
        if (id.StartsWith("/ram")) return "memory";
        if (id.StartsWith("/vram")) return "vram";
        if (id.StartsWith("/memory/dimm")) return "dimm";
        if (id.StartsWith("/nic")) return "network";
        return id.Trim('/').Split('/')[0];
    }

    /// Remote values are culture-formatted ("1,424 V", "4103,0 MHz", "1188 RPM").
    internal static double? ParseValue(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var m = Regex.Match(raw, @"-?\d[\d\s]*(?:[.,]\d+)?");
        if (!m.Success) return null;
        var s = m.Value.Replace(" ", "").Replace(",", ".");
        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;
    }

    public void Dispose() => _http.Dispose();
}
