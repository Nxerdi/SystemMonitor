using System.Text.Json;
using System.Text.RegularExpressions;
using SystemMonitor.Api;

namespace SystemMonitor.Central;

public sealed record TelegramConfig(bool Enabled, string Token, long ChatId, string ProblemTemplate = "{message}", string RecoveryTemplate = "{message}", string ReminderTemplate = "{message}");
public sealed record TelegramUpdate(bool Enabled, long ChatId, string ProblemTemplate, string RecoveryTemplate, string ReminderTemplate, string? Token = null);

public sealed class TelegramSettings
{
    private readonly object _gate = new();
    private readonly string _path;
    public TelegramConfig Value { get; private set; }
    public TelegramSettings(CentralSettingsStore central) : this(
        Environment.GetEnvironmentVariable("SM_TELEGRAM_CONFIG") ?? Path.Combine(Path.GetDirectoryName(Environment.GetEnvironmentVariable("SM_CENTRAL_CONFIG") ?? "/etc/systemmonitor/central.json")!, "telegram.json"),
        Environment.GetEnvironmentVariable("SM_TELEGRAM_TOKEN_FILE") ?? "/etc/systemmonitor/telegram.token", central.Value) { }

    public TelegramSettings(string path, string legacyTokenPath, CentralSettings legacy)
    {
        _path = path;
        if (File.Exists(path)) Value = JsonSerializer.Deserialize<TelegramConfig>(File.ReadAllText(path), JsonOpts.Default) ?? throw new InvalidDataException("Некорректные настройки Telegram.");
        else
        {
            Value = new(legacy.TelegramEnabled, File.Exists(legacyTokenPath) ? File.ReadAllText(legacyTokenPath).Trim() : "", legacy.ChatId);
            IntegrationSetup.Save(_path, Value);
        }
    }

    public object Public() { var v = Value; return new { v.Enabled, v.ChatId, v.ProblemTemplate, v.RecoveryTemplate, v.ReminderTemplate, configured = v.Token.Length > 0 }; }
    public void SetEnabled(bool enabled)
    {
        lock (_gate)
        {
            var next = Value with { Enabled = enabled };
            IntegrationSetup.Save(_path, next);
            Value = next;
        }
    }
    public void Update(TelegramUpdate req)
    {
        lock (_gate)
        {
            string token = string.IsNullOrWhiteSpace(req.Token) ? Value.Token : req.Token.Trim();
            if (token.Length > 0 && !Regex.IsMatch(token, @"\A[0-9]{5,20}:[A-Za-z0-9_-]{20,100}\z")) throw new ArgumentException("Неверный формат токена бота.");
            if (req.ChatId == 0 || req.ChatId is < -4_503_599_627_370_495 or > 4_503_599_627_370_495) throw new ArgumentException("Укажите числовой Chat ID получателя.");
            foreach (string template in new[] { req.ProblemTemplate, req.RecoveryTemplate, req.ReminderTemplate }) ValidateTemplate(template);
            if (req.Enabled && token.Length == 0) throw new ArgumentException("Введите токен бота перед включением уведомлений.");
            var next = new TelegramConfig(req.Enabled, token, req.ChatId, req.ProblemTemplate, req.RecoveryTemplate, req.ReminderTemplate);
            IntegrationSetup.Save(_path, next);
            Value = next;
        }
    }

    public static void ValidateTemplate(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 2000) throw new ArgumentException("Шаблон должен содержать от 1 до 2000 символов.");
        string stripped = Regex.Replace(text, @"\{(message|host|ip|title|id|status)\}", "");
        if (stripped.Contains('{') || stripped.Contains('}')) throw new ArgumentException("Подстановки: {message}, {host}, {ip}, {title}, {id}, {status}.");
    }

    public static string Render(TelegramConfig cfg, DeliveryRow row)
    {
        string status = row.Kind == "resolve" ? "Исправлено" : row.Kind.StartsWith("reminder:") ? "Напоминание" : "Проблема";
        string template = row.Kind == "resolve" ? cfg.RecoveryTemplate : row.Kind.StartsWith("reminder:") ? cfg.ReminderTemplate : cfg.ProblemTemplate;
        string text = Regex.Replace(template, @"\{(message|host|ip|title|id|status)\}", match => match.Groups[1].Value switch
        {
            "message" => row.Text, "host" => row.Host, "ip" => row.Ip, "title" => row.Title,
            "id" => row.IncidentId.ToString(System.Globalization.CultureInfo.InvariantCulture), _ => status
        });
        // Telegram limits text to 4096 characters; don't split a UTF-16 surrogate pair.
        if (text.Length > 4096) text = text[..(char.IsHighSurrogate(text[4095]) ? 4095 : 4096)];
        return text;
    }

    public async Task<string> Check(CancellationToken ct)
    {
        var cfg = Value;
        if (cfg.Token.Length == 0) throw new ArgumentException("Токен бота не задан.");
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        try
        {
            using var response = await http.GetAsync("https://api.telegram.org/bot" + cfg.Token + "/getMe", ct);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            if (!response.IsSuccessStatusCode || !json.RootElement.TryGetProperty("ok", out var ok) || !ok.GetBoolean()) throw new ArgumentException("Telegram отклонил токен бота.");
            return json.RootElement.GetProperty("result").GetProperty("username").GetString() ?? "бот";
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        { throw new ArgumentException("Нет ответа Telegram. Проверьте доступ к api.telegram.org."); }
    }
}
