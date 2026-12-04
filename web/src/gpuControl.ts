export interface TuningRange { min: number; max: number }
export interface FanPoint { temperature: number; percent: number }
export interface VfEdit { index: number; voltage_uv: number; offset_khz: number }
export interface VfPoint extends VfEdit { frequency_khz: number }
export interface TuningSettings {
  power_watts: number | null; core_offset_mhz: number | null; memory_offset_mhz: number | null;
  fan_mode: string; fan_percent: number; fan_curve: FanPoint[]; temperature_limit: number;
  vf_curve?: VfEdit[] | null;
}
export interface TuningDevice {
  id: string; name: string; temperature: number | null; power: number | null; load: number | null;
  core_clock_mhz: number | null; memory_clock_mhz: number | null;
  power_range: TuningRange | null; core_range: TuningRange | null; memory_range: TuningRange | null; fan_range: TuningRange | null;
  current: TuningSettings; fans: { index: number; percent: number; mode: string }[];
  vf_curve?: { points: VfPoint[] } | null; vf_unavailable?: string | null;
}
export interface TuningProfile { id: string; gpu_id: string; name: string; settings: TuningSettings }
export interface TuningView {
  ok: boolean; error: string | null; message: string; conflict: string | null; elevated: boolean;
  devices: TuningDevice[]; profiles: TuningProfile[]; active: Record<string, TuningSettings>; autostart: Record<string, string>;
  trial_id: string | null; trial_gpu_id: string | null; trial_expires: string | null; events: string[]; recovery: string[];
}
export async function applyAndConfirm(command: Record<string, unknown>, send: (command: Record<string, unknown>) => Promise<TuningView>): Promise<TuningView> {
  const result = await send(command);
  if (command.operation === 'apply' && result.ok && result.trial_id)
    return send({ operation: 'confirm', gpu_id: command.gpu_id, trial_id: result.trial_id });
  return result;
}
export function tuningDraft(device: TuningDevice, active?: TuningSettings): TuningSettings {
  const settings = structuredClone(active ?? device.current);
  if (!device.power_range) settings.power_watts = null;
  if (!device.core_range) settings.core_offset_mhz = null;
  if (!device.memory_range) settings.memory_offset_mhz = null;
  if (!device.fan_range) settings.fan_mode = 'unavailable';
  else {
    settings.fan_percent = Math.max(device.fan_range.min, Math.min(device.fan_range.max, settings.fan_percent));
    settings.fan_curve = settings.fan_curve.map(p => ({ ...p, percent: Math.max(device.fan_range!.min, Math.min(device.fan_range!.max, p.percent)) }));
  }
  return settings;
}
export function tuningChanges(before: TuningSettings, after: TuningSettings): string[] {
  const changes: string[] = [];
  if (before.power_watts !== after.power_watts) changes.push(`Мощность: ${before.power_watts ?? '—'} → ${after.power_watts} Вт`);
  if (before.core_offset_mhz !== after.core_offset_mhz) changes.push(`Ядро: ${before.core_offset_mhz ?? '—'} → ${after.core_offset_mhz} МГц`);
  if (before.memory_offset_mhz !== after.memory_offset_mhz) changes.push(`Память: ${before.memory_offset_mhz ?? '—'} → ${after.memory_offset_mhz} МГц`);
  if (before.fan_mode !== after.fan_mode || (after.fan_mode === 'manual' && before.fan_percent !== after.fan_percent) ||
      (after.fan_mode === 'curve' && JSON.stringify(before.fan_curve) !== JSON.stringify(after.fan_curve))) changes.push('Изменится управление вентиляторами');
  if (before.temperature_limit !== after.temperature_limit) changes.push(`Защита: ${after.temperature_limit} °C`);
  if (JSON.stringify(before.vf_curve ?? null) !== JSON.stringify(after.vf_curve ?? null)) changes.push(after.vf_curve ? 'Будет применена кривая напряжение / частота GPU' : 'Точки V/F останутся без новых изменений');
  return changes;
}
export function tuningProblem(device: TuningDevice, settings: TuningSettings): string | null {
  if (settings.vf_curve) {
    const points = device.vf_curve?.points;
    if (!points || points.length !== settings.vf_curve.length) return 'Точки V/F изменились. Перечитайте кривую.';
    if (settings.core_offset_mhz !== null) return 'Кривая V/F и общее смещение ядра не применяются одновременно.';
    if (settings.vf_curve.some((p, i) => p.index !== points[i].index || p.voltage_uv !== points[i].voltage_uv || !Number.isInteger(p.offset_khz) || Math.abs(p.offset_khz) > 1000000 ||
      (i === 0 && p.offset_khz !== points[i].offset_khz) || points[i].frequency_khz - points[i].offset_khz + p.offset_khz < 100000 || points[i].frequency_khz - points[i].offset_khz + p.offset_khz > 4000000)) return 'Недопустимые точки или смещения V/F.';
  }
  for (const [label, value, range] of [
    ['Мощность', settings.power_watts, device.power_range], ['Ядро', settings.core_offset_mhz, device.core_range],
    ['Память', settings.memory_offset_mhz, device.memory_range]
  ] as const) {
    if (value !== null && (!Number.isInteger(value) || !range || value < range.min || value > range.max)) return `${label}: значение вне допустимого диапазона.`;
  }
  if (!Number.isInteger(settings.temperature_limit) || settings.temperature_limit < 50 || settings.temperature_limit > 85) return 'Защита: допустимо 50…85 °C.';
  const powerReduction = settings.power_watts !== null && device.current.power_watts !== null && settings.power_watts < device.current.power_watts &&
    settings.core_offset_mhz === device.current.core_offset_mhz && settings.memory_offset_mhz === device.current.memory_offset_mhz &&
    !settings.vf_curve && settings.fan_mode === device.current.fan_mode && ['auto', 'unavailable'].includes(settings.fan_mode);
  if (device.temperature === null || !Number.isFinite(device.temperature) || (device.temperature >= settings.temperature_limit && !powerReduction))
    return 'При перегреве доступно только снижение мощности без изменения частот и охлаждения. Для остальных изменений дождитесь температуры ниже порога защиты.';
  if (settings.fan_mode === 'manual' || settings.fan_mode === 'curve') {
    const range = device.fan_range;
    const valid = (v: number) => Number.isInteger(v) && !!range && v >= range.min && v <= range.max;
    if (settings.fan_mode === 'manual' && !valid(settings.fan_percent)) return 'Скорость вентилятора вне допустимого диапазона.';
    if (settings.fan_mode === 'curve') {
      if (settings.fan_curve.length < 2 || settings.fan_curve.length > 8) return 'Нужно от 2 до 8 точек кривой.';
      if (settings.fan_curve.some((p, i, all) => !Number.isInteger(p.temperature) || p.temperature < 20 || p.temperature > 85 || !valid(p.percent) ||
        (i > 0 && (p.temperature <= all[i - 1].temperature || p.percent < all[i - 1].percent)))) return 'Температуры кривой должны возрастать, скорость — не уменьшаться.';
    }
  }
  return null;
}
