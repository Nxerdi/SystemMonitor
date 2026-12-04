using System.Text.Json.Nodes;
using SystemMonitor.Configuration;

namespace SystemMonitor.Services;

/// <summary>
/// Пресеты панели: именованные раскладки плиток в <c>config.json</c>. Сервер не понимает, что такое плитка, поэтому проверяет
/// только форму и размеры (число, имя, тип полей, длина строк); осмысленность каждой плитки проверяет интерфейс при применении.
/// Имена различаются без учёта регистра: «Игры» и «игры» — один пресет.
/// </summary>
public sealed class PresetStore
{
    public const int MaxPresets = 30;
    public const int MaxNameLength = 60;
    public const int MaxWidgets = 200;
    private const int MaxStringLength = 120;

    private readonly AppConfig _config;
    private readonly RuntimeInfo _runtime;
    private readonly Func<DateTimeOffset> _clock;
    private readonly object _gate = new();

    public PresetStore(AppConfig config, RuntimeInfo runtime, Func<DateTimeOffset>? clock = null)
    {
        _config = config;
        _runtime = runtime;
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    /// <summary>Снимок списка (копии записей): порядок — как сохранены, новые в конце.</summary>
    public IReadOnlyList<DashboardPreset> List()
    {
        lock (_gate)
            return _config.Presets.Select(p => new DashboardPreset { Name = p.Name, SavedAt = p.SavedAt, Widgets = (JsonArray)p.Widgets.DeepClone() }).ToList();
    }

    /// <summary>Создаёт пресет или заменяет одноимённый. Возвращает текст ошибки либо null.</summary>
    public string? Save(string? name, JsonArray? widgets)
    {
        var nameError = ValidateName(name, out var clean);
        if (nameError != null) return nameError;
        var widgetsError = ValidateWidgets(widgets);
        if (widgetsError != null) return widgetsError;

        lock (_gate)
        {
            var existing = Find(clean);
            if (existing == null && _config.Presets.Count >= MaxPresets)
                return $"Слишком много пресетов (не больше {MaxPresets}): удалите ненужные.";
            var body = (JsonArray)widgets!.DeepClone();
            if (existing != null)
            {
                existing.Name = clean;
                existing.Widgets = body;
                existing.SavedAt = _clock().ToUnixTimeSeconds();
            }
            else
            {
                _config.Presets.Add(new DashboardPreset { Name = clean, Widgets = body, SavedAt = _clock().ToUnixTimeSeconds() });
            }
            Persist();
            return null;
        }
    }

    public bool Delete(string? name)
    {
        lock (_gate)
        {
            var existing = Find((name ?? "").Trim());
            if (existing == null) return false;
            _config.Presets.Remove(existing);
            Persist();
            return true;
        }
    }

    /// <summary>Переименование. Одинаковое имя с другим регистром («игры» → «Игры») разрешено, чужое имя — нет.</summary>
    public string? Rename(string? from, string? to)
    {
        var nameError = ValidateName(to, out var clean);
        if (nameError != null) return nameError;
        lock (_gate)
        {
            var existing = Find((from ?? "").Trim());
            if (existing == null) return "Пресет не найден.";
            var clash = Find(clean);
            if (clash != null && !ReferenceEquals(clash, existing)) return $"Пресет «{clean}» уже есть.";
            existing.Name = clean;
            Persist();
            return null;
        }
    }

    // ---------- проверки ----------

    public static string? ValidateName(string? name, out string clean)
    {
        clean = (name ?? "").Trim();
        if (clean.Length == 0) return "Введите название пресета.";
        if (clean.Length > MaxNameLength) return $"Название длиннее {MaxNameLength} символов.";
        if (clean.Any(char.IsControl)) return "В названии не должно быть управляющих символов.";
        return null;
    }

    /// <summary>Форма раскладки: массив до 200 объектов с id и type (строки), числами x, y, w, h и необязательной строкой tab.</summary>
    public static string? ValidateWidgets(JsonArray? widgets)
    {
        if (widgets == null) return "В пресете нет раскладки.";
        if (widgets.Count == 0) return "Раскладка пуста: сохранять нечего.";
        if (widgets.Count > MaxWidgets) return $"Слишком много плиток (не больше {MaxWidgets}).";
        foreach (var node in widgets)
        {
            if (node is not JsonObject o) return "Раскладка повреждена: плитка не объект.";
            if (!IsText(o["id"]) || !IsText(o["type"])) return "Раскладка повреждена: у плитки нет id или типа.";
            foreach (var key in new[] { "x", "y", "w", "h" })
                if (!IsNumber(o[key])) return "Раскладка повреждена: размеры и позиция плитки должны быть числами.";
            if (o["tab"] != null && !IsText(o["tab"])) return "Раскладка повреждена: tab должен быть строкой.";
        }
        return null;
    }

    private static bool IsText(JsonNode? n) =>
        n is JsonValue v && v.TryGetValue<string>(out var s) && s.Length is > 0 and <= MaxStringLength;

    private static bool IsNumber(JsonNode? n)
    {
        // число, пришедшее из запроса, и число, созданное в коде, хранятся по-разному: смотрим на вид значения и его JSON-запись
        if (n is not JsonValue v || v.GetValueKind() != System.Text.Json.JsonValueKind.Number) return false;
        return double.TryParse(v.ToJsonString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d)
               && double.IsFinite(d) && Math.Abs(d) < 1e7;
    }

    private DashboardPreset? Find(string name) =>
        _config.Presets.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

    private void Persist()
    {
        if (string.IsNullOrEmpty(_runtime.ConfigPath)) return;
        ConfigService.Save(_runtime.ConfigPath, _config);
    }
}
