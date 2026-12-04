import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import {
  NORMAL_GRID,
  autoScrollSpeed, clampWidget, pickSwapTarget, saveLayout, type GridConfig, type Widget
} from '../layout';
import { store } from '../store';
import { layoutMode, spansFullRow, stackOrder } from '../shellUi';
import { ErrorBoundary } from './ErrorBoundary';

interface Props {
  widgets: Widget[];
  onChange: (widgets: Widget[]) => void;
  renderContent: (w: Widget) => React.ReactNode;
  /** режим правки: перенос, размер, удаление и привязка компьютера; без него плитки только показывают данные */
  editing?: boolean;
}

interface DragState {
  id: string;
  mode: 'move' | 'resize';
  startX: number;
  startY: number;
  orig: Widget;
}

function collides(a: Widget, b: Widget): boolean {
  return a.x < b.x + b.w && b.x < a.x + a.w && a.y < b.y + b.h && b.y < a.y + a.h;
}

/// Shrink a resized widget so it does not overlap any other; null when impossible.
function fitResize(candidate: Widget, others: Widget[], grid: GridConfig): Widget | null {
  let { x, y, w, h } = candidate;
  const partial = { ...candidate, w, h };
  for (const o of others) {
    if (!collides(partial, o)) continue;
    const maxW = o.x - x;
    const maxH = o.y - y;
    if (maxW >= grid.minW && maxW < w) { w = maxW; partial.w = w; }
    if (maxH >= grid.minH && maxH < h) { h = maxH; partial.h = h; }
    if (collides(partial, o)) return null;
  }
  return { ...candidate, w, h };
}

export function useMaxRow(widgets: Widget[]): number {
  return useMemo(() => widgets.reduce((m, w) => Math.max(m, w.y + w.h), 0), [widgets]);
}

/** Ближайший прокручиваемый предок: с недавних пор это <main>, а не страница. */
function scrollParent(el: HTMLElement | null): HTMLElement | null {
  for (let p = el?.parentElement ?? null; p; p = p.parentElement) {
    const oy = getComputedStyle(p).overflowY;
    if (oy === 'auto' || oy === 'scroll') return p;
  }
  return null;
}

const grid = NORMAL_GRID;

