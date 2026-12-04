import type { ReactNode } from 'react';
import { STATUS_COLOR, statusOf } from '../format';

export function Bar({ value, kind, th }: { value: number | null | undefined; kind: 'temperature' | 'load' | 'health'; th: Parameters<typeof statusOf>[2] }) {
  const v = value == null ? 0 : Math.max(0, Math.min(100, value));
  const st = statusOf(value, kind === 'health' ? 'health' : kind, th);
  return (
    <div className="bar">
      <span style={{ width: `${v}%`, background: STATUS_COLOR[st] }} />
    </div>
  );
}

export function Badge({ children, tone = 'neutral', title }: { children: ReactNode; tone?: 'neutral' | 'good' | 'warn' | 'bad' | 'accent'; title?: string }) {
  return <span className={`badge badge-${tone}`} title={title}>{children}</span>;
}

export function Metric({ label, value, tone = 'normal', small }: { label: string; value: ReactNode; tone?: 'normal' | 'warning' | 'critical'; small?: boolean }) {
  return (
    <div className={`metric ${small ? 'metric-sm' : ''}`}>
      <span className="metric-label">{label}</span>
      <span className={`metric-value s-${tone}`}>{value}</span>
    </div>
  );
}
