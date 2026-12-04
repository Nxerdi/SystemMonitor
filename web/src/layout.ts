export type WidgetType =
  | 'fps.card'
  | 'chart.fps.frametime'
  | 'cpu.card'
  | 'gpu.card'
  | 'mem.card'
  | 'storage.table'
  | 'storage.health'
  | 'net.table'
  | 'alerts.panel'
  | 'fans.row'
  | 'sys.info'
  | 'proxmox.summary'
  | 'sys.tweaks'
  | 'chart.cpu.temp'
  | 'chart.cpu.load'
  | 'chart.cpu.pe'
  | 'chart.cpu.power'
  | 'chart.gpu.temp'
  | 'chart.gpu.hotspot'
  | 'chart.gpu.load'
  | 'chart.mem.load'
  | 'chart.drive.temp'
  | 'chart.net.throughput';

/** Виджеты, которым нужна Windows (ETW-замер FPS, оптимизации Windows): на Linux их нет ни в меню, ни на экране. */
export const WINDOWS_ONLY_WIDGETS: readonly WidgetType[] = ['fps.card', 'chart.fps.frametime', 'sys.tweaks'];

/** Доступен ли виджет на платформе backend (платформа неизвестна — считаем Windows, как раньше). */
export function widgetSupported(type: WidgetType, platform: 'windows' | 'linux' | undefined): boolean {
  return platform !== 'linux' || !WINDOWS_ONLY_WIDGETS.includes(type);
}

export interface Widget {
  id: string;
  type: WidgetType;
  x: number;
  y: number;
  w: number;
  h: number;
  /**
   * Компьютер, данные которого показывает виджет. Пусто — «активная вкладка»,
   * как было всегда: сохранённые раскладки от этого не ломаются. Указав хост
   * явно, можно поставить рядом CPU одной машины и другой.
   */
  tab?: string;
}

export const GRID_COLS = 12;
export const ROW_H = 96;
export const GAP = 14;
export const MIN_W = 3;
export const MIN_H = 2;
export const MAX_H = 10;

export interface GridConfig {
  cols: number;
  rowH: number;
  gap: number;
  minW: number;
  minH: number;
  maxH: number;
}

export const NORMAL_GRID: GridConfig = { cols: GRID_COLS, rowH: ROW_H, gap: GAP, minW: MIN_W, minH: MIN_H, maxH: MAX_H };

/**
 * Оверлей больше не сидит на сетке — плитки должны двигаться плавно, по
 * пикселю, и вставать вплотную к любому углу экрана (пользователь явно
 * попросил отказаться от квантования по клеткам: на 3440px шаг сетки давал
 * ~71px по горизонтали, для точной подгонки HUD это грубо). Grid-раскладка
 * (`NORMAL_GRID`) остаётся только у обычного дашборда.
 */

export interface OverlaySize { w: number; h: number; }

/**
 * Минимальный размер у каждого типа плитки свой — контент разный (у FANS
 * может быть много вентиляторов, у RAM одна строка), общий минимум либо
 * обрезал бы контент CPU/GPU, либо не давал сжать RAM/FANS так, как можно.
 * Подобрано под фактическую разметку карточек (styles.css: .app-overlay
 * .widget-head/.widget-body, компактные @container-ступени ниже).
 */
export const OVERLAY_MIN_SIZE: Record<WidgetType, OverlaySize> = {
  'fps.card': { w: 220, h: 116 },
  'chart.fps.frametime': { w: 280, h: 220 },
  'cpu.card': { w: 150, h: 64 },
  'gpu.card': { w: 150, h: 64 },
  'mem.card': { w: 130, h: 58 },
  'fans.row': { w: 150, h: 82 },
  'storage.table': { w: 220, h: 100 },
  'storage.health': { w: 260, h: 140 },
  'net.table': { w: 200, h: 80 },
  'alerts.panel': { w: 220, h: 100 },
  'sys.info': { w: 170, h: 70 },
  'proxmox.summary': { w: 220, h: 100 },
  'sys.tweaks': { w: 220, h: 100 },
  'chart.cpu.temp': { w: 200, h: 120 },
  'chart.cpu.load': { w: 200, h: 120 },
  'chart.cpu.pe': { w: 200, h: 120 },
  'chart.cpu.power': { w: 200, h: 120 },
  'chart.gpu.temp': { w: 200, h: 120 },
  'chart.gpu.hotspot': { w: 200, h: 120 },
  'chart.gpu.load': { w: 200, h: 120 },
  'chart.mem.load': { w: 200, h: 120 },
  'chart.drive.temp': { w: 200, h: 120 },
  'chart.net.throughput': { w: 200, h: 120 }
};

