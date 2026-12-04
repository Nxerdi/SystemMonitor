import { fmt, fmtGB, statusOf } from '../format';
import { store } from '../store';
import type { MemorySnapshot } from '../types';
import { Bar } from './ui';

export function MemoryCard({ mem }: { mem?: MemorySnapshot | null }) {
  const th = store.cfg?.thresholds ?? null;
  if (!mem) return <section className="card card-mem"><div className="chart-empty">нет данных о памяти</div></section>;
  const tone = statusOf(mem.load, 'load', th);
  return (
    <section className="card card-mem">
      <div className="card-head">
        <h2>RAM</h2>
        <span className="hw-name">{fmtGB(mem.used_gb)} / {fmtGB(mem.total_gb)}</span>
      </div>
      <div className="mem-row">
        <span className={`hero-value s-${tone}`}>{fmt(mem.load)}<small>%</small></span>
        <div className="mem-bar"><Bar value={mem.load} kind="load" th={th} /></div>
      </div>
      <div className="stat-grid">
        <div className="stat"><span className="stat-label">Used</span><span className="stat-value">{fmtGB(mem.used_gb)}</span></div>
        <div className="stat"><span className="stat-label">Available</span><span className="stat-value">{fmtGB(mem.available_gb)}</span></div>
        <div className="stat"><span className="stat-label">Total</span><span className="stat-value">{fmtGB(mem.total_gb)}</span></div>
      </div>
    </section>
  );
}