export function GridCanvas({ widgets, onChange, renderContent, editing = false }: Props) {
  const canvasRef = useRef<HTMLDivElement>(null);
  // ширина области плиток: на узком окне свободная сетка превращается в поток в одну-две колонки
  const [width, setWidth] = useState(1200);
  useEffect(() => {
    const el = canvasRef.current;
    if (!el) return;
    const ro = new ResizeObserver(() => setWidth(el.clientWidth));
    ro.observe(el);
    setWidth(el.clientWidth);
    return () => ro.disconnect();
  }, []);
  const mode = layoutMode(width);
  const stacked = mode !== 'grid';
  const [drag, setDrag] = useState<DragState | null>(null);
  const [ghost, setGhost] = useState<Widget | null>(null);
  // Состояние одного перетаскивания живёт в ref, а не внутри эффекта: снапшот
  // приходит раз в секунду, App перерисовывается, onChange получает новую
  // идентичность — и эффект пересоздаётся прямо посреди перетаскивания.
  // Всё, что он держал бы у себя (точка отсчёта прокрутки, последняя позиция
  // указателя, призрак), при этом сбрасывалось бы.
  const ghostRef = useRef<Widget | null>(null);
  const envRef = useRef<{ scroller: HTMLElement | null; scrollAtStart: number; lastX: number; lastY: number } | null>(null);
  const maxRow = useMaxRow(widgets);

  const cellW = useCallback(() => {
    const el = canvasRef.current;
    if (!el) return 100;
    return (el.clientWidth - grid.gap * (grid.cols - 1)) / grid.cols + grid.gap;
  }, [grid.gap, grid.cols]);

  useEffect(() => {
    if (!drag) return;

    const env = envRef.current;
    if (!env) return;
    let raf = 0;

    const place = () => {
      const cw = cellW();
      // пока тащим, содержимое под курсором может уехать (автопрокруткой или
      // колесом) — без этой поправки призрак отстаёт от мыши на величину прокрутки
      const scrolled = env.scroller ? env.scroller.scrollTop - env.scrollAtStart : 0;
      const dCol = Math.round((env.lastX - drag.startX) / cw);
      const dRow = Math.round((env.lastY - drag.startY + scrolled) / (grid.rowH + grid.gap));
      const next = { ...drag.orig };
      if (drag.mode === 'move') {
        next.x = drag.orig.x + dCol;
        next.y = drag.orig.y + dRow;
      } else {
        next.w = drag.orig.w + dCol;
        next.h = drag.orig.h + dRow;
      }
      const clamped = clampWidget(next, maxRow + 6, grid);
      ghostRef.current = clamped;
      setGhost(clamped);
    };

    const onMove = (e: PointerEvent) => {
      env.lastX = e.clientX;
      env.lastY = e.clientY;
      place();
    };

    // у края области прокрутки тащим её за собой: иначе окно не унести дальше
    // высоты экрана, а раскладка бывает в несколько экранов
    const tick = () => {
      raf = requestAnimationFrame(tick);
      const sc = env.scroller;
      if (!sc) return;
      const box = sc.getBoundingClientRect();
      const step = autoScrollSpeed(env.lastY, box.top, box.bottom);
      if (step === 0) return;
      const before = sc.scrollTop;
      sc.scrollTop = before + step;
      if (sc.scrollTop !== before) place();
    };
    raf = requestAnimationFrame(tick);

    const onUp = () => {
      const ghost = ghostRef.current;
      if (ghost) {
        let final = ghost;
        let next: Widget[];
        if (drag.mode === 'move') {
          const other = pickSwapTarget(ghost, widgets.filter(o => o.id !== drag.id));
          if (other) {
            const moved = { ...ghost, x: other.x, y: other.y };
            const displaced = { ...other, x: drag.orig.x, y: drag.orig.y };
            next = widgets.map(o => (o.id === drag.id ? moved : o.id === other.id ? displaced : o));
          } else {
            next = widgets.map(o => (o.id === drag.id ? ghost : o));
          }
        } else {
          const fitted = fitResize(ghost, widgets.filter(o => o.id !== drag.id), grid);
          final = fitted ?? drag.orig;
          next = widgets.map(o => (o.id === drag.id ? final : o));
        }
        onChange(next);
        saveLayout(next);
      }
      ghostRef.current = null;
      envRef.current = null;
      setDrag(null);
      setGhost(null);
    };

    window.addEventListener('pointermove', onMove);
    window.addEventListener('pointerup', onUp);
    return () => {
      cancelAnimationFrame(raf);
      window.removeEventListener('pointermove', onMove);
      window.removeEventListener('pointerup', onUp);
    };
  }, [drag, widgets, onChange, cellW, maxRow, grid]);

  const startDrag = (e: React.PointerEvent, w: Widget, mode: 'move' | 'resize') => {
    if (e.button !== 0) return;
    e.preventDefault();
    e.stopPropagation();
    const scroller = scrollParent(canvasRef.current);
    envRef.current = {
      scroller,
      scrollAtStart: scroller ? scroller.scrollTop : 0,
      lastX: e.clientX,
      lastY: e.clientY
    };
    setDrag({ id: w.id, mode, startX: e.clientX, startY: e.clientY, orig: w });
    ghostRef.current = w;
    setGhost(w);
  };

  const styleOf = (w: Widget): React.CSSProperties => ({
    left: `calc(${(w.x * 100) / grid.cols}% + ${(w.x * grid.gap) / grid.cols}px)`,
    top: w.y * (grid.rowH + grid.gap),
    width: `calc(${(w.w * 100) / grid.cols}% - ${((grid.cols - w.w) * grid.gap) / grid.cols}px)`,
    height: w.h * grid.rowH + (w.h - 1) * grid.gap,
    zIndex: 5
  });

  const rowsHeight = (w: Widget) => w.h * grid.rowH + (w.h - 1) * grid.gap;
  const canEdit = editing && !stacked;

  return (
    <div
      ref={canvasRef}
      className={`grid-canvas ${drag ? 'dragging' : ''} ${canEdit ? 'grid-edit' : ''} ${stacked ? 'grid-stacked' : ''}`}
      // пока тащим — запас снизу: иначе автопрокрутке некуда ехать и окно
      // не поставить ниже последнего ряда
      style={stacked ? undefined : { height: (maxRow + (drag ? 6 : 0)) * (grid.rowH + grid.gap) + 40 }}
    >
      {(stacked ? stackOrder(widgets) : widgets).map(w => {
        const shown = drag && ghost && drag.id === w.id ? ghost : w;
        const isActive = drag?.id === w.id;
        const stackStyle: React.CSSProperties = {
          height: rowsHeight(w),
          flex: mode === 'stack1' || spansFullRow(w, grid.cols) ? '1 1 100%' : `1 1 calc(50% - ${grid.gap / 2}px)`
        };
        return (
          <div
            key={w.id}
            className={`widget ${stacked ? 'widget-stacked' : ''} ${isActive ? 'widget-active' : ''} ${isActive && drag?.mode === 'move' ? 'widget-dragging' : ''}`}
            style={stacked ? stackStyle : styleOf(shown)}
            onPointerDown={() => { }}
          >
            <div
              className="widget-head"
              onPointerDown={canEdit ? e => startDrag(e, w, 'move') : undefined}
              onDoubleClick={canEdit ? () => {
                const grown = { ...w, h: Math.min(grid.maxH, w.h + 1) };
                onChange([...widgets.filter(x => x.id !== w.id), grown]);
              } : undefined}
            >
              <span className="widget-title">{titleOf(w)}</span>
              {canEdit && w.type !== 'sys.tweaks' && w.type !== 'fps.card' && w.type !== 'chart.fps.frametime' && (
                <HostPicker
                  widget={w}
                  onPick={tab => {
                    const next = widgets.map(x => (x.id === w.id ? { ...x, tab } : x));
                    onChange(next);
                    saveLayout(next);
                  }}
                />
              )}
              {/* вне правки выбор компьютера не нужен: показываем только метку, если плитка смотрит не на выбранный компьютер */}
              {!canEdit && w.tab && w.tab !== store.activeTab && (
                <span className={`widget-host-chip ${store.isTabOfflineFor(w.tab) ? 'widget-host-off' : ''}`} title={`Показывает: ${store.tabName(w.tab)}`}>
                  {store.tabName(w.tab)}
                </span>
              )}
              {canEdit && (
                <button
                  className="widget-close"
                  title="удалить окно"
                  onPointerDown={e => e.stopPropagation()}
                  onClick={() => {
                    const rest = widgets.filter(x => x.id !== w.id);
                    onChange(rest);
                    saveLayout(rest);
                  }}
                >✕</button>
              )}
            </div>
            <div className={`widget-body ${w.type.startsWith('chart') ? 'no-pad' : ''}`}>
              {/* ошибка в одном окне не должна гасить весь дашборд */}
              <ErrorBoundary label={w.type} compact>{renderContent(w)}</ErrorBoundary>
            </div>
            {canEdit && (
              <div
                className="resize-handle"
                onPointerDown={e => startDrag(e, w, 'resize')}
                title="изменить размер"
              />
            )}
          </div>
        );
      })}

      {drag && ghost && (
        <div className="drop-hint" style={styleOf(ghost)} />
      )}
    </div>
  );
}

