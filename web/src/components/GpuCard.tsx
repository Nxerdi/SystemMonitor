import { fmt, fmtGB, fmtInt, fmtMHz, statusOf } from '../format';
import { store } from '../store';
import type { GpuSnapshot } from '../types';
import { Bar, Badge } from './ui';
import { Stat } from './CpuCard';

export function GpuCard({ gpu }: { gpu?: GpuSnapshot | null }) {
  const th = store.cfg?.thresholds ?? null;
  if (!gpu) {
    return (
      <section className="card card-gpu">
        <div className="card-head"><h2>GPU</h2></div>
        <div className="chart-empty">GPU не обнаружена</div>
      </section>
    );
  }
  const tempTone = statusOf(gpu.temperature, 'temperature', th);
  const hotTone = statusOf(gpu.hotspot, 'temperature', th);
  const loadTone = statusOf(gpu.load, 'load', th);

  const memPct = gpu.memory_load ?? (gpu.memory_used_gb != null && gpu.memory_total_gb ? gpu.memory_used_gb / gpu.memory_total_gb * 100 : null);
  const memTone = statusOf(memPct, 'load', th);

  return (
    <section className="card card-gpu">
      <div className="card-head">
        <h2>GPU</h2>
        <span className="hw-name" title={gpu.name}>
          {gpu.name} {gpu.vendor && <Badge tone={gpu.discrete ? 'accent' : 'neutral'}>{gpu.vendor}</Badge>}
        </span>
      </div>

      <div className="hero-row">
        <div className="hero">
          <span className={`hero-value s-${tempTone}`}>{fmt(gpu.temperature)}<small>°C</small></span>
          <span className="hero-label">Temp</span>
        </div>
        {gpu.hotspot != null && (
          <div className="hero">
            <span className={`hero-value s-${hotTone}`}>{fmt(gpu.hotspot)}<small>°C</small></span>
            <span className="hero-label">Hot Spot</span>
          </div>
        )}
        <div className="hero">
          <span className={`hero-value s-${loadTone}`}>{fmt(gpu.load)}<small>%</small></span>
          <span className="hero-label">Load</span>
        </div>
      </div>

      <div className="pe-row">
        <div className="pe-item">
          <span className="pe-label">VRAM {gpu.memory_total_gb ? `· ${fmtGB(gpu.memory_used_gb)} / ${fmtGB(gpu.memory_total_gb)}` : ''}</span>
          <Bar value={memPct} kind="load" th={th} />
          <b className={`s-${memTone}`}>{fmt(memPct)}%</b>
        </div>
      </div>

      <div className="stat-grid">
        <Stat label="Core" value={fmtMHz(gpu.core_clock)} />
        <Stat label="Memory" value={fmtMHz(gpu.memory_clock)} />
        <Stat label="Power" value={`${fmt(gpu.power, 0)} W`} />
        <Stat label="Fan" value={gpu.fan_rpm ? `${fmtInt(gpu.fan_rpm)} RPM` : 'N/A'} />
      </div>
    </section>
  );
}
