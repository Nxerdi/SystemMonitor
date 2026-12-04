using System.Net;
using System.Net.Security;
using System.Security.Cryptography;
using System.Text.Json;
using SystemMonitor.Api;
using SystemMonitor.Models;
using SystemMonitor.Hardware.Smart;
using SystemMonitor.Services;

namespace SystemMonitor.Central;

public sealed class ProxmoxMonitor : IDisposable
{
    private sealed record Configuration(string Url, string ReadToken, string? ControlToken, string? CertificateSha256, Dictionary<string, string>? GuestTabs);
    public sealed record Resource(string Id, string Type, string Node, string Name, string Status, int? Vmid, bool Template,
        double? Cpu, double? Mem, double? Maxmem, double? Disk, double? Maxdisk, double? Netin, double? Netout, double? Uptime, string? Tab, int? Maxcpu = null);
    public sealed record Survey(bool Configured, bool CanManage, string? Error, long? CheckedAt, Resource[] Resources);
    private volatile Configuration? _config;
    private readonly string _configFile;
    private readonly SemaphoreSlim _setup = new(1, 1);
    private static readonly HttpRequestOptionsKey<string> CertificatePin = new("ProxmoxCertificatePin");
    private readonly HttpClient _http;
    private volatile Survey _survey;
    private readonly IncidentStore _incidents;
    private long _next;
    private long _nextDisks;
    private volatile StorageSnapshot[] _disks = [];
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, SmartReport> _smart = new();

    public ProxmoxMonitor(IncidentStore incidents) : this(incidents, null) { }

