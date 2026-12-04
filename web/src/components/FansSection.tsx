import { createContext, useContext, useLayoutEffect, useRef, useState } from 'react';
import type { FanSnapshot } from '../types';

export const OverlayFansContext = createContext(false);

/** Размеры строк совпадают с .overlay-fan-list в styles.css. */
export function overlayFanCapacity(count: number, height: number): number {
  const row = 24;
  const gap = 4;
  const indicator = 20;
  if (count * row + Math.max(0, count - 1) * gap <= height) return count;
  return Math.max(0, Math.min(count, Math.floor((height - indicator) / (row + gap))));
}

function OverlayFans({ fans, stalledRpm }: { fans: FanSnapshot[]; stalledRpm: number }) {
  const listRef = useRef<HTMLDivElement>(null);
  const [height, setHeight] = useState(0);
  useLayoutEffect(() => {
    const list = listRef.current;
    if (!list) return;
    const measure = (h: number) => setHeight(previous => previous === h ? previous : h);
    measure(list.getBoundingClientRect().height);
    const observer = new ResizeObserver(entries => measure(entries[0].contentRect.height));
    observer.observe(list);
    return () => observer.disconnect();
  }, []);

  const visible = fans.filter(f => f.rpm !== 0);
  const capacity = overlayFanCapacity(visible.length, height);
  const hidden = visible.length - capacity;
  return (
    <section className="card card-fans overlay-fans">
      <div className="overlay-fan-list" ref={listRef}>
        {visible.slice(0, capacity).map(f => {
          const rpm = f.rpm ?? null;
          const stopped = rpm != null && rpm < stalledRpm;
          return (
            <div className={`fan ${stopped ? 'fan-stopped' : ''}`} key={f.id} title={f.context}>
              <span className="fan-name">{f.name}</span>
              <span className={`fan-rpm ${rpm == null || stopped ? 'na' : ''}`}>{rpm == null ? 'N/A' : `${Math.round(rpm)} RPM`}</span>
            </div>
          );
        })}
        {hidden > 0 && <span className="overlay-fans-more" title={`Ещё вентиляторов: ${hidden}`}>+{hidden}</span>}
        {visible.length === 0 && <span className="overlay-fans-empty">нет активных вентиляторов</span>}
      </div>
    </section>
  );
}

export function FansSection({ fans, stalledRpm }: { fans: FanSnapshot[]; stalledRpm: number }) {
  const overlay = useContext(OverlayFansContext);
  if (overlay) return <OverlayFans fans={fans} stalledRpm={stalledRpm} />;
  return (
    <section className="card card-fans">
      <div className="card-head"><h2>FANS</h2><span className="hw-name">{fans.length} шт.</span></div>
      {fans.length === 0 && <div className="chart-empty">вентиляторы не обнаружены</div>}
      <div className="fan-grid">
        {fans.map(f => {
          const rpm = f.rpm ?? null;
          const stopped = rpm != null && rpm < stalledRpm;
          return (
            <div className={`fan ${stopped ? 'fan-stopped' : ''} ${rpm === 0 ? 'fan-zero' : ''}`} key={f.id} title={f.context}>
              <span className="fan-name">{f.name}</span>
              <span className={`fan-rpm ${rpm == null || stopped ? 'na' : ''}`}>{rpm == null ? 'N/A' : `${Math.round(rpm)} RPM`}</span>
            </div>
          );
        })}
      </div>
    </section>
  );
}
