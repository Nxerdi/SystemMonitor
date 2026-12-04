using SystemMonitor.Configuration;
using SystemMonitor.Hardware;
using SystemMonitor.Models;
using System.Net.Http.Json;

namespace SystemMonitor.Services;

/// <summary>
/// Manages remote tabs dynamically: add (with reachability probe), remove, rename,
/// url change, ordering. Persists to config.json. Owns the lifecycle of
/// RemoteCollectorService instances (started/stopped manually, not via DI host).
/// </summary>
public sealed class RemoteManagerService : IHostedService
{
    private readonly AppConfig _config;
    private readonly TabRegistry _tabs;
    private readonly BroadcastService _broadcast;
    private readonly RuntimeInfo _runtime;
    private readonly Dictionary<string, RemoteCollectorService> _running = new();
    private readonly object _gate = new();
    private static readonly HttpClient SmartHttp = new(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
        { Timeout = TimeSpan.FromSeconds(5), MaxResponseContentBufferSize = 256_000 };
    private readonly Func<string, CancellationToken, Task<ProbeResult>> _probe;
    private readonly Func<string, string, CancellationToken, Task<ProbeResult>> _smProbe;

    /// Ставится из DI: удалённые вкладки тоже проверяют правила тревог.
    public AlertService? Alerts { get; set; }

    public RemoteManagerService(
        AppConfig config, TabRegistry tabs, BroadcastService broadcast, RuntimeInfo runtime)
        : this(config, tabs, broadcast, runtime, null) { }

    public RemoteManagerService(
        AppConfig config, TabRegistry tabs, BroadcastService broadcast, RuntimeInfo runtime,
        Func<string, CancellationToken, Task<ProbeResult>>? probe,
        Func<string, string, CancellationToken, Task<ProbeResult>>? smProbe = null)
    {
        _config = config;
        _tabs = tabs;
        _broadcast = broadcast;
        _runtime = runtime;
        _probe = probe ?? ProbeAsync;
        _smProbe = smProbe ?? ((url, token, ct) => RemoteSmSource.ProbeAsync(url, token, ct));
    }

    public Task StartAsync(CancellationToken ct)
    {
        lock (_gate)
        {
            foreach (var rc in _config.Remotes)
            {
                if (string.IsNullOrWhiteSpace(rc.Id)) rc.Id = NextRemoteId(_config.Remotes);
                StartLocked(rc);
            }
            _tabs.SetRemoteOrder(_config.Remotes.Select(r => r.Id).ToList());
        }
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken ct)
    {
        List<string> ids;
        lock (_gate) ids = _running.Keys.ToList();
        foreach (var id in ids) await StopTabAsync(id);
    }

    // ---------------- public API ----------------

    public Task<ProbeResult> TestUrlAsync(string url, CancellationToken ct = default) =>
        TestAsync(url, RemoteKinds.Lhm, "", ct);

    /// <summary>Проверка адреса нужного типа: для SM-server ещё и токена (если сервер его требует), для LHM — формата /data.json.</summary>
    /// <param name="tabId">при правке существующей вкладки: пустой токен заменяется сохранённым — но только если адрес тот же,
    /// иначе сохранённый токен ушёл бы на чужой сервер.</param>
    public async Task<ProbeResult> TestAsync(string url, string? kind, string? token, CancellationToken ct = default, string? tabId = null)
    {
        var norm = NormalizeUrl(url, out var err);
        if (norm == null) return new ProbeResult(false, err!);
        if (string.IsNullOrWhiteSpace(token) && !string.IsNullOrEmpty(tabId))
        {
            lock (_gate)
            {
                var current = _config.Remotes.FirstOrDefault(r => r.Id == tabId);
                if (current != null && RemoteKinds.Normalize(current.Kind) == RemoteKinds.Normalize(kind) && SameOrigin(current.Url, norm))
                    token = current.Token;
            }
        }
        return await ProbeKindAsync(norm, kind, token, ct);
    }

    private Task<ProbeResult> ProbeKindAsync(string normalizedUrl, string? kind, string? token, CancellationToken ct) =>
        RemoteKinds.Normalize(kind) == RemoteKinds.Sm
            ? _smProbe(normalizedUrl, (token ?? "").Trim(), ct)   // токен из буфера обмена часто приходит с пробелом/переводом строки
            : _probe(normalizedUrl, ct);

    public Task<(RemoteConfig? Remote, string? Error)> AddAsync(string name, string url, CancellationToken ct = default) =>
        AddAsync(name, url, RemoteKinds.Lhm, "", ct);

    public async Task<(RemoteConfig? Remote, string? Error)> AddAsync(string name, string url, string? kind, string? token, CancellationToken ct = default)
    {
        var norm = NormalizeUrl(url, out var err);
        if (norm == null) return (null, err);
        var normKind = RemoteKinds.Normalize(kind);
        // ключ (токен) у SM-server необязателен: по умолчанию сервер отдаёт данные без него, а если он включён, проба ответит 401
        var probe = await ProbeKindAsync(norm, normKind, token, ct);
        if (!probe.Ok) return (null, probe.Detail);

        var rc = new RemoteConfig
        {
            Id = NextId(),
            Name = string.IsNullOrWhiteSpace(name) ? new Uri(norm).Host : name.Trim(),
            Url = norm,
            Kind = normKind,
            Token = normKind == RemoteKinds.Sm ? (token ?? "").Trim() : ""
        };
        lock (_gate)
        {
            _config.Remotes.Add(rc);
            StartLocked(rc);
            _tabs.SetRemoteOrder(_config.Remotes.Select(r => r.Id).ToList());
        }
        SaveConfig();
        AppLog.Info($"remote added: '{rc.Name}' -> {rc.Url} (tab {rc.Id}, {rc.Kind})");
        return (rc, null);
    }

    public async Task<bool> RemoveAsync(string tabId)
    {
        RemoteConfig? rc;
        lock (_gate)
        {
            rc = _config.Remotes.FirstOrDefault(r => r.Id == tabId);
            if (rc == null) return false;
            _config.Remotes.Remove(rc);
        }
        await StopTabAsync(tabId);
        _tabs.Remove(tabId);
        _broadcast.CloseTab(tabId);
        SaveConfig();
        AppLog.Info($"remote removed: tab {tabId}");
        return true;
    }

    public async Task<string?> RenameAsync(string tabId, string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "name is empty";
        RemoteConfig? rc;
        lock (_gate)
        {
            rc = _config.Remotes.FirstOrDefault(r => r.Id == tabId);
            if (rc == null) return "unknown tab";
            rc.Name = name.Trim();
            if (_tabs.TryGet(tabId, out var tab) && tab != null) tab.Name = rc.Name;
        }
        await Task.CompletedTask;
        SaveConfig();
        return null;
    }

    public Task<string?> UpdateUrlAsync(string tabId, string url, CancellationToken ct = default) =>
        UpdateConnectionAsync(tabId, url, null, ct);

    /// <summary>
    /// Меняет адрес вкладки и, если передан, токен — одним действием: новый адрес проверяется новым токеном и
    /// сохраняется вместе с ним. Сохранённый токен на ДРУГОЙ сервер не отправляется никогда, иначе подмена адреса отдала бы
    /// его постороннему: при переезде на другой адрес (хост, порт или схема) без нового токена адрес проверяется БЕЗ ключа,
    /// а старый токен после успешной проверки стирается. Если новый сервер ключ требует, вернётся понятное сообщение (401).
    /// </summary>
    public async Task<string?> UpdateConnectionAsync(string tabId, string url, string? newToken, CancellationToken ct = default)
    {
        var norm = NormalizeUrl(url, out var err);
        if (norm == null) return err;
        string kind, token;
        bool sameOrigin;
        lock (_gate)
        {
            var current = _config.Remotes.FirstOrDefault(r => r.Id == tabId);
            if (current == null) return "unknown tab";
            kind = current.Kind;
            token = current.Token;
            sameOrigin = SameOrigin(current.Url, norm);
        }
        var isSm = RemoteKinds.Normalize(kind) == RemoteKinds.Sm;
        var provided = !string.IsNullOrWhiteSpace(newToken) ? newToken!.Trim() : null;
        if (provided != null && !isSm) return "токен есть только у SM-server";
        var probe = await ProbeKindAsync(norm, kind, provided ?? (isSm && sameOrigin ? token : ""), ct);
        if (!probe.Ok) return probe.Detail;

        RemoteConfig? rc;
        lock (_gate)
        {
            rc = _config.Remotes.FirstOrDefault(r => r.Id == tabId);
            if (rc == null) return "unknown tab";
            rc.Url = norm;
            if (provided != null) rc.Token = provided;
            else if (isSm && !sameOrigin) rc.Token = "";
        }
        await StopTabAsync(tabId);
        lock (_gate) StartLocked(rc);
        SaveConfig();
        AppLog.Info($"remote url changed: tab {tabId} -> {norm}{(provided != null ? " (token replaced)" : "")}");
        return null;
    }

    /// Один и тот же сервер: схема, хост и порт совпадают (путь не важен).
    internal static bool SameOrigin(string a, string b) =>
        Uri.TryCreate(a, UriKind.Absolute, out var ua) && Uri.TryCreate(b, UriKind.Absolute, out var ub) &&
        ua.Scheme == ub.Scheme && string.Equals(ua.IdnHost, ub.IdnHost, StringComparison.OrdinalIgnoreCase) && ua.Port == ub.Port;

    /// <summary>Меняет токен вкладки SM-server (после его смены на сервере). Новый токен проверяется до сохранения.</summary>
    public async Task<string?> UpdateTokenAsync(string tabId, string token, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(token)) return "токен пуст";
        string url;
        lock (_gate)
        {
            var current = _config.Remotes.FirstOrDefault(r => r.Id == tabId);
            if (current == null) return "unknown tab";
            if (RemoteKinds.Normalize(current.Kind) != RemoteKinds.Sm) return "токен есть только у SM-server";
            url = current.Url;
        }
        var probe = await _smProbe(url, token.Trim(), ct);
        if (!probe.Ok) return probe.Detail;

        RemoteConfig? rc;
        lock (_gate)
        {
            rc = _config.Remotes.FirstOrDefault(r => r.Id == tabId);
            if (rc == null) return "unknown tab";
            rc.Token = token.Trim();
        }
        await StopTabAsync(tabId);
        lock (_gate) StartLocked(rc);
        SaveConfig();
        AppLog.Info($"remote token changed: tab {tabId}");
        return null;
    }

