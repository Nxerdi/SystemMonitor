import { sanitizeWidgets, type Widget } from './layout';

/** Пресет панели: именованная раскладка плиток (хранится в config.json приложения). */
export interface Preset {
  name: string;
  saved_at: number;
  widgets: Widget[];
}

export const MAX_PRESET_NAME = 60;

/** Ответ GET/POST /api/presets в безопасный вид: битые плитки отбрасываются, пресеты без плиток — тоже. */
export function parsePresets(json: unknown): Preset[] {
  const raw = json && typeof json === 'object' ? (json as { presets?: unknown }).presets : null;
  if (!Array.isArray(raw)) return [];
  const result: Preset[] = [];
  for (const item of raw) {
    if (!item || typeof item !== 'object') continue;
    const o = item as Record<string, unknown>;
    const name = typeof o.name === 'string' ? o.name.trim() : '';
    if (!name) continue;
    const widgets = sanitizeWidgets(o.widgets);
    if (widgets.length === 0) continue;
    result.push({ name, saved_at: typeof o.saved_at === 'number' && Number.isFinite(o.saved_at) ? o.saved_at : 0, widgets });
  }
  return result;
}

export function findPreset(list: readonly Preset[], name: string): Preset | undefined {
  const key = name.trim().toLowerCase();
  return list.find(p => p.name.toLowerCase() === key);
}

/** Текст ошибки для введённого названия или null. same — имя пресета, который переименовывают (его собственное имя допустимо). */
export function presetNameError(name: string, list: readonly Preset[], same?: string): string | null {
  const clean = name.trim();
  if (!clean) return 'Введите название.';
  if (clean.length > MAX_PRESET_NAME) return `Не длиннее ${MAX_PRESET_NAME} символов.`;
  // eslint-disable-next-line no-control-regex
  if (/[\u0000-\u001f\u007f]/.test(clean)) return 'Уберите управляющие символы.';
  const clash = findPreset(list, clean);
  if (clash && (same === undefined || clash.name.toLowerCase() !== same.trim().toLowerCase())) return `Пресет «${clash.name}» уже есть.`;
  return null;
}

/** Адрес вкладки с этим пресетом: страница откроется на нём и будет сохранять правки в него, не трогая основную раскладку. */
export function presetUrl(origin: string, name: string): string {
  return `${origin.replace(/\/$/, '')}/?preset=${encodeURIComponent(name)}`;
}

/** Название пресета из адреса страницы (?preset=…) или null. */
export function presetFromSearch(search: string): string | null {
  const v = new URLSearchParams(search).get('preset');
  const clean = v?.trim() ?? '';
  return clean.length > 0 && clean.length <= MAX_PRESET_NAME ? clean : null;
}

/**
 * Закрепляет компьютер на всех карточках раскладки (tab = id) или открепляет (null: карточки снова следуют за выбранным компьютером).
 * Возвращает новую раскладку; исходная не меняется.
 */
export function pinMachine(widgets: readonly Widget[], tabId: string | null): Widget[] {
  return widgets.map(w => {
    const { tab: _old, ...rest } = w;
    void _old;
    return tabId ? { ...rest, tab: tabId } : rest;
  });
}

/** «1 плитка», «2 плитки», «5 плиток». */
export function tilesLabel(n: number): string {
  const m10 = n % 10;
  const m100 = n % 100;
  const word = m10 === 1 && m100 !== 11 ? 'плитка' : m10 >= 2 && m10 <= 4 && (m100 < 12 || m100 > 14) ? 'плитки' : 'плиток';
  return `${n} ${word}`;
}

/** «27.10.2026 12:00» по Unix-времени; без времени — пустая строка. */
export function savedAtLabel(sec: number, locale = 'ru-RU'): string {
  if (!sec) return '';
  const d = new Date(sec * 1000);
  return `${d.toLocaleDateString(locale)} ${d.toLocaleTimeString(locale, { hour: '2-digit', minute: '2-digit' })}`;
}

/** Плитки, совпадающие по составу и расположению, считаются одной раскладкой (id у копий могут отличаться, поэтому сравниваем без них). */
export function sameLayout(a: readonly Widget[], b: readonly Widget[]): boolean {
  if (a.length !== b.length) return false;
  const key = (w: Widget) => `${w.type}|${w.x}|${w.y}|${w.w}|${w.h}|${w.tab ?? ''}`;
  const left = a.map(key).sort();
  const right = b.map(key).sort();
  return left.every((k, i) => k === right[i]);
}
