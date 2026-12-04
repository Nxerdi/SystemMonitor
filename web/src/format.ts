import type { RangeCfg, Thresholds } from './types';

export function fmt(v: number | null | undefined, digits = 1): string {
  if (v == null || Number.isNaN(v)) return 'N/A';
  return v.toFixed(digits);
}

export function fmtInt(v: number | null | undefined): string {
  if (v == null || Number.isNaN(v)) return 'N/A';
  return Math.round(v).toString();
}

export function fmtTemp(v: number | null | undefined): string {
  return v == null ? 'N/A' : `${Math.round(v)}°`;
}

export function fmtGB(v: number | null | undefined): string {
  if (v == null || Number.isNaN(v)) return 'N/A';
  if (v >= 100) return `${v.toFixed(0)} GB`;
  return `${v.toFixed(1)} GB`;
}

export function fmtRate(bytesPerSec: number | null | undefined): string {
  if (bytesPerSec == null || Number.isNaN(bytesPerSec)) return 'N/A';
  const abs = Math.abs(bytesPerSec);
  if (abs >= 1024 ** 3) return `${(bytesPerSec / 1024 ** 3).toFixed(2)} GB/s`;
  if (abs >= 1024 ** 2) return `${(bytesPerSec / 1024 ** 2).toFixed(1)} MB/s`;
  if (abs >= 1024) return `${(bytesPerSec / 1024).toFixed(0)} KB/s`;
  return `${bytesPerSec.toFixed(0)} B/s`;
}

export function fmtMHz(v: number | null | undefined): string {
  if (v == null || Number.isNaN(v)) return 'N/A';
  if (v >= 10000) return `${(v / 1000).toFixed(2)} GHz`;
  return `${Math.round(v)} MHz`;
}

export function statusOf(
  v: number | null | undefined,
  kind: 'temperature' | 'load' | 'health' | 'none',
  th: Thresholds | null
): 'normal' | 'warning' | 'critical' {
  if (v == null || !th) return 'normal';
  const r: RangeCfg = kind === 'temperature' ? th.temperature : th.load;
  if (kind === 'health') {
    if (v < 20) return 'critical';
    if (v < 50) return 'warning';
    return 'normal';
  }
  if (kind === 'none') return 'normal';
  if (v > r.critical) return 'critical';
  if (v > r.warning) return 'warning';
  return 'normal';
}

// цвета берём из переменных темы: зашитые hex-значения на светлых темах давали контраст 1,6–2,8
export const STATUS_COLOR: Record<'normal' | 'warning' | 'critical', string> = {
  normal: 'var(--good)',
  warning: 'var(--warn)',
  critical: 'var(--bad)'
};

export function timeLabel(ts: number): string {
  const d = new Date(ts * 1000);
  return d.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit', second: '2-digit' });
}
