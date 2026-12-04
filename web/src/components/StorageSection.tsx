import { fmt, fmtRate, statusOf } from '../format';
import { store } from '../store';
import type { StorageSnapshot } from '../types';
import { Bar, Badge } from './ui';

export function StorageSection({ drives }: { drives: StorageSnapshot[] }) {
  const th = store.cfg?.thresholds ?? null;
  return (
    <section className="card card-storage">
      <div className="card-head"><h2>STORAGE</h2><span className="hw-name">{drives.length} шт.</span></div>
      {drives.length === 0 && <div className="chart-empty">диски не обнаружены</div>}
      <div className="storage-list">
        {drives.map(d => {
          const tempTone = statusOf(d.temperature, 'temperature', th);
          const actTone = statusOf(d.activity_pct, 'load', th);
          return (
            <div className="drive" key={d.id}>
              <div className="drive-main">
                <span className="drive-model" title={d.model}>
                  {d.model}
                  {d.media && <Badge tone={d.media === 'NVMe' ? 'accent' : 'neutral'}>{d.media}</Badge>}
                </span>
                <span className={`drive-temp s-${tempTone}`}>{fmt(d.temperature)}°C</span>
              </div>
              <div className="drive-bars">
                <div className="drive-bar-item">
                  <label>Activity</label>
                  <Bar value={d.activity_pct} kind="load" th={th} />
                  <b className={`s-${actTone}`}>{fmt(d.activity_pct, 0)}%</b>
                </div>
                <div className="drive-bar-item">
                  <label>Health</label>
                  <Bar value={d.health_pct} kind="health" th={th} />
                  <b>{d.health_pct != null ? `${fmt(d.health_pct, 0)}%` : 'N/A'}</b>
                </div>
              </div>
              <div className="drive-rates">
                <span title="скорость чтения">▼ {fmtRate(d.read_rate_bytes_sec)}</span>
                <span title="скорость записи">▲ {fmtRate(d.write_rate_bytes_sec)}</span>
              </div>
            </div>
          );
        })}
      </div>
    </section>
  );
}
