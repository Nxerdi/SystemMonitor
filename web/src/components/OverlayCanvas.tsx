import { memo, useEffect, useMemo, useRef, useState, useSyncExternalStore } from 'react';
import { store } from '../store';
import { frameBatch } from '../frameBatch';
import {
  applyOverlayResize, clampOverlayWidget, fitOverlayWidgetsToViewport, saveLayout, snapOverlayResize, snapOverlayWidget,
  type OverlayResizeDir, type SnapGuide, type Widget
} from '../layout';
import { titleOf } from './GridCanvas';
import { OverlayFansContext } from './FansSection';

interface Props {
  widgets: Widget[];
  onChange: (widgets: Widget[]) => void;
  renderContent: (w: Widget) => React.ReactNode;
  /** Редактор (рамки, ручки, крестики) vs игровой режим (только показатели). */
  editing: boolean;
  /** Мягкое притяжение к краям экрана и соседним плиткам — переключается из тулбара. */
  snap: boolean;
}

interface DragState {
  id: string;
  mode: 'move' | 'resize';
  dir?: OverlayResizeDir;
  startX: number;
  startY: number;
  orig: Widget;
}

const RESIZE_DIRS: OverlayResizeDir[] = ['n', 's', 'e', 'w', 'ne', 'nw', 'se', 'sw'];

// Geometry updates must not render every card/chart. Sensor updates still flow
// through the store subscription even while a tile is being dragged.
const OverlayContent = memo(function OverlayContent({ widget, renderContent }: {
  widget: Widget; renderContent: Props['renderContent'];
}) {
  useSyncExternalStore(store.subscribe, store.getVersion);
  return <OverlayFansContext.Provider value={true}>{renderContent(widget)}</OverlayFansContext.Provider>;
});

/**
 * Окно оверлея растянуто на весь основной монитор (см. OverlayWindow.cs) —
 * его собственные innerWidth/innerHeight и есть «весь экран» из требований.
 */
function useViewportSize() {
  const [size, setSize] = useState({ w: window.innerWidth, h: window.innerHeight });
  useEffect(() => {
    const onResize = () => setSize({ w: window.innerWidth, h: window.innerHeight });
    window.addEventListener('resize', onResize);
    return () => window.removeEventListener('resize', onResize);
  }, []);
  return size;
}

/**
 * Свободное пиксельное позиционирование поверх игры — намеренно отдельный
 * компонент от GridCanvas, а не режим внутри него: обычный дашборд остаётся
 * на сетке с обменом местами при пересечении, а оверлею это не подходит —
 * плитка должна оставаться ровно там, куда её перетащили (пользователь явно
 * попросил убрать автоперестановку соседей), а холст — быть неподвижным
 * размером с экран, без прокрутки, а не расти вниз на «ещё N рядов».
 */
