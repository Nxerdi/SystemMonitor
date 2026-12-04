using System.Text.Encodings.Web;
using System.Text.Json;
using SystemMonitor.Services;

namespace SystemMonitor.Configuration;

public static class ConfigService
{
    public static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        // config.json правят руками: кириллица должна остаться читаемой, а не escape-последовательностями
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    // Save зовут тревоги, remote-вкладки, API и трей — каждый под своим замком, поэтому запись сериализуем здесь
    private static readonly object SaveGate = new();

    public static AppConfig Load(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                var def = new AppConfig();
                def.Alerts.Rules = AlertsConfig.Defaults();
                Save(path, def);
                AppLog.Info($"config not found, created default: {path}");
                return def;
            }

            var json = File.ReadAllText(path);
            var cfg = JsonSerializer.Deserialize<AppConfig>(json, JsonOpts) ?? new AppConfig();
            // секции alerts нет вообще (конфиг от прежней версии) — подкладываем правила по умолчанию;
            // пустой список правил, оставленный пользователем, при этом уважаем
            if (!HasSection(json, "alerts")) cfg.Alerts.Rules = AlertsConfig.Defaults();
            Normalize(cfg);
            return cfg;
        }
        catch (JsonException ex)
        {
            // битый JSON: оригинал сохраняем как .bad, иначе следующий Save затёр бы его значениями по умолчанию
            try { File.Copy(path, path + ".bad", overwrite: true); } catch { }
            AppLog.Error($"config is not valid JSON, original kept as {path}.bad, using defaults", ex);
            return new AppConfig();
        }
        catch (Exception ex)
        {
            AppLog.Error("failed to load config, using defaults", ex);
            return new AppConfig();
        }
    }

    public static void Save(string path, AppConfig cfg)
    {
        lock (SaveGate)
        {
            var tmp = path + ".tmp";
            try
            {
                var dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                // пишем во временный файл и подменяем целиком: обрыв посреди записи не оставит обрезанный config.json
                File.WriteAllText(tmp, JsonSerializer.Serialize(cfg, JsonOpts));
                // в config.json лежат токены SM-вкладок: на Linux/macOS читать файл должен только владелец
                if (!OperatingSystem.IsWindows())
                    File.SetUnixFileMode(tmp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                // прежняя версия остаётся рядом как config.json.bak
                if (File.Exists(path))
                    File.Replace(tmp, path, path + ".bak");
                else
                    File.Move(tmp, path);
            }
            catch (Exception ex)
            {
                AppLog.Warn($"cannot write config {path}: {ex.Message}");
                try { File.Delete(tmp); } catch { }
            }
        }
    }

    internal static bool HasSection(string json, string name)
    {
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            });
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return false;
            foreach (var prop in doc.RootElement.EnumerateObject())
                if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
        catch { return false; }
    }

    private static void Normalize(AppConfig cfg)
    {
        cfg.Server.Host = string.IsNullOrWhiteSpace(cfg.Server.Host) ? "127.0.0.1" : cfg.Server.Host.Trim();
        cfg.Server.Port = Math.Clamp(cfg.Server.Port, 1, 65535);
        cfg.Collector.RefreshIntervalMs = Math.Clamp(cfg.Collector.RefreshIntervalMs, 100, 60000);
        cfg.History.DurationMinutes = Math.Clamp(cfg.History.DurationMinutes, 1, 1440);
        cfg.History.MaxPointsPerMetric = Math.Clamp(cfg.History.MaxPointsPerMetric, 60, 200000);
        cfg.Dashboard.DefaultWindowMinutes = Math.Clamp(cfg.Dashboard.DefaultWindowMinutes, 1, cfg.History.DurationMinutes);
        if (cfg.Thresholds.Temperature.Warning > cfg.Thresholds.Temperature.Critical)
            (cfg.Thresholds.Temperature.Warning, cfg.Thresholds.Temperature.Critical) =
                (cfg.Thresholds.Temperature.Critical, cfg.Thresholds.Temperature.Warning);
        if (cfg.Thresholds.Load.Warning > cfg.Thresholds.Load.Critical)
            (cfg.Thresholds.Load.Warning, cfg.Thresholds.Load.Critical) =
                (cfg.Thresholds.Load.Critical, cfg.Thresholds.Load.Warning);

        // правила тревог: уникальные id и разумные границы (файл правят руками)
        var usedRuleIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rule in cfg.Alerts.Rules)
        {
            Services.AlertService.Normalize(rule);
            if (rule.Id.Length == 0 || rule.Id == "rule" || !usedRuleIds.Add(rule.Id))
                rule.Id = Services.AlertService.NextId(cfg.Alerts.Rules.Where(r => !ReferenceEquals(r, rule)), rule.Metric);
            usedRuleIds.Add(rule.Id);
        }

        // ensure stable unique remote tab ids
        var usedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < cfg.Remotes.Count; i++)
        {
            var rc = cfg.Remotes[i];
            if (string.IsNullOrWhiteSpace(rc.Id) || !usedIds.Add(rc.Id))
            {
                var id = RemoteManagerService.NextRemoteId(cfg.Remotes, i);
                rc.Id = id;
            }
            usedIds.Add(rc.Id);
            rc.Name = rc.Name?.Trim() ?? "";
            rc.Url = rc.Url?.Trim() ?? "";
        }
    }
}
