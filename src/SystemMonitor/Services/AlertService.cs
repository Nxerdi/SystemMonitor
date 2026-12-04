using System.Globalization;
using SystemMonitor.Configuration;
using SystemMonitor.Models;
using SystemMonitor.Monitoring;

namespace SystemMonitor.Services;

/// <summary>
/// Проверяет правила тревог на каждом тике любого сборщика (локального и удалённых),
/// хранит состояние правил и журнал событий, дёргает звук и подписчиков
/// (трей — всплывашка, WebSocket — фронтенд).
/// </summary>
public sealed class AlertService
{
    private const int EventLogSize = 100;
    private static long _nextEventId;

    private readonly AppConfig _config;
    private readonly RuntimeInfo _runtime;
    private readonly object _gate = new();
    private readonly Dictionary<string, AlertRuleState> _states = new(StringComparer.OrdinalIgnoreCase);
    /// Последнее «горящее» событие каждой активной тревоги — журнал может провернуться.
    private readonly Dictionary<string, AlertEvent> _active = new(StringComparer.OrdinalIgnoreCase);
    private readonly Queue<AlertEvent> _events = new();

    /// Событие для трея и рассылки по WebSocket.
    public event Action<AlertEvent>? Raised;

    public AlertService(AppConfig config, RuntimeInfo runtime)
    {
        _config = config;
        _runtime = runtime;
    }

    public AlertsConfig Settings => _config.Alerts;

    // ---------- вычисление ----------