    /// Reorders remote tabs to match the given id sequence (local tab is unaffected).
    public void Reorder(IReadOnlyList<string> orderedIds)
    {
        lock (_gate)
        {
            var byId = _config.Remotes.ToDictionary(r => r.Id, r => r);
            var kept = new List<RemoteConfig>();
            foreach (var id in orderedIds)
            {
                if (!byId.TryGetValue(id, out var rc)) continue;
                kept.Add(rc);
                byId.Remove(id);
            }
            kept.AddRange(byId.Values);
            _config.Remotes.Clear();
            _config.Remotes.AddRange(kept);
            _tabs.SetRemoteOrder(kept.Select(r => r.Id).ToList());
        }
        SaveConfig();
    }

    /// Адреса вкладок SM-server (без токенов): по ним поиск в сети помечает уже добавленные серверы.
    public IReadOnlyList<string> SmUrls()
    {
        lock (_gate)
            return _config.Remotes.Where(r => RemoteKinds.Normalize(r.Kind) == RemoteKinds.Sm).Select(r => r.Url).ToList();
    }

    public string? UrlOf(string tabId)
    {
        lock (_gate) return _config.Remotes.FirstOrDefault(r => r.Id == tabId)?.Url;
    }

    public async Task<SmartReport?> ReadSmart(string tabId, string diskId, CancellationToken ct)
    {
        string url, token;
        lock (_gate)
        {
            var remote = _config.Remotes.FirstOrDefault(r => r.Id == tabId);
            if (remote is null || RemoteKinds.Normalize(remote.Kind) != RemoteKinds.Sm) return null;
            (url, token) = (remote.Url, remote.Token);
        }
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get,
                new Uri(new Uri(url), "/api/v1/storage/" + Uri.EscapeDataString(diskId) + "/smart"));
            if (!string.IsNullOrEmpty(token)) request.Headers.Authorization = new("Bearer", token);
            using var response = await SmartHttp.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode) return null;
            var report = await response.Content.ReadFromJsonAsync<SmartReport>(SmProtocol.Json, ct);
            return report?.DiskId == diskId ? report : null;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or FormatException) { return null; }
    }

    /// Тип удалённой вкладки ("sm" / "lhm"); токен наружу не отдаётся нигде.
    public string? KindOf(string tabId)
    {
        lock (_gate)
        {
            var rc = _config.Remotes.FirstOrDefault(r => r.Id == tabId);
            return rc == null ? null : RemoteKinds.Normalize(rc.Kind);
        }
    }

    // ---------------- internals ----------------

    private void StartLocked(RemoteConfig rc)
    {
        var tab = _tabs.GetOrCreateRemote(rc.Id, rc.Name);
        tab.Name = string.IsNullOrWhiteSpace(rc.Name) ? tab.Name : rc.Name;
        var svc = new RemoteCollectorService(tab, _broadcast, rc, Alerts);
        _running[tab.Id] = svc;
        _ = svc.StartAsync(CancellationToken.None);
    }

    private async Task StopTabAsync(string tabId)
    {
        RemoteCollectorService? svc;
        lock (_gate) _running.Remove(tabId, out svc);
        if (svc == null) return;
        try { await svc.StopAsync(new CancellationTokenSource(TimeSpan.FromSeconds(5)).Token); }
        catch (Exception ex) { AppLog.Warn($"remote collector '{tabId}' stop failed: {ex.Message}"); }
        svc.Dispose();
    }

    private string NextId() => NextRemoteId(_config.Remotes);

    internal static string NextRemoteId(IReadOnlyList<RemoteConfig> existing, int skipIndex = -1)
    {
        int max = 0;
        for (int i = 0; i < existing.Count; i++)
        {
            if (i == skipIndex) continue;
            var m = System.Text.RegularExpressions.Regex.Match(existing[i].Id ?? "", @"^remote-(\d+)$");
            if (m.Success && int.TryParse(m.Groups[1].Value, out var n)) max = Math.Max(max, n);
        }
        return $"remote-{max + 1}";
    }

    private void SaveConfig()
    {
        if (string.IsNullOrEmpty(_runtime.ConfigPath)) return;
        ConfigService.Save(_runtime.ConfigPath, _config);
    }

    internal static string? NormalizeUrl(string? url, out string error)
    {
        error = "";
        var s = (url ?? "").Trim();
        if (s.Length == 0) { error = "url is empty"; return null; }
        if (!s.Contains("://")) s = "http://" + s;
        if (!Uri.TryCreate(s, UriKind.Absolute, out var uri) ||
            (uri.Scheme != "http" && uri.Scheme != "https") ||
            string.IsNullOrEmpty(uri.Host))
        {
            error = "invalid url";
            return null;
        }
        return uri.ToString().TrimEnd('/');
    }

    /// Checks that {url}/data.json responds with LHM-shaped JSON within 4 seconds.
    public static async Task<ProbeResult> ProbeAsync(string baseUrl, CancellationToken ct)
    {
        try
        {
            using var http = RemoteLhmSource.CreateClient();
            using var resp = await RemoteLhmSource.GetFollowingSameHostAsync(http, new Uri(baseUrl + "/data.json"), ct);
            if (!resp.IsSuccessStatusCode)
                return new ProbeResult(false, $"HTTP {(int)resp.StatusCode}");
            var body = await resp.Content.ReadAsStringAsync(ct);
            if (!body.Contains("Children"))
                return new ProbeResult(false, "ответ не похож на LHM /data.json (нет Children)");
            return new ProbeResult(true, "ok");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new ProbeResult(false, "таймаут 4 с");
        }
        catch (Exception ex)
        {
            return new ProbeResult(false, $"{ex.GetType().Name}: {ex.Message}");
        }
    }
}

public sealed record ProbeResult(bool Ok, string Detail);
