using SystemMonitor.Configuration;

namespace SystemMonitor.Services;

/// Что движок велит сделать с правилом на этом тике.
public enum AlertAction
{
    /// Ничего не изменилось.
    None,
    /// Тревога только что возникла.
    Fire,
    /// Тревога держится, пора повторить сигнал.
    Repeat,
    /// Условие ушло — тревога снята.
    Clear
}

/// <summary>Состояние одного правила между тиками. Изменяется только внутри AlertEngine.Step.</summary>
public sealed class AlertRuleState
{
    public bool Active { get; set; }
    /// Момент, когда впервые выполнилось условие перехода (взвода или снятия); null — кандидата нет.
    public long? PendingSince { get; set; }
    /// Когда тревога стала активной.
    public long ActivatedAt { get; set; }
    /// Когда в последний раз давали сигнал (Fire или Repeat).
    public long LastFiredAt { get; set; }
    /// Последнее прочитанное значение метрики.
    public double? Value { get; set; }
}

/// <summary>
/// Состояние тревоги считается без таймеров и потоков: чистая функция от
/// (правило, состояние, значение, время). Такой движок легко проверять тестами
/// и он одинаково работает для локальной и удалённых вкладок.
/// </summary>
public static class AlertEngine
{
    /// Условие тревоги выполнено. null (сенсор молчит) — не выполнено.
    public static bool Matches(AlertRule rule, double? value)
    {
        if (value is not { } v || double.IsNaN(v)) return false;
        return AlertCondition.Normalize(rule.Condition) == AlertCondition.Below
            ? v <= rule.Threshold
            : v >= rule.Threshold;
    }

    /// <summary>
    /// Условие снятия — порог с гистерезисом, чтобы значение, дрожащее вокруг порога,
    /// не устраивало серию «сработало — снялось». null трактуем как снятие: сенсор
    /// пропал, держать тревогу не на чем.
    /// </summary>
    public static bool Cleared(AlertRule rule, double? value)
    {
        if (value is not { } v || double.IsNaN(v)) return true;
        var h = Math.Max(0, rule.Hysteresis);
        return AlertCondition.Normalize(rule.Condition) == AlertCondition.Below
            ? v >= rule.Threshold + h
            : v <= rule.Threshold - h;
    }

    /// <summary>Продвигает состояние правила на один тик и говорит, что делать.</summary>
    public static AlertAction Step(AlertRule rule, AlertRuleState state, double? value, long now)
    {
        state.Value = value;

        if (!rule.Enabled)
        {
            var wasActive = state.Active;
            Reset(state);
            return wasActive ? AlertAction.Clear : AlertAction.None;
        }

        var hold = Math.Max(0, rule.ForSeconds);

        if (!state.Active)
        {
            if (!Matches(rule, value))
            {
                state.PendingSince = null;
                return AlertAction.None;
            }
            state.PendingSince ??= now;
            if (now - state.PendingSince.Value < hold) return AlertAction.None;

            state.Active = true;
            state.ActivatedAt = now;
            state.LastFiredAt = now;
            state.PendingSince = null;
            return AlertAction.Fire;
        }

        if (Cleared(rule, value))
        {
            state.PendingSince ??= now;
            if (now - state.PendingSince.Value < hold) return AlertAction.None;

            Reset(state);
            return AlertAction.Clear;
        }

        state.PendingSince = null;
        if (rule.RepeatSeconds > 0 && now - state.LastFiredAt >= rule.RepeatSeconds)
        {
            state.LastFiredAt = now;
            return AlertAction.Repeat;
        }
        return AlertAction.None;
    }

    private static void Reset(AlertRuleState state)
    {
        state.Active = false;
        state.PendingSince = null;
        state.ActivatedAt = 0;
        state.LastFiredAt = 0;
    }

    /// Правило относится к вкладке: "*" — к любой, иначе точное совпадение id.
    public static bool AppliesTo(AlertRule rule, string tabId) =>
        string.IsNullOrWhiteSpace(rule.Tab) ||
        rule.Tab == "*" ||
        string.Equals(rule.Tab, tabId, StringComparison.OrdinalIgnoreCase);
}
