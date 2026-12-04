import { useCallback, useEffect, useState } from 'react';
import { fmt, statusOf } from '../format';
import { store } from '../store';
import type { SmartReportDto } from '../types';
import { Badge, Bar } from './ui';

/** Загрузка SMART-отчёта по диску активной вкладки (бэкенд кэширует 60 с). */
export function useSmart(diskId: string | null, tabId?: string) {
  const [report, setReport] = useState<SmartReportDto | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);
  const tab = tabId ?? store.activeTab;

  const load = useCallback(async (refresh = false) => {
    if (!diskId) { setReport(null); return; }
    setLoading(true);
    try {
      const url = `/api/storage/${encodeURIComponent(tab)}/${encodeURIComponent(diskId)}/smart${refresh ? '?refresh=true' : ''}`;
      const r = await fetch(url);
      if (!r.ok) {
        setReport(null);
        setError(r.status === 404 ? 'диск не найден на этой вкладке' : `HTTP ${r.status}`);
      } else {
        setReport(await r.json());
        setError(null);
      }
    } catch (e) {
      setReport(null);
      setError(String(e));
    } finally {
      setLoading(false);
    }
  }, [diskId, tab]);

  useEffect(() => { void load(false); }, [load]);

  return { report, error, loading, reload: () => load(true) };
}

export function SmartDetails({ diskId, compact, tab }: { diskId: string | null; compact?: boolean; tab?: string }) {
  const { report, error, loading, reload } = useSmart(diskId, tab);
  const th = store.cfg?.thresholds ?? null;

  if (!diskId) return <div className="chart-empty">выберите диск</div>;
  if (error) return <div className="chart-empty">SMART недоступен: {error}</div>;
  if (!report) return <div className="chart-empty">{loading ? 'опрос SMART…' : 'нет данных'}</div>;

  const failing = report.predict_failure === true;
  const critical = report.attributes.filter(a => a.critical && a.raw > 0);
  const tempTone = statusOf(report.temperature, 'temperature', th);

  return (
    <div className="smart">
      <div className="smart-head">
        <span className="smart-model" title={report.model}>{report.model}</span>
        {report.media && <Badge tone={report.media === 'NVMe' ? 'accent' : 'neutral'}>{report.media}</Badge>}
        {failing
          ? <Badge tone="bad" title="MSStorageDriver_FailurePredictStatus">ОТКАЗ ПРОГНОЗИРУЕТСЯ</Badge>
          : report.predict_failure === false && <Badge tone="good">прогноз: ОК</Badge>}
        {report.full_smart_available
          ? <Badge tone="good" title="ATA SMART через root\WMI">полный SMART</Badge>
          : <Badge tone="warn" title={report.note ?? ''}>только сенсоры</Badge>}
        <button className="btn btn-sm" onClick={reload} disabled={loading} title="перечитать (кэш 60 с)">
          {loading ? '…' : '⟳'}
        </button>
      </div>

      <div className="smart-summary">
        <div className="smart-sum-item">
          <label>Health</label>
          <Bar value={report.health_pct} kind="health" th={th} />
          <b>{report.health_pct != null ? `${fmt(report.health_pct, 0)}%` : 'N/A'}</b>
        </div>
        <div className="smart-sum-item">
          <label>Температура</label>
          <b className={`s-${tempTone}`}>{report.temperature != null ? `${fmt(report.temperature, 0)}°C` : 'N/A'}</b>
        </div>
        <div className="smart-sum-item">
          <label>Наработка</label>
          <b>{report.power_on_hours != null ? `${Math.round(report.power_on_hours).toLocaleString('ru-RU')} ч` : 'N/A'}</b>
        </div>
        {critical.length > 0 && (
          <div className="smart-sum-item">
            <label>Проблемные атрибуты</label>
            <b className="s-warning">{critical.length}</b>
          </div>
        )}
      </div>

      {report.note && <div className="smart-note">{report.note}</div>}

      {report.attributes.length > 0 ? (
        <div className="smart-scroll">
          <table className="smart-table">
            <thead>
              <tr>
                <th>ID</th>
                <th>Атрибут</th>
                <th>Знач.</th>
                <th>Худш.</th>
                <th>Порог</th>
                <th>Сырое</th>
              </tr>
            </thead>
            <tbody>
              {report.attributes.map(a => (
                <tr key={a.id} className={a.ok === false ? 'smart-bad' : a.critical && a.raw > 0 ? 'smart-warn' : ''}>
                  <td><code>{a.id}</code></td>
                  <td title={a.critical ? 'критичный атрибут' : ''}>{a.critical && <span className="smart-dot" />}{a.name}</td>
                  <td>{a.value}</td>
                  <td>{a.worst}</td>
                  <td>{a.threshold ?? '—'}</td>
                  <td className="smart-raw">{a.raw_text}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      ) : (
        <div className="smart-scroll">
          <table className="smart-table">
            <thead>
              <tr><th>Сенсор</th><th>Тип</th><th>Значение</th></tr>
            </thead>
            <tbody>
              {report.sensors.map((s, i) => (
                <tr key={s.name + i}>
                  <td>{s.name}</td>
                  <td><code>{s.type}</code></td>
                  <td>{s.value == null ? 'N/A' : `${fmt(s.value, 1)} ${s.unit}`.trim()}</td>
                </tr>
              ))}
              {report.sensors.length === 0 && (
                <tr><td colSpan={3} className="chart-empty">сенсоры накопителя не пришли</td></tr>
              )}
            </tbody>
          </table>
        </div>
      )}

      {!compact && (
        <div className="smart-foot">
          источник: <code>{report.source}</code>
          {report.drive_index != null && <> · PhysicalDrive{report.drive_index}</>}
          {report.serial && <> · S/N {report.serial}</>}
        </div>
      )}
    </div>
  );
}

/** Виджет «Health Details»: выбор диска + подробности. */
export function StorageHealthWidget({ tab }: { tab?: string }) {
  const tabId = tab ?? store.activeTab;
  const drives = store.snapFor(tabId)?.storage ?? [];
  const [selected, setSelected] = useState<string | null>(null);
  const diskId = selected && drives.some(d => d.id === selected) ? selected : drives[0]?.id ?? null;

  if (drives.length === 0) return <div className="chart-empty">диски не обнаружены</div>;

  return (
    <section className="card card-smart">
      <div className="card-head">
        <h2>HEALTH DETAILS</h2>
        <select
          className="smart-picker"
          value={diskId ?? ''}
          onChange={e => setSelected(e.target.value)}
        >
          {drives.map(d => (
            <option key={d.id} value={d.id}>{d.model}</option>
          ))}
        </select>
      </div>
      <SmartDetails diskId={diskId} tab={tabId} />
    </section>
  );
}