/** Стартовый (не минимальный, а удобный на глаз) размер для новой плитки оверлея. */
const OVERLAY_DEFAULT_SIZE: Partial<Record<WidgetType, OverlaySize>> = {
  'fps.card': { w: 260, h: 150 },
  'chart.fps.frametime': { w: 380, h: 280 },
  'cpu.card': { w: 220, h: 78 },
  'gpu.card': { w: 220, h: 78 },
  'mem.card': { w: 190, h: 64 },
  'fans.row': { w: 200, h: 120 }
};

export function overlayMinSize(type: WidgetType): OverlaySize {
  return OVERLAY_MIN_SIZE[type] ?? { w: 130, h: 56 };
}

/** Плитка не должна вылезать за экран и не должна ужиматься меньше своего контента. */
export function clampOverlayWidget(w: Widget, screenW: number, screenH: number): Widget {
  const min = overlayMinSize(w.type);
  const width = Math.max(min.w, Math.min(Math.max(screenW, min.w), w.w));
  const height = Math.max(min.h, Math.min(Math.max(screenH, min.h), w.h));
  return {
    ...w,
    w: width,
    h: height,
    x: Math.max(0, Math.min(Math.max(0, screenW - width), w.x)),
    y: Math.max(0, Math.min(Math.max(0, screenH - height), w.y))
  };
}

/** Подгоняем только отображение; сохранённые координаты не меняем. */
export function fitOverlayWidgetsToViewport(widgets: Widget[], screenW: number, screenH: number): Widget[] {
  let changed = false;
  const fitted = widgets.map(widget => {
    const next = clampOverlayWidget(widget, screenW, screenH);
    if (next.x === widget.x && next.y === widget.y && next.w === widget.w && next.h === widget.h) return widget;
    changed = true;
    return next;
  });
  return changed ? fitted : widgets;
}

/** Линия-подсказка во время переноса/ресайза — где именно сработало притяжение. */
export interface SnapGuide { axis: 'x' | 'y'; pos: number; }

function snapAxis(pos: number, size: number, targets: number[], threshold: number): { pos: number; guide: number | null } {
  let best = pos;
  let bestDist = threshold;
  let guide: number | null = null;
  for (const t of targets) {
    const dStart = Math.abs(pos - t);
    if (dStart < bestDist) { bestDist = dStart; best = t; guide = t; }
    const dEnd = Math.abs(pos + size - t);
    if (dEnd < bestDist) { bestDist = dEnd; best = t - size; guide = t; }
  }
  return { pos: best, guide };
}

function nearestSnap(value: number, targets: number[], threshold: number): number | null {
  let best: number | null = null;
  let bestDist = threshold;
  for (const t of targets) {
    const d = Math.abs(value - t);
    if (d < bestDist) { bestDist = d; best = t; }
  }
  return best;
}

/**
 * Мягкое притяжение при переносе — к краям экрана и к граням соседних плиток,
 * в пределах `threshold` px. Не квантование: за порогом плитка идёт ровно
 * за курсором. Можно выключить целиком (чекбокс в тулбаре редактора).
 */
export function snapOverlayWidget(candidate: Widget, others: Widget[], screenW: number, screenH: number, threshold = 8): { widget: Widget; guides: SnapGuide[] } {
  const xTargets = [0, screenW, ...others.flatMap(o => [o.x, o.x + o.w])];
  const yTargets = [0, screenH, ...others.flatMap(o => [o.y, o.y + o.h])];
  const xr = snapAxis(candidate.x, candidate.w, xTargets, threshold);
  const yr = snapAxis(candidate.y, candidate.h, yTargets, threshold);
  const guides: SnapGuide[] = [];
  if (xr.guide != null) guides.push({ axis: 'x', pos: xr.guide });
  if (yr.guide != null) guides.push({ axis: 'y', pos: yr.guide });
  return { widget: { ...candidate, x: xr.pos, y: yr.pos }, guides };
}

