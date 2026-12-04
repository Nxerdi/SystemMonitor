import { fmt, fmtGB, fmtInt, fmtMHz, statusOf } from '../format';
import { store } from '../store';
import type { CpuSnapshot } from '../types';
import { Bar } from './ui';

export function CpuCard({ cpu }: { cpu?: CpuSnapshot | null }) {
  const th = store.cfg?.thresholds ?? null;
  if (!cpu) return <section className="card card-cpu"><h2>CPU</h2><Empty /></section>;

  const loadTone = statusOf(cpu.load, 'load', th);
  const tempTone = statusOf(cpu.temperature, 'temperature', th);

  return (
    <section className="card card-cpu">
      <div className="card-head">
        <h2>CPU</h2>
        {cpu.name && <span className="hw-name" title={cpu.name}>{cpu.name}</span>}
      </div>
      <div className="hero-row">
        <div className="hero">
          <span className={`hero-value s-${loadTone}`}>{fmt(cpu.load)}<small>%</small></span>
          <span className="hero-label">Load</span>
        </div>
        <div className="hero">
          <span className={`hero-value s-${tempTone}`}>{fmt(cpu.temperature)}<small>°C</small></span>
          <span className="hero-label">Package Temp</span>
        </div>
      </div>

      {(cpu.p_core_load != null || cpu.e_core_load != null) && (
        <div className="pe-row">
          {cpu.p_core_load != null && (
            <div className="pe-item">
              <span className="pe-label">P-Cores {cpu.p_count ? `(${cpu.p_count})` : ''}</span>
              <Bar value={cpu.p_core_load} kind="load" th={th} />
              <b>{fmt(cpu.p_core_load)}%</b>
            </div>
          )}
          {cpu.e_core_load != null && (
            <div className="pe-item">
              <span className="pe-label">E-Cores {cpu.e_count ? `(${cpu.e_count})` : ''}</span>
              <Bar value={cpu.e_core_load} kind="load" th={th} />
              <b>{fmt(cpu.e_core_load)}%</b>
            </div>
          )}
        </div>
      )}

      <div className="stat-grid">
        <Stat label="Power" value={`${fmt(cpu.power)} W`} />
        <Stat label="Voltage" value={`${fmt(cpu.voltage, 3)} V`} className="stat-overlay-hide" />
        <Stat label="Clock avg" value={fmtMHz(cpu.clock)} />
        <Stat label="Clock max" value={fmtMHz(cpu.clock_max)} className="stat-overlay-hide" />
        <Stat label="Threads" value={fmtInt(cpu.threads)} />
      </div>
    </section>
  );
}

export function Stat({ label, value, className }: { label: string; value: string; className?: string }) {
  return (
    <div className={`stat ${className ?? ''}`}>
      <span className="stat-label">{label}</span>
      <span className="stat-value">{value}</span>
    </div>
  );
}

export function Empty() {
  return <div className="chart-empty">нет данных от сенсоров</div>;
}
