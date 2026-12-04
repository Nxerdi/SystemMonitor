import { useMemo, useState, useSyncExternalStore } from 'react';
import { fpsStore, selectFpsProcess, type FrameTimeSample } from '../fps';

function FrametimeGraph({ samples }: { samples: FrameTimeSample[] }) {
  const graph = useMemo(() => {
    if (!samples.length) return null;
    const end = samples[samples.length - 1].timestamp_ms;
    const max = Math.max(20, ...samples.map(p => p.duration_ms));
    const path = samples.map((p, i) => {
      const x = 36 + (p.timestamp_ms - end + 10_000) / 10_000 * 552;
      const y = 138 - p.duration_ms / max * 118;
      const command = i === 0 || p.timestamp_ms - samples[i - 1].timestamp_ms > 1000 ? 'M' : 'L';
      return `${command}${x.toFixed(1)},${y.toFixed(1)}`;
    }).join(' ');
    return { max, path };
  }, [samples]);
  if (!graph) return <div className="fps-message">Накопление истории кадров…</div>;
  return <svg className="fps-graph" viewBox="0 0 600 160" role="img" aria-label="Время каждого кадра за последние 10 секунд, миллисекунды">
    <path className="fps-grid" d="M36 20H588 M36 79H588 M36 138H588" />
    <text x="2" y="24">{graph.max.toFixed(0)}</text><text x="8" y="142">0</text>
    <text x="36" y="157">−10 с</text><text x="542" y="157">сейчас</text>
    <path className="fps-line" d={graph.path} />
  </svg>;
}

export function FpsCard({ id, chart = false }: { id: string; chart?: boolean }) {
  const state = useSyncExternalStore(fpsStore.subscribe, fpsStore.getSnapshot);
  const key = `sm.fps.process.${id}`;
  const [selection, setSelection] = useState(() => {
    try { return localStorage.getItem(key) ?? 'auto'; } catch { return 'auto'; }
  });
  const process = selectFpsProcess(state.status, selection);
  const names = [...new Set(state.status?.processes.map(p => p.process_name) ?? [])];
  const message = state.error ?? (!state.status ? 'Подключение…'
    : !state.status.supported ? `FPS недоступен: ${state.status.error ?? 'сборщик запускается'}`
    : !process ? selection === 'auto' ? 'Ожидание игры • можно выбрать процесс вручную' : 'Процесс не передаёт кадры'
    : null);
  const number = (n: number | null) => n == null ? '—' : n.toFixed(1);
  return <div className={`fps-card ${chart ? 'fps-card-chart' : ''}`}>
    <div className="fps-controls" data-no-drag>
      <select aria-label="Процесс для FPS" value={selection} onPointerDown={e => e.stopPropagation()}
        onChange={e => { setSelection(e.target.value); try { localStorage.setItem(key, e.target.value); } catch { /* unavailable */ } }}>
        <option value="auto">Авто — запущенная игра</option>
        {selection !== 'auto' && !names.includes(selection) && <option value={selection}>{selection} (нет кадров)</option>}
        {names.map(name => <option key={name} value={name}>{name}</option>)}
      </select>
    </div>
    {message ? <div className="fps-message">{message}</div> : process && <>
      <div className="fps-process">{process.process_name} <span>• локальный ПК</span></div>
      <div className="fps-metrics">
        <div><strong>{number(process.fps)}</strong><span>FPS</span></div>
        <div><strong>{number(process.frametime_ms)}</strong><span>мс / кадр</span></div>
      </div>
      {chart ? <FrametimeGraph samples={state.history[process.pid] ?? []} /> :
        <div className="fps-lows" title="Средний FPS по самым медленным 1% / 0.1% интервалов за 30 секунд. Нужно минимум 100 / 1000 интервалов.">
          <span>1% low <b>{number(process.low1_pct_fps)}</b></span>
          <span>0.1% low <b>{number(process.low01_pct_fps)}</b></span>
        </div>}
    </>}
  </div>;
}
