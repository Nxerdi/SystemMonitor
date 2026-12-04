import { useState } from 'react';
import { fmt, fmtGB, fmtRate, statusOf } from '../format';
import { store } from '../store';
import type { NetworkSnapshot } from '../types';
import { Bar, Badge } from './ui';

/** Интерфейс считается живым, если линк поднят и по нему хоть что-то ходило. */
function isActive(n: NetworkSnapshot): boolean {
  if (n.up === false) return false;
  const rate = Math.max(n.upload_bytes_sec ?? 0, n.download_bytes_sec ?? 0);
  const total = (n.uploaded_gb ?? 0) + (n.downloaded_gb ?? 0);
  return rate > 0 || total > 0;
}

function fmtLinkSpeed(bps?: number | null): string | null {
  if (bps == null || bps <= 0) return null;
  if (bps >= 1e9) return `${(bps / 1e9).toFixed(bps % 1e9 === 0 ? 0 : 1)} Гбит/с`;
  if (bps >= 1e6) return `${Math.round(bps / 1e6)} Мбит/с`;
  return `${Math.round(bps / 1e3)} Кбит/с`;
}

export function NetworkSection({ nics, allPorts = false }: { nics: NetworkSnapshot[]; allPorts?: boolean }) {
  const [showAll, setShowAll] = useState(false);
  const th = store.cfg?.thresholds ?? null;

  if (nics.length === 0) {
    return (
      <section className="card card-net">
        <div className="card-head"><h2>NETWORK</h2></div>
        <div className="chart-empty">сетевые интерфейсы не обнаружены</div>
      </section>
    );
  }

  const active = nics.filter(isActive);
  const visible = allPorts || showAll || active.length === 0 ? nics : active;
  const hidden = nics.length - visible.length;

  return (
    <section className="card card-net">
      <div className="card-head">
        <h2>NETWORK</h2>
        <span className="hw-name">{active.length} из {nics.length} активны</span>
        {hidden > 0 && (
          <button className="btn btn-sm net-toggle" onClick={() => setShowAll(true)}>
            показать все ({hidden})
          </button>
        )}
        {!allPorts && showAll && nics.length > active.length && (
          <button className="btn btn-sm net-toggle" onClick={() => setShowAll(false)}>только активные</button>
        )}
      </div>

      <div className="net-list">
        {visible.map(n => {
          const speed = fmtLinkSpeed(n.link_speed_bps);
          const utilTone = statusOf(n.utilization_pct, 'load', th);
          return (
            <div className={`nic ${n.up === false ? 'nic-down' : ''}`} key={n.id}>
              <div className="nic-main">
                <span className="nic-name" title={n.name}>{n.name}</span>
                {n.kind && <Badge tone={n.up === false ? 'neutral' : 'accent'}>{n.kind}</Badge>}
                {n.up === false && <Badge tone="neutral">линк опущен</Badge>}
                {speed && <span className="nic-speed">{speed}</span>}
              </div>
              <div className="nic-rates">
                <span className="nic-rate nic-down-rate" title="приём">▼ {fmtRate(n.download_bytes_sec)}</span>
                <span className="nic-rate nic-up-rate" title="передача">▲ {fmtRate(n.upload_bytes_sec)}</span>
              </div>
              <div className="nic-bars">
                <div className="nic-bar-item">
                  <label>Канал</label>
                  <Bar value={n.utilization_pct} kind="load" th={th} />
                  <b className={`s-${utilTone}`}>
                    {n.utilization_pct != null ? `${fmt(n.utilization_pct, 1)}%` : 'N/A'}
                  </b>
                </div>
                <div className="nic-totals">
                  <span title="всего принято">▼ {fmtGB(n.downloaded_gb)}</span>
                  <span title="всего передано">▲ {fmtGB(n.uploaded_gb)}</span>
                </div>
              </div>
            </div>
          );
        })}
      </div>
    </section>
  );
}