    /// Один тик одной вкладки. Ничего не бросает наружу: сборщик важнее тревог.
    public void Evaluate(string tabId, string tabName, SystemSnapshot snap)
    {
        try
        {
            if (!_config.Alerts.Enabled) return;
            var now = snap.Timestamp > 0 ? snap.Timestamp : DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var values = MetricKeys.Values(snap);

            List<AlertRule> rules;
            lock (_gate) rules = _config.Alerts.Rules.Where(r => AlertEngine.AppliesTo(r, tabId)).ToList();

            var fired = new List<(AlertEvent Event, AlertRule Rule, bool Sound)>();
            lock (_gate)
            {
                foreach (var rule in rules)
                {
                    var key = StateKey(tabId, rule.Id);
                    if (!_states.TryGetValue(key, out var state))
                        _states[key] = state = new AlertRuleState();

                    values.TryGetValue(rule.Metric, out var value);
                    var action = AlertEngine.Step(rule, state, value, now);
                    if (action == AlertAction.None) continue;

                    var ev = BuildEvent(rule, snap, tabId, tabName, value, action, now);
                    if (action == AlertAction.Clear) _active.Remove(key); else _active[key] = ev;
                    Log(ev);
                    fired.Add((ev, rule, action != AlertAction.Clear && rule.Sound && _config.Alerts.Sound));
                }
            }

            // звук и подписчики — уже вне лока, чтобы не держать сборщик
            foreach (var (ev, _, sound) in fired)
            {
                if (sound && AlertSound.Supported) PlaySound(RuleSoundFile(ev.RuleId));
                Raised?.Invoke(ev);
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("alert evaluation failed", ex);
        }
    }

    private string? RuleSoundFile(string ruleId)
    {
        lock (_gate)
        {
            var file = _config.Alerts.Rules.FirstOrDefault(r => r.Id == ruleId)?.SoundFile;
            return string.IsNullOrWhiteSpace(file) ? null : file;
        }
    }

    private static string StateKey(string tabId, string ruleId) => $"{tabId}|{ruleId}";

    private static AlertEvent BuildEvent(AlertRule rule, SystemSnapshot snap, string tabId, string tabName,
                                         double? value, AlertAction action, long now)
    {
        var label = MetricKeys.Label(snap, rule.Metric);
        var unit = Units.ForMetricKey(rule.Metric);
        var state = action switch
        {
            AlertAction.Clear => "cleared",
            AlertAction.Repeat => "repeat",
            _ => "fired"
        };
        var name = string.IsNullOrWhiteSpace(rule.Name) ? label : rule.Name;
        var sign = AlertCondition.Normalize(rule.Condition) == AlertCondition.Below ? "ниже" : "выше";
        var text = state == "cleared"
            ? $"{name}: норма ({label} {Num(value, unit)})"
            : $"{name}: {label} {Num(value, unit)} — {sign} порога {Num(rule.Threshold, unit)}";

        return new AlertEvent
        {
            Id = Interlocked.Increment(ref _nextEventId),
            RuleId = rule.Id,
            Name = name,
            Tab = tabId,
            TabName = tabName,
            Metric = rule.Metric,
            MetricLabel = label,
            Unit = unit,
            Condition = AlertCondition.Normalize(rule.Condition),
            Threshold = rule.Threshold,
            Value = value,
            Notify = rule.Notify,
            State = state,
            Timestamp = now,
            Text = text
        };
    }

    private static string Num(double? value, string unit)
    {
        if (value is not { } v) return "N/A";
        var text = Math.Abs(v) >= 100 ? v.ToString("0", CultureInfo.InvariantCulture)
                                      : v.ToString("0.#", CultureInfo.InvariantCulture);
        return string.IsNullOrEmpty(unit) ? text : $"{text} {unit}";
    }

    private void Log(AlertEvent ev)
    {
        _events.Enqueue(ev);
        while (_events.Count > EventLogSize) _events.Dequeue();
        AppLog.Info($"alert[{ev.State}] {ev.Tab}: {ev.Text}");
    }

    // ---------- чтение состояния ----------

    public IReadOnlyList<AlertEvent> RecentEvents()
    {
        lock (_gate) return _events.Reverse().ToList();
    }

    /// Активные тревоги — то, что рисуется баннером в шапке дашборда.
    public IReadOnlyList<AlertEvent> Active()
    {
        lock (_gate) return _active.Values.OrderBy(e => e.Timestamp).ToList();
    }

    private static string RuleIdOf(string stateKey) => stateKey[(stateKey.IndexOf('|') + 1)..];

    public bool IsActive(string tabId, string ruleId)
    {
        lock (_gate) return _states.TryGetValue(StateKey(tabId, ruleId), out var s) && s.Active;
    }

    public List<AlertRule> Rules()
    {
        lock (_gate) return _config.Alerts.Rules.ToList();
    }

    // ---------- редактирование ----------

    /// Создаёт или обновляет правило. Возвращает (правило, ошибка).
    public (AlertRule? Rule, string? Error) Upsert(AlertRule incoming)
    {
        if (string.IsNullOrWhiteSpace(incoming.Metric)) return (null, "metric is required");
        if (double.IsNaN(incoming.Threshold) || double.IsInfinity(incoming.Threshold))
            return (null, "threshold must be a number");

        lock (_gate)
        {
            var rule = _config.Alerts.Rules.FirstOrDefault(r => r.Id == incoming.Id);
            if (rule == null)
            {
                rule = new AlertRule { Id = NextId(_config.Alerts.Rules, incoming.Metric) };
                _config.Alerts.Rules.Add(rule);
            }
            Apply(incoming, rule);
            // изменённое правило начинает считаться заново
            foreach (var key in _states.Keys.Where(k => RuleIdOf(k) == rule.Id).ToList())
                { _states.Remove(key); _active.Remove(key); }
            Normalize(rule);
            Persist();
            return (rule, null);
        }
    }

    private static void Apply(AlertRule from, AlertRule to)
    {
        to.Enabled = from.Enabled;
        to.Name = from.Name?.Trim() ?? "";
        to.Tab = string.IsNullOrWhiteSpace(from.Tab) ? TabRegistry.LocalTabId : from.Tab.Trim();
        to.Metric = from.Metric.Trim();
        to.Condition = AlertCondition.Normalize(from.Condition);
        to.Threshold = from.Threshold;
        to.ForSeconds = from.ForSeconds;
        to.Hysteresis = from.Hysteresis;
        to.Sound = from.Sound;
        to.SoundFile = from.SoundFile?.Trim() ?? "";
        to.Notify = from.Notify;
        to.RepeatSeconds = from.RepeatSeconds;
    }

    public bool Remove(string id)
    {
        lock (_gate)
        {
            var rule = _config.Alerts.Rules.FirstOrDefault(r => r.Id == id);
            if (rule == null) return false;
            _config.Alerts.Rules.Remove(rule);
            foreach (var key in _states.Keys.Where(k => RuleIdOf(k) == id).ToList())
                { _states.Remove(key); _active.Remove(key); }
            Persist();
            return true;
        }
    }

    public void UpdateSettings(bool? enabled, bool? sound)
    {
        lock (_gate)
        {
            if (enabled is { } e)
            {
                _config.Alerts.Enabled = e;
                if (!e) { _states.Clear(); _active.Clear(); }
            }
            if (sound is { } s) _config.Alerts.Sound = s;
            Persist();
        }
    }

    // Windows-реализация AlertSound помечена SupportedOSPlatform, Linux-сборка подменяет класс; проверка Supported — выше по стеку
#pragma warning disable CA1416
    private static void PlaySound(string? file) => AlertSound.Play(file);
#pragma warning restore CA1416

    /// Проверка звука из UI и трея — тот же путь, что у настоящей тревоги.
    public void TestSound(string? file = null)
    {
        if (AlertSound.Supported) PlaySound(file);
    }

    private void Persist()
    {
        if (string.IsNullOrEmpty(_runtime.ConfigPath)) return;
        ConfigService.Save(_runtime.ConfigPath, _config);
    }

    /// Уникальный человекочитаемый id вида "cpu-temperature-2".
    internal static string NextId(IEnumerable<AlertRule> existing, string metric)
    {
        var used = new HashSet<string>(existing.Select(r => r.Id), StringComparer.OrdinalIgnoreCase);
        var baseId = HistoryStore.KeySuffix(metric).Trim('-');
        if (baseId.Length == 0) baseId = "rule";
        if (used.Add(baseId)) return baseId;
        for (var i = 2; ; i++)
        {
            var candidate = $"{baseId}-{i}";
            if (!used.Contains(candidate)) return candidate;
        }
    }

    /// Границы значений — те же и при загрузке config.json, и при правке из UI.
    internal static void Normalize(AlertRule rule)
    {
        rule.Id = string.IsNullOrWhiteSpace(rule.Id) ? "rule" : rule.Id.Trim();
        rule.Metric = rule.Metric?.Trim() ?? "";
        rule.Tab = string.IsNullOrWhiteSpace(rule.Tab) ? TabRegistry.LocalTabId : rule.Tab.Trim();
        rule.Condition = AlertCondition.Normalize(rule.Condition);
        rule.Name = rule.Name?.Trim() ?? "";
        rule.SoundFile = rule.SoundFile?.Trim() ?? "";
        rule.ForSeconds = Math.Clamp(rule.ForSeconds, 0, 3600);
        rule.RepeatSeconds = rule.RepeatSeconds <= 0 ? 0 : Math.Clamp(rule.RepeatSeconds, 5, 86400);
        rule.Hysteresis = double.IsFinite(rule.Hysteresis) ? Math.Clamp(rule.Hysteresis, 0, 1e6) : 0;
        if (!double.IsFinite(rule.Threshold)) rule.Threshold = 0;
    }
}