export type OverlayResizeDir = 'n' | 's' | 'e' | 'w' | 'ne' | 'nw' | 'se' | 'sw';

/**
 * Ресайз за конкретную грань/угол. Тянем левую грань — правая должна остаться
 * на месте (иначе плитка "плывёт" при сжатии), поэтому x и w двигаются вместе;
 * то же для верхней грани с y/h. Упирается в минимум типа плитки и в границы
 * экрана — дальше курсора плитка не едет, но и не "отскакивает" рывком.
 */
export function applyOverlayResize(orig: Widget, dir: OverlayResizeDir, dx: number, dy: number, screenW: number, screenH: number): Widget {
  const min = overlayMinSize(orig.type);
  let { x, y, w, h } = orig;
  const right = x + w;
  const bottom = y + h;

  if (dir.includes('e')) w = Math.max(min.w, Math.min(screenW - x, w + dx));
  if (dir.includes('s')) h = Math.max(min.h, Math.min(screenH - y, h + dy));
  if (dir.includes('w')) {
    const newX = Math.min(right - min.w, Math.max(0, x + dx));
    w = right - newX;
    x = newX;
  }
  if (dir.includes('n')) {
    const newY = Math.min(bottom - min.h, Math.max(0, y + dy));
    h = bottom - newY;
    y = newY;
  }
  return { ...orig, x, y, w, h };
}

/**
 * Притяжение при ресайзе — отдельно от переноса, две разные вещи разом:
 *  1) двигаемая грань тянется к краю экрана или к грани соседней плитки
 *     (положение) — так же, как при переносе, но только по одной оси сразу;
 *  2) если по положению притянуться не к чему, итоговые ширина/высота тянутся
 *     к ширине/высоте ЛЮБОЙ другой плитки (размер, без учёта её положения) —
 *     чтобы делать плитки одинакового размера, даже когда они в разных углах
 *     экрана и края физически не могут совпасть.
 * Приоритет намеренно такой: совпадение по факту (грань к грани) сильнее и
 * заметнее, чем просто "почти такой же ширины" — если оба варианта рядом,
 * должно сработать выравнивание, а не совпадение размера.
 */
export function snapOverlayResize(
  raw: Widget, dir: OverlayResizeDir, others: Widget[], screenW: number, screenH: number, threshold = 8
): { widget: Widget; guides: SnapGuide[]; matchIds: string[] } {
  const min = overlayMinSize(raw.type);
  let { x, y, w, h } = raw;
  const guides: SnapGuide[] = [];
  const matchIds: string[] = [];

  if (dir.includes('e')) {
    const targets = [screenW, ...others.flatMap(o => [o.x, o.x + o.w])];
    const edgeSnap = nearestSnap(x + w, targets, threshold);
    if (edgeSnap != null) {
      w = Math.max(min.w, edgeSnap - x);
      guides.push({ axis: 'x', pos: x + w });
    } else {
      const match = others.find(o => Math.abs(o.w - w) < threshold);
      if (match) { w = match.w; matchIds.push(match.id); guides.push({ axis: 'x', pos: x + w }); }
    }
  } else if (dir.includes('w')) {
    const targets = [0, ...others.flatMap(o => [o.x, o.x + o.w])];
    const right = x + w;
    const edgeSnap = nearestSnap(x, targets, threshold);
    if (edgeSnap != null) {
      x = Math.min(right - min.w, edgeSnap);
      w = right - x;
      guides.push({ axis: 'x', pos: x });
    } else {
      const match = others.find(o => Math.abs(o.w - w) < threshold);
      if (match) { w = match.w; x = right - w; matchIds.push(match.id); guides.push({ axis: 'x', pos: x }); }
    }
  }

  if (dir.includes('s')) {
    const targets = [screenH, ...others.flatMap(o => [o.y, o.y + o.h])];
    const edgeSnap = nearestSnap(y + h, targets, threshold);
    if (edgeSnap != null) {
      h = Math.max(min.h, edgeSnap - y);
      guides.push({ axis: 'y', pos: y + h });
    } else {
      const match = others.find(o => Math.abs(o.h - h) < threshold);
      if (match) {
        h = match.h;
        if (!matchIds.includes(match.id)) matchIds.push(match.id);
        guides.push({ axis: 'y', pos: y + h });
      }
    }
  } else if (dir.includes('n')) {
    const targets = [0, ...others.flatMap(o => [o.y, o.y + o.h])];
    const bottom = y + h;
    const edgeSnap = nearestSnap(y, targets, threshold);
    if (edgeSnap != null) {
      y = Math.min(bottom - min.h, edgeSnap);
      h = bottom - y;
      guides.push({ axis: 'y', pos: y });
    } else {
      const match = others.find(o => Math.abs(o.h - h) < threshold);
      if (match) {
        h = match.h;
        y = bottom - h;
        if (!matchIds.includes(match.id)) matchIds.push(match.id);
        guides.push({ axis: 'y', pos: y });
      }
    }
  }

  return { widget: { ...raw, x, y, w, h }, guides, matchIds };
}