export function titleOf(w: Widget): string {
  const map: Record<string, string> = {
    'fps.card': 'FPS',
    'chart.fps.frametime': 'Время кадра · мс',
    'cpu.card': 'CPU',
    'gpu.card': 'GPU',
    'mem.card': 'RAM',
    'storage.table': 'Storage',
    'storage.health': 'Drive Health Details',
    'net.table': 'Network',
    'alerts.panel': 'Alerts',
    'fans.row': 'Fans',
    'sys.info': 'System',
    'proxmox.summary': 'Proxmox',
    'sys.tweaks': 'Windows Tweaks',
    'chart.cpu.temp': 'CPU Temperature',
    'chart.cpu.load': 'CPU Load',
    'chart.cpu.pe': 'P-Core / E-Core Load',
    'chart.cpu.power': 'CPU Power',
    'chart.gpu.temp': 'GPU Temperature',
    'chart.gpu.hotspot': 'GPU Hot Spot',
    'chart.gpu.load': 'GPU Load',
    'chart.mem.load': 'RAM Load',
    'chart.drive.temp': 'Drive Temperature',
    'chart.net.throughput': 'Network Throughput'
  };
  return map[w.type] ?? w.type;
}

/**
 * Выбор компьютера для окна. Появляется, только когда машин больше одной —
 * на одном ПК лишний элемент в заголовке ни к чему.
 * «Активный» означает «следовать за вкладкой», как было до появления привязки.
 */
function HostPicker({ widget, onPick }: { widget: Widget; onPick: (tab: string | undefined) => void }) {
  const [, force] = useState(0);
  useEffect(() => store.subscribe(() => force(x => x + 1)), []);

  if (store.tabs.length < 2) return null;

  const bound = widget.tab;
  const shown = bound ? store.tabName(bound) : 'активный';
  const offline = bound ? store.isTabOfflineFor(bound) : false;

  return (
    <select
      className={`widget-host ${bound ? 'widget-host-fixed' : ''} ${offline ? 'widget-host-off' : ''}`}
      title={bound ? `Показывает: ${shown}` : 'Следует за выбранной вкладкой'}
      value={bound ?? ''}
      onPointerDown={e => e.stopPropagation()}
      onChange={e => onPick(e.target.value === '' ? undefined : e.target.value)}
    >
      <option value="">активный</option>
      {store.tabs.map(t => (
        <option key={t.id} value={t.id}>{t.name}</option>
      ))}
    </select>
  );
}