export function OverlayCanvas({ widgets: savedWidgets, onChange, renderContent, editing, snap }: Props) {
  const { w: screenW, h: screenH } = useViewportSize();
  const widgets = useMemo(() => fitOverlayWidgetsToViewport(savedWidgets, screenW, screenH), [savedWidgets, screenW, screenH]);
  const [drag, setDrag] = useState<DragState | null>(null);
  const [ghost, setGhost] = useState<Widget | null>(null);
  const [guides, setGuides] = useState<SnapGuide[]>([]);
  const [matchIds, setMatchIds] = useState<string[]>([]);
  const ghostRef = useRef<Widget | null>(null);
  const lastRef = useRef<{ x: number; y: number } | null>(null);

  useEffect(() => {
    if (!drag) return;

    const place = () => {
      const last = lastRef.current;
      if (!last) return;
      const dx = last.x - drag.startX;
      const dy = last.y - drag.startY;
      const others = widgets.filter(o => o.id !== drag.id);
      let next: Widget;
      let nextGuides: SnapGuide[] = [];
      let nextMatchIds: string[] = [];
      if (drag.mode === 'move') {
        const moved = { ...drag.orig, x: drag.orig.x + dx, y: drag.orig.y + dy };
        if (snap) {
          const snapped = snapOverlayWidget(moved, others, screenW, screenH);
          next = clampOverlayWidget(snapped.widget, screenW, screenH);
          nextGuides = snapped.guides;
        } else {
          next = clampOverlayWidget(moved, screenW, screenH);
        }
      } else {
        const dir = drag.dir ?? 'se';
        const resized = applyOverlayResize(drag.orig, dir, dx, dy, screenW, screenH);
        if (snap) {
          const snapped = snapOverlayResize(resized, dir, others, screenW, screenH);
          next = clampOverlayWidget(snapped.widget, screenW, screenH);
          nextGuides = snapped.guides;
          nextMatchIds = snapped.matchIds;
        } else {
          next = clampOverlayWidget(resized, screenW, screenH);
        }
      }
      ghostRef.current = next;
      setGhost(next);
      setGuides(nextGuides);
      setMatchIds(nextMatchIds);
    };

    // Пересчитываем и перерисовываем не чаще раза за кадр, а не на каждое сырое
    // WM_MOUSEMOVE. Поверх обычного рабочего стола разницы не видно — компоузер
    // и так успевает. Поверх РЕАЛЬНО рисующей игры GPU/композитор делят время с
    // игрой, и при обновлении состояния на каждое сообщение мыши перерисовки
    // копятся в очередь быстрее, чем компоузер успевает их показать — оверлей
    // "тащится" позади курсора с задержкой. rAF схлопывает всю очередь входа
    // между кадрами в одно обновление с последней позицией указателя.
    const frames = frameBatch(place);
    const onMove = (e: PointerEvent) => {
      lastRef.current = { x: e.clientX, y: e.clientY };
      frames.schedule();
    };

    const onUp = (e: PointerEvent) => {
      lastRef.current = { x: e.clientX, y: e.clientY };
      frames.flush();
      const final = ghostRef.current;
      if (final) {
        const next = widgets.map(o => (o.id === drag.id ? final : o));
        onChange(next);
        saveLayout(next, true);
      }
      ghostRef.current = null;
      lastRef.current = null;
      setDrag(null);
      setGhost(null);
      setGuides([]);
      setMatchIds([]);
    };

    window.addEventListener('pointermove', onMove);
    window.addEventListener('pointerup', onUp);
    return () => {
      frames.cancel();
      window.removeEventListener('pointermove', onMove);
      window.removeEventListener('pointerup', onUp);
    };
  }, [drag, widgets, onChange, screenW, screenH, snap]);

  const startDrag = (e: React.PointerEvent, w: Widget, mode: 'move' | 'resize', dir?: OverlayResizeDir) => {
    if (!editing || e.button !== 0) return;
    e.preventDefault();
    e.stopPropagation();
    lastRef.current = { x: e.clientX, y: e.clientY };
    setDrag({ id: w.id, mode, dir, startX: e.clientX, startY: e.clientY, orig: w });
    ghostRef.current = w;
    setGhost(w);
  };

  const styleOf = (w: Widget): React.CSSProperties => ({ left: w.x, top: w.y, width: w.w, height: w.h });

  return (
    <div className="overlay-canvas">
      {widgets.map(w => {
        const shown = drag && ghost && drag.id === w.id ? ghost : w;
        const isActive = drag?.id === w.id;
        const isSizeMatch = matchIds.includes(w.id);
        return (
          <div
            key={w.id}
            className={`widget ${isActive ? 'widget-active' : ''} ${isActive && drag?.mode === 'move' ? 'widget-dragging' : ''} ${isSizeMatch ? 'widget-snap-match' : ''}`}
            style={isActive && drag?.mode === 'move'
              ? { ...styleOf(w), transform: `translate3d(${shown.x - w.x}px, ${shown.y - w.y}px, 0)`, willChange: 'transform' }
              : styleOf(shown)}
          >
            <div className="widget-head" onPointerDown={e => startDrag(e, w, 'move')}>
              <span className="widget-title">{titleOf(w)}</span>
              {editing && (
                <button
                  className="widget-close"
                  title="удалить окно"
                  onPointerDown={e => e.stopPropagation()}
                  onClick={() => {
                    const rest = widgets.filter(x => x.id !== w.id);
                    onChange(rest);
                    saveLayout(rest, true);
                  }}
                >✕</button>
              )}
            </div>
            <div className={`widget-body ${w.type.startsWith('chart') ? 'no-pad' : ''}`}>
              <OverlayContent widget={w} renderContent={renderContent} />
            </div>
            {editing && RESIZE_DIRS.map(dir => (
              <div
                key={dir}
                className={`overlay-resize overlay-resize-${dir}`}
                onPointerDown={e => startDrag(e, w, 'resize', dir)}
              />
            ))}
          </div>
        );
      })}

      {guides.map((g, i) => (
        <div
          key={i}
          className={`overlay-guide overlay-guide-${g.axis}`}
          style={g.axis === 'x' ? { left: g.pos } : { top: g.pos }}
        />
      ))}
    </div>
  );
}
