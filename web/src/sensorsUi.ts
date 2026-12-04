import type { SensorsDto, SensorsModuleDto } from './types';

export type Tone = 'good' | 'warn' | 'bad' | 'neutral';

/** Подпись и цвет бейджа статуса модуля источника pawn. */
export function moduleStatusLabel(status: SensorsModuleDto['status']): { text: string; tone: Tone } {
  switch (status) {
    case 'active': return { text: 'работает', tone: 'good' };
    case 'not_applicable': return { text: 'нет такого железа', tone: 'neutral' };
    case 'disabled': return { text: 'отключён', tone: 'neutral' };
    case 'failed': return { text: 'сбой', tone: 'bad' };
    case 'pending': return { text: 'запускается…', tone: 'warn' };
    default: return { text: 'не используется', tone: 'neutral' };
  }
}

export interface SensorsDraft {
  source: string;
  disabled: string[];
  intervalMs: number;
}

/** Черновик формы, собранный из того, что сейчас на сервере. */
export function draftFrom(dto: SensorsDto): SensorsDraft {
  return {
    source: dto.source,
    disabled: dto.modules.filter(m => !m.enabled).map(m => m.id).sort(),
    intervalMs: dto.refresh_interval_ms
  };
}

/** Есть ли в форме изменения относительно сохранённого (порядок отключённых модулей не важен). */
export function sensorsDirty(dto: SensorsDto, draft: SensorsDraft): boolean {
  const saved = draftFrom(dto);
  return saved.source !== draft.source
    || saved.intervalMs !== draft.intervalMs
    || saved.disabled.join('|') !== [...draft.disabled].sort().join('|');
}

/** Варианты интервала опроса: стандартные + текущий, если он нестандартный. */
export function intervalOptions(current: number, min: number, max: number): number[] {
  const base = [250, 500, 1000, 2000, 5000].filter(v => v >= min && v <= max);
  return base.includes(current) ? base : [...base, current].sort((a, b) => a - b);
}

export function formatInterval(ms: number): string {
  return ms >= 1000 ? `${ms / 1000} с` : `${ms} мс`;
}
