import type { SystemSnapshot } from './types';
import type { Widget } from './layout';

// ---------- страницы (рейка слева) ----------

/** Страница панели: встроенный «обзор парка», основная раскладка без имени или пресет. */
export type Page = { kind: 'fleet' } | { kind: 'main' } | { kind: 'preset'; name: string };

export const FLEET_PAGE: Page = { kind: 'fleet' };
export const MAIN_PAGE: Page = { kind: 'main' };

/** Запись в localStorage: «fleet», «main» или «preset:Имя». Мусор — null, чтобы страница выбралась по умолчанию. */
export function parsePage(raw: string | null | undefined): Page | null {
  if (!raw) return null;
  if (raw === 'fleet') return FLEET_PAGE;
  if (raw === 'main') return MAIN_PAGE;
  if (raw.startsWith('preset:') && raw.length > 'preset:'.length) return { kind: 'preset', name: raw.slice('preset:'.length) };
  return null;
}

export function pageToStorage(page: Page): string {
  return page.kind === 'preset' ? `preset:${page.name}` : page.kind;
}

/** Первый запуск: при двух и более компьютерах открывается обзор парка, иначе основная раскладка. */
export function defaultPage(machineCount: number): Page {
  return machineCount >= 2 ? FLEET_PAGE : MAIN_PAGE;
}

/** Первая буква названия для значка страницы в свёрнутой рейке. */
export function pageInitial(name: string): string {
  const c = Array.from(name.trim())[0];
  return c ? c.toLocaleUpperCase('ru') : '?';
}

// ---------- адаптивная сетка ----------

export type LayoutMode = 'grid' | 'stack2' | 'stack1';

/** Ширина области плиток → способ раскладки: свободная сетка на широком окне, две или одна колонка потоком на узком. */
export function layoutMode(width: number): LayoutMode {
  if (width >= 960) return 'grid';
  if (width >= 620) return 'stack2';
  return 'stack1';
}

/** Порядок плиток при потоковой раскладке: сверху вниз, внутри строки слева направо. */
export function stackOrder(widgets: readonly Widget[]): Widget[] {
  return [...widgets].sort((a, b) => a.y - b.y || a.x - b.x || a.id.localeCompare(b.id));
}

/** В две колонки широкие плитки (больше половины сетки) занимают всю ширину. */
export function spansFullRow(w: Widget, cols: number): boolean {
  return w.w * 2 > cols;
}

// ---------- обзор парка ----------

export interface FleetRow {
  online: boolean;
  /** есть ли вообще данные (поток ещё не поднят — «нет данных») */
  hasData: boolean;
  cpuLoad: number | null;
  cpuTemp: number | null;
  gpuName: string | null;
  gpuTemp: number | null;
  gpuLoad: number | null;
  gpuPower: number | null;
  ramLoad: number | null;
  ramUsedGb: number | null;
  ramTotalGb: number | null;
  netDown: number | null;
  netUp: number | null;
}

const num = (v: number | null | undefined): number | null => (typeof v === 'number' && Number.isFinite(v) ? v : null);

/** Снапшот компьютера в одну строку таблицы. Сеть — сумма по всем интерфейсам, видеокарта — первая дискретная (иначе первая). */
export function fleetRow(snap: SystemSnapshot | null): FleetRow {
  const gpus = snap?.gpus ?? [];
  const gpu = snap?.gpu ?? gpus.find(g => g.discrete) ?? gpus[0] ?? null;
  const net = snap?.network ?? [];
  const sum = (pick: (n: (typeof net)[number]) => number | null | undefined): number | null => {
    const values = net.map(pick).map(num).filter((v): v is number => v !== null);
    return values.length === 0 ? null : values.reduce((a, b) => a + b, 0);
  };
  return {
    online: snap ? snap.online !== false : false,
    hasData: snap !== null,
    cpuLoad: num(snap?.cpu?.load),
    cpuTemp: num(snap?.cpu?.temperature),
    gpuName: gpu?.name ?? null,
    gpuTemp: num(gpu?.temperature),
    gpuLoad: num(gpu?.load),
    gpuPower: num(gpu?.power),
    ramLoad: num(snap?.memory?.load),
    ramUsedGb: num(snap?.memory?.used_gb),
    ramTotalGb: num(snap?.memory?.total_gb),
    netDown: sum(n => n.download_bytes_sec),
    netUp: sum(n => n.upload_bytes_sec)
  };
}

/** Точки ломаной для мини-графика: значения 0..max → координаты в рамке w×h; пропуски (null) разрывают линию. */
export function sparkPath(values: readonly (number | null)[], w: number, h: number, max = 100): string {
  const pts = values.slice(-Math.max(2, Math.floor(w / 2)));
  if (pts.length < 2) return '';
  const step = w / (pts.length - 1);
  let d = '';
  let pen = false;
  pts.forEach((v, i) => {
    if (v === null || !Number.isFinite(v)) { pen = false; return; }
    const x = Math.round(i * step * 10) / 10;
    const y = Math.round((h - Math.max(0, Math.min(1, v / max)) * h) * 10) / 10;
    d += `${pen ? 'L' : 'M'}${x} ${y} `;
    pen = true;
  });
  return d.trim();
}
