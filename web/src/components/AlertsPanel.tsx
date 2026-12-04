import { useEffect, useState } from 'react';
import { store } from '../store';
import { timeLabel } from '../format';
import { Badge } from './ui';
import type { AlertEventDto, AlertRuleDto, MetricInfoDto } from '../types';

const EMPTY_RULE: Partial<AlertRuleDto> = {
  id: '',
  enabled: true,
  name: '',
  tab: 'local',
  metric: 'cpu.temperature',
  condition: 'above',
  threshold: 90,
  for_seconds: 5,
  hysteresis: 3,
  sound: true,
  sound_file: '',
  notify: true,
  repeat_seconds: 60
};

/** Виджет дашборда: та же начинка, что и в окне настроек. */
export function AlertsPanel() {
  return <AlertsSection />;
}

/**
 * Правила тревог: список, редактор, журнал срабатываний.
 * Живёт и как виджет сетки, и внутри окна настроек — отсюда параметр showLog.
 */
export function AlertsSection({ showLog = true }: { showLog?: boolean }) {
  const [draft, setDraft] = useState<Partial<AlertRuleDto> | null>(null);
  const [error, setError] = useState<string | null>(null);
  const alerts = store.alerts;

  useEffect(() => { if (!store.alerts) void store.loadAlerts(); }, []);

  if (!alerts) return <div className="chart-empty">загрузка правил…</div>;

  const save = async (rule: Partial<AlertRuleDto>) => {
    const res = await store.saveAlertRule(rule);
    if (res.ok) { setDraft(null); setError(null); }
    else setError(res.error ?? 'не удалось сохранить');
  };

  return (
    <section className="card card-alerts">
      <div className="card-head">
        <h2>ТРЕВОГИ</h2>
        <div className="alerts-switches">
          <label className="chk" title="главный выключатель: правила перестают проверяться">
            <input
              type="checkbox"
              checked={alerts.enabled}
              onChange={e => store.setAlertSettings({ enabled: e.target.checked })}
            />
            включены
          </label>
          <label className="chk" title="общий mute: правила работают, звук молчит">
            <input
              type="checkbox"
              checked={alerts.sound}
              disabled={!alerts.enabled}
              onChange={e => store.setAlertSettings({ sound: e.target.checked })}
            />
            звук
          </label>
          <button className="btn btn-sm" onClick={() => store.testAlertSound()} title="проиграть сигнал сейчас">
            ♪ Прослушать
          </button>
          <button className="btn btn-sm" onClick={() => { setDraft({ ...EMPTY_RULE }); setError(null); }}>
            + правило
          </button>
        </div>
      </div>

      {!alerts.sound_supported && (
        <div className="smart-note">звук доступен только под Windows; правила и журнал работают везде</div>
      )}

      {alerts.active.length > 0 && (
        <div className="alerts-active">
          {alerts.active.map(a => (
            <div className="alert-active-row" key={`${a.tab}|${a.rule_id}`}>
              <Badge tone="bad">СЕЙЧАС</Badge>
              <span>{a.text}</span>
              <span className="alert-time">{a.tab_name || a.tab} · {timeLabel(a.timestamp)}</span>
            </div>
          ))}
        </div>
      )}

      {draft && (
        <RuleEditor
          rule={draft}
          metrics={alerts.metrics}
          error={error}
          onChange={setDraft}
          onCancel={() => { setDraft(null); setError(null); }}
          onSave={() => save(draft)}
        />
      )}

      <div className="alert-rules">
        {alerts.rules.length === 0 && <div className="chart-empty">правил нет — добавьте первое</div>}
        {alerts.rules.map(r => (
          <div className={`alert-rule ${r.active ? 'alert-rule-on' : ''} ${r.enabled ? '' : 'alert-rule-off'}`} key={r.id}>
            <label className="chk" title="включить/выключить правило">
              <input
                type="checkbox"
                checked={r.enabled}
                onChange={e => void store.saveAlertRule({ ...r, enabled: e.target.checked })}
              />
            </label>
            <div className="alert-rule-main">
              <span className="alert-rule-name">{r.name || r.metric}</span>
              <span className="alert-rule-cond">
                {labelOfMetric(alerts.metrics, r.metric)} {r.condition === 'below' ? '≤' : '≥'} {r.threshold}
                {unitOfMetric(alerts.metrics, r.metric)}
              </span>
            </div>
            <div className="alert-rule-tags">
              <Badge tone={r.tab === '*' ? 'accent' : 'neutral'} title="вкладка (компьютер)">
                {r.tab === '*' ? 'все' : tabName(r.tab)}
              </Badge>
              {r.sound && <Badge title={r.sound_file || 'встроенный сигнал'}>♪</Badge>}
              {r.notify && <Badge title="всплывашка в трее">🔔</Badge>}
              {r.active && <Badge tone="bad">активна</Badge>}
            </div>
            <button className="btn btn-sm" onClick={() => { setDraft({ ...r }); setError(null); }} title="изменить">✎</button>
            <button className="btn btn-sm" onClick={() => void store.deleteAlertRule(r.id)} title="удалить">✕</button>
          </div>
        ))}
      </div>

      {showLog && <EventLog events={alerts.events} />}
    </section>
  );
}