/** Новая плитка оверлея — ставится под самой нижней существующей, у левого края. */
/**
 * Новая плитка ставится под самой нижней существующей в том же столбце. Раньше
 * высота экрана вообще не учитывалась — после нескольких добавлений плитка
 * уезжала ниже видимой области и там и оставалась (прокрутки у оверлея нет,
 * `overflow: hidden` на холсте её просто обрезал — выглядело как "новые
 * карточки появляются внизу свёрнутыми"). Когда столбец больше не вмещает по
 * высоте — переходим в следующий столбец правее, а не просто жмём к низу:
 * иначе несколько подряд добавленных плиток легли бы друг на друга в одной
 * точке (та же проблема, только по горизонтали).
 */
export function addOverlayWidget(
  widgets: Widget[], type: WidgetType, makeId: (t: WidgetType) => string,
  screenW: number, screenH: number
): Widget {
  const size = OVERLAY_DEFAULT_SIZE[type] ?? overlayMinSize(type);
  const gap = 10;
  const startX = 16;
  const colStep = 260;

  for (let col = 0; ; col++) {
    const x = startX + col * colStep;
    const inColumn = widgets.filter(w => w.x < x + size.w && w.x + w.w > x);
    const y = inColumn.reduce((m, w) => Math.max(m, w.y + w.h + gap), OVERLAY_TOOLBAR_CLEARANCE);
    if (y + size.h <= screenH || x + size.w > screenW) {
      const candidate: Widget = { id: makeId(type), type, x, y, w: size.w, h: size.h };
      return clampOverlayWidget(candidate, screenW, screenH);
    }
  }
}

export const WIDGET_LABELS: Record<WidgetType, string> = {
  'fps.card': 'FPS — частота кадров (локальный ПК)',
  'chart.fps.frametime': 'График: время кадра (локальный ПК)',
  'cpu.card': 'CPU — карточка',
  'gpu.card': 'GPU — карточка',
  'mem.card': 'RAM — карточка',
  'storage.table': 'Диски — таблица',
  'storage.health': 'Диски — health details (SMART)',
  'net.table': 'Сеть — интерфейсы',
  'alerts.panel': 'Тревоги — правила и журнал',
  'fans.row': 'Вентиляторы',
  'sys.info': 'Система — инфо',
  'proxmox.summary': 'Proxmox — узлы',
  'sys.tweaks': 'Windows — оптимизации',
  'chart.cpu.temp': 'График: CPU температура',
  'chart.cpu.load': 'График: CPU загрузка',
  'chart.cpu.pe': 'График: P/E ядра',
  'chart.cpu.power': 'График: CPU мощность',
  'chart.gpu.temp': 'График: GPU температура',
  'chart.gpu.hotspot': 'График: GPU Hot Spot',
  'chart.gpu.load': 'График: GPU загрузка',
  'chart.mem.load': 'График: RAM загрузка',
  'chart.drive.temp': 'График: температуры дисков',
  'chart.net.throughput': 'График: сеть (приём/передача)'
};