    internal ProxmoxMonitor(IncidentStore incidents, HttpMessageHandler? testTransport)
    {
        _incidents = incidents;
        _configFile = Environment.GetEnvironmentVariable("SM_PROXMOX_CONFIG") ?? "/etc/systemmonitor/proxmox.json";
        string? error = null;
        try
        {
            if (File.Exists(_configFile))
            {
                var config = JsonSerializer.Deserialize<Configuration>(File.ReadAllText(_configFile), JsonOpts.Default);
                if (config is null || !Uri.TryCreate(config.Url, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
                    uri.UserInfo.Length != 0 || uri.AbsolutePath != "/" || uri.Query.Length != 0 || uri.Fragment.Length != 0 ||
                    !ValidToken(config.ReadToken) || (config.ControlToken is not null && !ValidToken(config.ControlToken)) ||
                    config.ReadToken == config.ControlToken)
                    throw new InvalidDataException();
                _config = config;
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or InvalidDataException) { error = "Проверьте конфигурацию Proxmox."; }
        var handler = new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false };
        handler.ServerCertificateCustomValidationCallback = CheckCertificate;
        _http = new(testTransport ?? handler) { Timeout = TimeSpan.FromSeconds(4), MaxResponseContentBufferSize = 2_000_000 };
        _survey = new(_config is not null, !string.IsNullOrWhiteSpace(_config?.ControlToken), error, null, []);
    }

    public Survey Status => _survey;
    public string? Address => _config?.Url;

    private static bool CheckCertificate(HttpRequestMessage request, System.Security.Cryptography.X509Certificates.X509Certificate2? certificate,
        System.Security.Cryptography.X509Certificates.X509Chain? _, SslPolicyErrors errors)
    {
        if (!request.Options.TryGetValue(CertificatePin, out var pin)) return errors == SslPolicyErrors.None;
        return certificate is not null && DateTime.UtcNow >= certificate.NotBefore.ToUniversalTime() &&
            DateTime.UtcNow < certificate.NotAfter.ToUniversalTime() &&
            string.Equals(certificate.GetCertHashString(HashAlgorithmName.SHA256), pin.Replace(":", ""), StringComparison.OrdinalIgnoreCase);
    }

    public async Task<int> Setup(string? address, string? readToken, string? controlToken, string? fingerprint, bool save, CancellationToken ct)
    {
        await _setup.WaitAsync(ct);
        try
        {
            var old = _config;
            if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
                !IntegrationSetup.IsPrivateIp(uri.Host) || uri.UserInfo.Length != 0 || uri.AbsolutePath != "/" ||
                uri.Query.Length != 0 || uri.Fragment.Length != 0)
                throw new ArgumentException("Введите HTTPS-адрес с локальным IP, например https://192.168.2.100:8006.");
            bool sameAddress = old is not null && new Uri(old.Url) == uri;
            if (old is not null && !sameAddress)
                throw new ArgumentException("Подключён один кластер Proxmox. Здесь можно обновить его доступ по текущему адресу.");
            var read = string.IsNullOrWhiteSpace(readToken) ? (sameAddress ? old!.ReadToken : null) : readToken.Trim();
            var control = string.IsNullOrWhiteSpace(controlToken) ? (sameAddress ? old!.ControlToken : null) : controlToken.Trim();
            var pin = string.IsNullOrWhiteSpace(fingerprint) ? (sameAddress ? old!.CertificateSha256 : null) : fingerprint.Trim();
            if (!ValidToken(read) || control is not null && (!ValidToken(control) || control == read))
                throw new ArgumentException("Укажите токен чтения. Для управления нужен отдельный токен.");
            if (pin is not null && (pin.Replace(":", "").Length != 64 || !pin.Replace(":", "").All(Uri.IsHexDigit)))
                throw new ArgumentException("Отпечаток SHA-256 должен содержать 64 шестнадцатеричных символа.");
            var candidate = new Configuration(uri.GetLeftPart(UriPartial.Authority), read!, control, pin, old?.GuestTabs);
            // A fresh TLS connection must validate the candidate pin, even if the cluster is already connected.
            using var probe = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false,
                ServerCertificateCustomValidationCallback = CheckCertificate }) { Timeout = TimeSpan.FromSeconds(5), MaxResponseContentBufferSize = 2_000_000 };
            var resources = await Request("cluster/resources", false, ct, candidate, probe);
            int count = resources.EnumerateArray().Count(row => Text(row, "type") == "node");
            if (count == 0) throw new ArgumentException("Токен не видит узлы Proxmox. Проверьте права чтения.");
            if (save)
            {
                IntegrationSetup.Save(_configFile, candidate);
                _config = candidate;
                _survey = new(true, candidate.ControlToken is not null, null, _survey.CheckedAt, _survey.Resources);
                Interlocked.Exchange(ref _next, 0);
            }
            return count;
        }
        finally { _setup.Release(); }
    }

    public async Task<SystemSnapshot> Snapshot(long now, CancellationToken ct)
    {
        var survey = Status;
        var node = survey.Resources.FirstOrDefault(resource => resource.Type == "node");
        var snapshot = new SystemSnapshot
        {
            Source = "proxmox", Timestamp = now, Online = survey.Error is null && node?.Status == "online"
        };
        if (!snapshot.Online || node is null) return snapshot;
        snapshot.Cpu = new() { Name = node.Name, Load = node.Cpu * 100, Threads = node.Maxcpu ?? 0 };
        snapshot.Memory = new()
        {
            UsedGb = node.Mem / 1073741824, TotalGb = node.Maxmem / 1073741824,
            AvailableGb = (node.Maxmem - node.Mem) / 1073741824,
            Load = node.Maxmem > 0 ? node.Mem / node.Maxmem * 100 : null
        };
        if (now >= _nextDisks)
        {
            _nextDisks = now + 60;
            try
            {
                var disks = await Request(NodePath(node) + "/disks/list", false, ct);
                _disks = disks.EnumerateArray().Where(d => DevicePath(Text(d, "devpath"))).Select(d => new StorageSnapshot
                {
                    Id = Text(d, "devpath")[5..], Model = Text(d, "model"),
                    Media = Text(d, "type") switch { "ssd" => "SSD", "hdd" => "HDD", "nvme" => "NVMe", _ => "" },
                    HealthPct = Number(d, "wearout")
                }).ToArray();
            }
            catch (Exception ex) when (!ct.IsCancellationRequested && ex is HttpRequestException or TaskCanceledException or JsonException or ArgumentException or InvalidOperationException)
            { AppLog.Debug("Proxmox: список физических дисков недоступен"); }
        }
        snapshot.Storage = _disks.ToList();
        try
        {
            var history = await History(node.Id, ct);
            var latest = history.EnumerateArray().LastOrDefault(row => Number(row, "netin").HasValue || Number(row, "netout").HasValue);
            if (latest.ValueKind == JsonValueKind.Object)
                snapshot.Network = [new() { Id = "pve", Name = "Proxmox RRD", DownloadBytesSec = Number(latest, "netin"), UploadBytesSec = Number(latest, "netout") }];
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && ex is HttpRequestException or TaskCanceledException or JsonException or ArgumentException or InvalidOperationException)
        { AppLog.Debug("Proxmox: история сетевой нагрузки недоступна"); }
        return snapshot;
    }

    private static bool DevicePath(string path) => path.StartsWith("/dev/", StringComparison.Ordinal) &&
        path.Length is > 5 and < 40 && path.AsSpan(5).ToString().All(char.IsAsciiLetterOrDigit);

    public async Task<SmartReport?> ReadSmart(string diskId, bool refresh, CancellationToken ct)
    {
        var node = Status.Resources.FirstOrDefault(resource => resource.Type == "node");
        var disk = _disks.FirstOrDefault(d => d.Id == diskId);
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (node is null || disk is null) return null;
        if (_smart.TryGetValue(diskId, out var cached) && now - cached.CollectedAt < (refresh ? 5 : 60)) return cached;
        try
        {
            var json = await Request(NodePath(node) + "/disks/smart?disk=" + Uri.EscapeDataString("/dev/" + diskId), false, ct);
            var report = ParseSmart(json, disk, now);
            _smart[diskId] = report;
            return report;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && ex is HttpRequestException or TaskCanceledException or JsonException or ArgumentException or InvalidOperationException)
        {
            return new SmartReport { DiskId = disk.Id, Model = disk.Model, Media = disk.Media, HealthPct = disk.HealthPct,
                CollectedAt = now, Note = "Proxmox не вернул SMART. Проверьте права доступа и поддержку диском." };
        }
    }

    internal static SmartReport ParseSmart(JsonElement json, StorageSnapshot disk, long now)
    {
        var report = new SmartReport { DiskId = disk.Id, Model = disk.Model, Media = disk.Media,
            CollectedAt = now, Source = "proxmox", HealthPct = disk.HealthPct };
        var health = Text(json, "health");
        report.PredictFailure = health == "PASSED" ? false : health == "FAILED" ? true : null;
        if (json.TryGetProperty("attributes", out var attributes) && attributes.ValueKind == JsonValueKind.Array)
            foreach (var row in attributes.EnumerateArray())
            {
                if (!int.TryParse(Text(row, "id"), out var id)) continue;
                string raw = Text(row, "raw");
                long.TryParse(raw.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(), out var rawNumber);
                var value = (int)(Number(row, "value") ?? Number(row, "normalized") ?? 0);
                var threshold = (int?)Number(row, "threshold");
                report.Attributes.Add(new() { Id = id, Name = Text(row, "name").Replace('_', ' '), Value = value,
                    Worst = (int)(Number(row, "worst") ?? 0), Threshold = threshold, Raw = rawNumber, RawText = raw,
                    Critical = AtaSmart.IsCritical(id), Ok = threshold > 0 ? value > threshold : null });
            }
        report.FullSmartAvailable = report.Attributes.Count > 0;
        report.Temperature = AtaSmart.TemperatureOf(report.Attributes);
        report.PowerOnHours = AtaSmart.PowerOnHoursOf(report.Attributes);
        report.HealthPct ??= AtaSmart.HealthOf(report.Attributes);
        if (!report.FullSmartAvailable) report.Note = "Устройство не отдаёт таблицу ATA SMART через Proxmox.";
        return report;
    }
    private static bool ValidToken(string? token) => token is { Length: > 0 and <= 512 } &&
        token.Contains('!') && token.Contains('=') && token.All(c => c is >= '!' and <= '~');
    public async Task Poll(long now, CancellationToken ct)
    {
        if (_config is null || now < _next) return;
        _next = now + 15;
        try
        {
            var data = await Request("cluster/resources", false, ct);
            var resources = data.EnumerateArray().Where(item => Text(item, "type") is "node" or "qemu" or "lxc" or "storage")
                .Select(ParseResource).ToArray();
            _survey = _survey with { Resources = resources, Error = null, CheckedAt = now };
            foreach (var node in resources.Where(r => r.Type == "node"))
                _incidents.Sample("pve:" + node.Id, node.Name, new Uri(_config.Url).Host, $"Узел Proxmox {node.Name} недоступен",
                    "proxmox.unavailable", node.Status == "online" ? 0 : 1, .5, 0, 30, 10, now);
            SampleApi(0);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && ex is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException or ArgumentException)
        {
            _survey = _survey with { Error = "API Proxmox недоступен. Проверьте сеть, сертификат и права токена." };
            SampleApi(1);
        }
        void SampleApi(double down) => _incidents.Sample("pve:api", "Proxmox", new Uri(_config.Url).Host,
            "Нет связи с Proxmox API", "proxmox.unavailable", down, .5, 0, 30, 10, now);
    }

    private Resource ParseResource(JsonElement row)
    {
        string id = Text(row, "id"), type = Text(row, "type"), node = Text(row, "node");
        string name = type == "node" ? node : type == "storage" ? Text(row, "storage") : Text(row, "name");
        return new(id, type, node, name, Text(row, "status"), (int?)Number(row, "vmid"), Number(row, "template") == 1,
            Number(row, "cpu"), Number(row, "mem"), Number(row, "maxmem"), Number(row, "disk"), Number(row, "maxdisk"),
            Number(row, "netin"), Number(row, "netout"), Number(row, "uptime"), _config?.GuestTabs?.GetValueOrDefault(id), (int?)Number(row, "maxcpu"));
    }

    private static string Text(JsonElement row, string key) => row.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";
    private static double? Number(JsonElement row, string key) => row.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out double n) && double.IsFinite(n) ? n : null;
    private Resource Require(string id) => _survey.Error is null
        ? _survey.Resources.SingleOrDefault(r => r.Id == id) ?? throw new ArgumentException("Ресурс отсутствует в актуальном списке Proxmox.")
        : throw new ArgumentException("Список ресурсов устарел.");
    private static string NodePath(Resource resource) => "nodes/" + Uri.EscapeDataString(resource.Node);
    private static string ResourcePath(Resource resource) => resource.Type == "node" ? NodePath(resource)
        : NodePath(resource) + "/" + resource.Type + "/" + resource.Vmid;

    public Task<JsonElement> History(string id, CancellationToken ct)
    {
        var resource = Require(id);
        if (resource.Type is not ("node" or "qemu" or "lxc")) throw new ArgumentException("Для ресурса нет истории.");
        return Request(ResourcePath(resource) + "/rrddata?timeframe=hour&cf=AVERAGE", false, ct);
    }
    public Task<JsonElement> Tasks(string id, CancellationToken ct)
    {
        var node = Require(id);
        if (node.Type != "node") throw new ArgumentException("Выберите узел Proxmox.");
        return Request(NodePath(node) + "/tasks?limit=25", false, ct);
    }
    public Task<JsonElement> Action(string id, string action, bool forceConfirmed, CancellationToken ct)
    {
        var guest = Require(id);
        if (guest.Template || guest.Type is not ("qemu" or "lxc") || guest.Vmid is null ||
            action is not ("start" or "shutdown" or "reboot" or "stop") || (action == "stop" && !forceConfirmed))
            throw new ArgumentException("Недопустимая операция. Принудительная остановка требует отдельного подтверждения.");
        return Request(ResourcePath(guest) + "/status/" + action, true, ct);
    }

    private async Task<JsonElement> Request(string route, bool command, CancellationToken ct, Configuration? candidate = null, HttpClient? client = null)
    {
        var config = candidate ?? _config ?? throw new ArgumentException("Proxmox не настроен.");
        string? token = command ? config.ControlToken : config.ReadToken;
        if (string.IsNullOrWhiteSpace(token)) throw new ArgumentException("Токен управления Proxmox не настроен.");
        using var req = new HttpRequestMessage(command ? HttpMethod.Post : HttpMethod.Get, config.Url.TrimEnd('/') + "/api2/json/" + route);
        req.Headers.ConnectionClose = true;
        if (!string.IsNullOrWhiteSpace(config.CertificateSha256)) req.Options.Set(CertificatePin, config.CertificateSha256);
        req.Headers.TryAddWithoutValidation("Authorization", "PVEAPIToken=" + token);
        using var response = await (client ?? _http).SendAsync(req, ct);
        if (response.StatusCode == HttpStatusCode.Forbidden) throw new ArgumentException("Токен Proxmox не имеет права на операцию.");
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        if (!json.RootElement.TryGetProperty("data", out var data)) throw new JsonException("API Proxmox не вернуло данные.");
        return data.Clone();
    }
    public void Dispose() { _http.Dispose(); _setup.Dispose(); }
}