function RuleEditor({ rule, metrics, error, onChange, onSave, onCancel }: {
  rule: Partial<AlertRuleDto>;
  metrics: MetricInfoDto[];
  error: string | null;
  onChange: (r: Partial<AlertRuleDto>) => void;
  onSave: () => void;
  onCancel: () => void;
}) {
  const set = (patch: Partial<AlertRuleDto>) => onChange({ ...rule, ...patch });
  const known = metrics.some(m => m.key === rule.metric);

  return (
    <div className="alert-editor">
      <div className="alert-editor-row">
        <label>
          Название
          <input value={rule.name ?? ''} placeholder="Перегрев CPU" onChange={e => set({ name: e.target.value })} />
        </label>
        <label>
          Метрика
          <select value={rule.metric} onChange={e => set({ metric: e.target.value })}>
            {!known && rule.metric && <option value={rule.metric}>{rule.metric} (нет на этой вкладке)</option>}
            {metrics.map(m => <option key={m.key} value={m.key}>{m.label}</option>)}
          </select>
        </label>
        <label>
          Условие
          <select value={rule.condition} onChange={e => set({ condition: e.target.value as 'above' | 'below' })}>
            <option value="above">≥ порога</option>
            <option value="below">≤ порога</option>
          </select>
        </label>
        <label>
          Порог
          <input
            type="number"
            value={rule.threshold ?? 0}
            onChange={e => set({ threshold: Number(e.target.value) })}
          />
        </label>
      </div>

      <div className="alert-editor-row">
        <label title="сколько секунд подряд условие должно держаться">
          Держится, с
          <input type="number" min={0} value={rule.for_seconds ?? 0} onChange={e => set({ for_seconds: Number(e.target.value) })} />
        </label>
        <label title="на сколько значение должно уйти обратно за порог, чтобы тревога снялась">
          Гистерезис
          <input type="number" min={0} value={rule.hysteresis ?? 0} onChange={e => set({ hysteresis: Number(e.target.value) })} />
        </label>
        <label title="повтор сигнала, пока тревога активна; 0 — один раз">
          Повтор, с
          <input type="number" min={0} value={rule.repeat_seconds ?? 0} onChange={e => set({ repeat_seconds: Number(e.target.value) })} />
        </label>
        <label>
          Компьютер
          <select value={rule.tab} onChange={e => set({ tab: e.target.value })}>
            {store.tabs.map(t => <option key={t.id} value={t.id}>{t.name}</option>)}
            <option value="*">все вкладки</option>
          </select>
        </label>
      </div>

      <div className="alert-editor-row">
        <label className="chk">
          <input type="checkbox" checked={rule.sound ?? true} onChange={e => set({ sound: e.target.checked })} />
          звук
        </label>
        <label className="chk">
          <input type="checkbox" checked={rule.notify ?? true} onChange={e => set({ notify: e.target.checked })} />
          всплывашка в трее
        </label>
        <label className="alert-editor-wide" title="полный путь к .wav; пусто — встроенный сигнал">
          Свой звук (.wav)
          <input
            value={rule.sound_file ?? ''}
            placeholder="C:\\Windows\\Media\\Alarm01.wav"
            onChange={e => set({ sound_file: e.target.value })}
          />
        </label>
        <button className="btn btn-sm" onClick={() => void store.testAlertSound(rule.sound_file)} title="проиграть этот звук">♪</button>
      </div>

      {error && <div className="alert-editor-error">{error}</div>}

      <div className="alert-editor-actions">
        <button className="btn" onClick={onSave}>ОК (применить)</button>
        <button className="btn" onClick={onCancel}>Отмена</button>
      </div>
    </div>
  );
}

function EventLog({ events }: { events: AlertEventDto[] }) {
  if (events.length === 0) return <div className="alert-log-empty">срабатываний не было</div>;
  return (
    <div className="alert-log">
      {events.slice(0, 20).map((e, i) => (
        <div className={`alert-log-row alert-${e.state}`} key={`${e.timestamp}-${e.rule_id}-${i}`}>
          <span className="alert-time">{timeLabel(e.timestamp)}</span>
          <span className="alert-log-text">{e.text}</span>
          <span className="alert-log-tab">{e.tab_name || e.tab}</span>
        </div>
      ))}
    </div>
  );
}

function labelOfMetric(metrics: MetricInfoDto[], key?: string): string {
  return metrics.find(m => m.key === key)?.label ?? key ?? '';
}

function unitOfMetric(metrics: MetricInfoDto[], key?: string): string {
  const unit = metrics.find(m => m.key === key)?.unit ?? '';
  return unit ? ` ${unit}` : '';
}

function tabName(id: string): string {
  return store.tabs.find(t => t.id === id)?.name ?? id;
}

/** Баннер активных тревог над сеткой виджетов. */
export function AlertBanner() {
  const active = store.activeAlerts();
  if (active.length === 0) return null;
  return (
    <div className="banner banner-bad">
      <b>Тревога:</b>{' '}
      {active.map(a => `${a.tab_name || a.tab} — ${a.text}`).join(' · ')}
    </div>
  );
}