export function defaultLayout(): Widget[] {
  const w = (type: WidgetType, x: number, y: number, width: number, height: number): Widget => ({
    id: type,
    type,
    x,
    y,
    w: width,
    h: height
  });
  return [
    w('cpu.card', 0, 0, 6, 3),
    w('gpu.card', 6, 0, 6, 3),
    w('chart.cpu.temp', 0, 3, 6, 5),
    w('chart.cpu.load', 6, 3, 6, 5),
    w('chart.cpu.pe', 0, 8, 6, 5),
    w('chart.gpu.temp', 6, 8, 6, 5),
    w('chart.gpu.hotspot', 0, 13, 6, 5),
    w('chart.gpu.load', 6, 13, 6, 5),
    w('mem.card', 0, 18, 4, 3),
    w('chart.mem.load', 4, 18, 8, 3),
    w('chart.drive.temp', 0, 21, 6, 5),
    w('chart.cpu.power', 6, 21, 6, 5),
    w('storage.table', 0, 26, 8, 6),
    w('fans.row', 8, 26, 4, 3),
    w('sys.info', 8, 29, 4, 3),
    w('storage.health', 0, 32, 12, 6),
    w('net.table', 0, 38, 7, 5),
    w('chart.net.throughput', 7, 38, 5, 5),
    w('alerts.panel', 0, 43, 12, 6)
  ];
}

/** Тулбар редактора плавает поверх холста в левом верхнем углу — дефолтные
 *  плитки ставим ниже него, чтобы не перекрывались с первого запуска. */
const OVERLAY_TOOLBAR_CLEARANCE = 56;

/**
 * Стартовый набор для оверлея — свободные пиксельные координаты, столбиком
 * у левого верхнего угла экрана (там, где обычно нет игрового HUD).
 */
export function defaultOverlayLayout(): Widget[] {
  const order: WidgetType[] = ['cpu.card', 'gpu.card', 'mem.card', 'fans.row', 'fps.card'];
  const gap = 10;
  let y = OVERLAY_TOOLBAR_CLEARANCE;
  return order.map(type => {
    const size = OVERLAY_DEFAULT_SIZE[type] ?? overlayMinSize(type);
    const widget: Widget = { id: type, type, x: 16, y, w: size.w, h: size.h };
    y += size.h + gap;
    return widget;
  });
}

const LS_KEY = 'sm.grid.v2';
// v2 → v3: раскладка оверлея была в клетках сетки, стала в свободных пикселях —
// те же числа (например w:6) в старом формате смысла не имеют (6px шириной),
// поэтому старое сохранённое под v2 читать нельзя, только начать заново
const LS_KEY_OVERLAY = 'sm.overlay.px.v3';

/**
 * Раскладка из localStorage — недоверенный ввод: одна битая запись (неизвестный тип, NaN в размере,
 * повтор id) ломала бы всю сетку. Оставляем только годные окна; дробные значения допустимы (оверлей считает в пикселях).
 */
export function sanitizeWidgets(input: unknown): Widget[] {
  if (!Array.isArray(input)) return [];
  const seen = new Set<string>();
  const result: Widget[] = [];
  for (const item of input) {
    if (item == null || typeof item !== 'object') continue;
    const o = item as Record<string, unknown>;
    const { id, type, x, y, w, h, tab } = o;
    if (typeof id !== 'string' || id.length === 0 || seen.has(id)) continue;
    // hasOwnProperty, а не `in`: иначе годились бы и 'toString', и 'constructor'
    if (typeof type !== 'string' || !Object.prototype.hasOwnProperty.call(WIDGET_LABELS, type)) continue;
    if (typeof x !== 'number' || typeof y !== 'number' || typeof w !== 'number' || typeof h !== 'number') continue;
    if (!Number.isFinite(x) || !Number.isFinite(y) || !Number.isFinite(w) || !Number.isFinite(h)) continue;
    if (x < 0 || y < 0 || w <= 0 || h <= 0) continue;
    seen.add(id);
    const widget: Widget = { id, type: type as WidgetType, x, y, w, h };
    if (typeof tab === 'string' && tab.length > 0) widget.tab = tab;
    result.push(widget);
  }
  return result;
}

export function loadLayout(overlay = false): { widgets: Widget[] } {
  const key = overlay ? LS_KEY_OVERLAY : LS_KEY;
  try {
    const raw = localStorage.getItem(key);
    if (raw) {
      const parsed = JSON.parse(raw);
      const widgets = sanitizeWidgets(parsed?.widgets);
      if (widgets.length > 0) return { widgets };
    }
  } catch { /* corrupted layout -> default */ }
  return { widgets: overlay ? defaultOverlayLayout() : defaultLayout() };
}

// Вкладка с пресетом (?preset=…) сохраняет правки не в основную раскладку, а в сам пресет: страница ставит сюда свою функцию
let customSaver: ((widgets: Widget[]) => void) | null = null;
export function setLayoutSaver(fn: ((widgets: Widget[]) => void) | null) { customSaver = fn; }

export function saveLayout(widgets: Widget[], overlay = false) {
  if (!overlay && customSaver) { customSaver(widgets); return; }
  const key = overlay ? LS_KEY_OVERLAY : LS_KEY;
  try { localStorage.setItem(key, JSON.stringify({ widgets })); } catch { /* ignore */ }
}

let seq = 0;
export function newId(type: WidgetType): string {
  seq = (seq + 1) % 10000;
  return `${type}#${Date.now().toString(36)}${seq}`;
}

/** Полоса у края области прокрутки, в которой перетаскивание её подкручивает, px. */
export const AUTOSCROLL_ZONE = 64;
/** Максимальная скорость автопрокрутки, px за кадр (~60 кадров в секунду). */
export const AUTOSCROLL_MAX = 24;

/**
 * Скорость автопрокрутки при перетаскивании: у самого края быстро, к границе
 * полосы — плавно к нулю. Без неё окно нельзя перенести дальше высоты экрана:
 * строка сетки 110 px, а раскладка бывает в несколько тысяч px высотой.
 * Минус — вверх, плюс — вниз.
 */
export function autoScrollSpeed(
  pointerY: number, top: number, bottom: number,
  zone = AUTOSCROLL_ZONE, max = AUTOSCROLL_MAX
): number {
  if (bottom - top <= zone * 2) return 0;   // область мала: полосы у краёв сомкнулись бы
  if (pointerY < top + zone) {
    return -Math.ceil(Math.min(1, (top + zone - pointerY) / zone) * max);
  }
  if (pointerY > bottom - zone) {
    return Math.ceil(Math.min(1, (pointerY - (bottom - zone)) / zone) * max);
  }
  return 0;
}

/** Площадь пересечения двух окон в клетках сетки. */
export function overlapArea(a: Widget, b: Widget): number {
  const w = Math.min(a.x + a.w, b.x + b.w) - Math.max(a.x, b.x);
  const h = Math.min(a.y + a.h, b.y + b.h) - Math.max(a.y, b.y);
  return w > 0 && h > 0 ? w * h : 0;
}

/**
 * С каким окном меняться местами при отпускании — с перекрытым сильнее всего.
 * Раньше бралось первое подходящее по порядку в массиве, и при попадании сразу
 * на несколько окон перетаскиваемое уезжало не туда, куда его вели.
 */
export function pickSwapTarget(ghost: Widget, others: Widget[]): Widget | null {
  let best: Widget | null = null;
  let bestArea = 0;
  for (const o of others) {
    const area = overlapArea(ghost, o);
    if (area > bestArea) { best = o; bestArea = area; }
  }
  return best;
}

export function clampWidget(w: Widget, maxRows: number, grid: GridConfig = NORMAL_GRID): Widget {
  return {
    ...w,
    x: Math.max(0, Math.min(grid.cols - grid.minW, w.x)),
    y: Math.max(0, Math.min(maxRows, w.y)),
    w: Math.max(grid.minW, Math.min(grid.cols - w.x, w.w)),
    h: Math.max(grid.minH, Math.min(grid.maxH, w.h))
  };
}
