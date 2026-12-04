import { useEffect, useRef, useState, type PointerEvent } from 'react';
import type { TuningDevice, TuningSettings, VfEdit } from '../gpuControl';

export function GpuVfEditor({ device, settings, onChange, disabled }: {
  device: TuningDevice; settings: TuningSettings; onChange: (patch: Partial<TuningSettings>) => void; disabled: boolean;
}) {
  const [selection, setSelection] = useState(64);
  const drag = useRef<{ index: number; id: number; startY: number; scale: number; mhz: number; next?: number; target: SVGSVGElement } | null>(null);
  const [preview, setPreview] = useState<{ index: number; mhz: number } | null>(null);
  const [history, setHistory] = useState<{ current: VfEdit[]; past: VfEdit[][]; future: VfEdit[][] } | null>(null);
  const [zoom, setZoom] = useState(1);
  const [pan, setPan] = useState(50);
  const points = device.vf_curve?.points ?? [];
  const selected = points.find(p => p.index === selection) ?? points[Math.floor(points.length / 2)];
  const editing = !!settings.vf_curve;
  const edits = settings.vf_curve ?? points.map(({ index, voltage_uv, offset_khz }) => ({ index, voltage_uv, offset_khz }));
  const freq = (i: number) => preview?.index === i ? preview.mhz * 1000 : points[i].frequency_khz - points[i].offset_khz + (edits[i]?.offset_khz ?? points[i].offset_khz);
  const selectedPosition = selected ? points.indexOf(selected) : 0;
  const selectedFrequency = selected ? freq(selectedPosition) / 1000 : 0;
  const w = 880, h = 260, left = 56, bottom = 30, top = 14, right = 12;
  const low = points[0]?.voltage_uv ?? 450000, high = points[points.length - 1]?.voltage_uv ?? 1250000;
  const range = Math.max(1, high - low) / zoom;
  const xmin = low + (high - low - range) * pan / 100, xmax = xmin + range;
  const ymax = Math.max(2250, Math.ceil((Math.max(...points.map(p => p.frequency_khz), 0) / 1000 + 400) / 250) * 250);
  const x = (voltage: number) => left + (voltage - xmin) / (xmax - xmin) * (w - left - right);
  const y = (khz: number) => h - bottom - khz / (ymax * 1000) * (h - top - bottom);
  const currentHistory = history?.current === settings.vf_curve ? history : null;
  const commit = (next: VfEdit[]) => {
    if (next.every((point, i) => point.offset_khz === edits[i]?.offset_khz)) return;
    setHistory({ current: next, past: [...(currentHistory?.past ?? []).slice(-49), edits], future: [] });
    onChange({ vf_curve: next });
  };
  const step = (undo: boolean) => {
    if (!currentHistory) return;
    const { past, future } = currentHistory;
    const stack = undo ? past : future;
    const next = stack[stack.length - 1];
    if (!next) return;
    setHistory({ current: next, past: undo ? past.slice(0, -1) : [...past, edits], future: undo ? [...future, edits] : future.slice(0, -1) });
    onChange({ vf_curve: next });
  };
  const changePoint = (index: number, mhz: number) => {
    if (!editing || disabled || index === 0 || !Number.isFinite(mhz)) return;
    const point = points[index]; if (!point) return;
    commit(edits.map((edit, i) => i === index ? { ...edit, offset_khz: Math.round(mhz * 1000 - point.frequency_khz + point.offset_khz) } : edit));
  };
  const flatten = () => {
    if (!selected || selected.index === 0) return;
    commit(edits.map((edit, i) => i >= selectedPosition ? { ...edit, offset_khz: Math.round(selectedFrequency * 1000 - points[i].frequency_khz + points[i].offset_khz) } : edit));
  };
  const release = () => {
    const action = drag.current;
    drag.current = null;
    if (action?.target.hasPointerCapture(action.id)) action.target.releasePointerCapture(action.id);
  };
  const cancel = () => { release(); setPreview(null); };
  useEffect(() => {
    const escape = (e: KeyboardEvent) => {
      if (e.key !== 'Escape' || !drag.current) return;
      e.preventDefault();
      cancel();
    };
    window.addEventListener('blur', cancel);
    window.addEventListener('keydown', escape, true);
    return () => {
      window.removeEventListener('blur', cancel);
      window.removeEventListener('keydown', escape, true);
      release();
    };
  }, []);
  useEffect(() => { cancel(); }, [disabled, settings.vf_curve]);
  const move = (e: PointerEvent<SVGSVGElement>) => {
    const action = drag.current;
    if (!action || action.id !== e.pointerId) return;
    if (!(e.buttons & 1)) { cancel(); return; }
    const difference = action.startY - e.clientY;
    const point = points[action.index];
    const base = (point.frequency_khz - point.offset_khz) / 1000;
    const mhz = Math.round((action.mhz + difference * action.scale) / 15) * 15;
    action.next = Math.abs(difference) < 3 ? undefined : Math.max(100, base - 1000, Math.min(4000, base + 1000, mhz));
    setPreview(action.next === undefined ? null : { index: action.index, mhz: action.next });
  };
  return <section className="gpu-vf gpu-settings-block"><div className="gpu-vf-heading"><div><h3>Кривая ядра · напряжение / частота</h3>
    <p className="gpu-muted">{points.length ? `${points.length} точек из драйвера NVIDIA. По горизонтали — напряжение, по вертикали — частота.` : device.vf_unavailable ?? 'Драйвер не предоставляет редактор V/F этой карты.'}</p></div>
    {!!points.length && <button type="button" className={`btn ${editing ? 'btn-active' : ''}`} disabled={disabled} onClick={() => onChange(editing
      ? { vf_curve: null, core_offset_mhz: device.core_range ? device.current.core_offset_mhz : null }
      : { vf_curve: structuredClone(edits), core_offset_mhz: null })}>{editing ? 'Не менять кривую' : 'Редактировать V/F'}</button>}
  </div>
    {!!points.length && <>
      <div className="gpu-vf-controls">
        <label>Масштаб напряжения <select aria-label="Масштаб напряжения" value={zoom} onChange={e => setZoom(Number(e.target.value))}>
          {[1, 2, 4, 8].map(value => <option key={value} value={value}>{value}×</option>)}
        </select></label>
        {zoom > 1 && <label>Область напряжений <input type="range" min="0" max="100" value={pan} onChange={e => setPan(Number(e.target.value))} /></label>}
      </div>
      <svg className={`gpu-vf-chart ${editing ? 'editing' : ''}`} viewBox={`0 0 ${w} ${h}`} role="img" aria-label="Кривая напряжение частота видеокарты"
        onPointerDown={e => {
          if (e.button !== 0 || !e.isPrimary || drag.current) return;
          const hit = (e.target as Element).closest('[data-vf-point]');
          if (!hit) return;
          const index = Number(hit.getAttribute('data-vf-point'));
          setSelection(points[index].index);
          if (!editing || disabled || index === 0) return;
          const target = e.currentTarget;
          const scale = target.getScreenCTM()?.d;
          if (!scale || !target.getBoundingClientRect().height) return;
          e.preventDefault();
          target.setPointerCapture(e.pointerId);
          drag.current = { index, id: e.pointerId, startY: e.clientY, scale: ymax / (h - top - bottom) / scale, mhz: freq(index) / 1000, target };
        }} onPointerMove={move} onPointerUp={e => {
          const action = drag.current;
          if (action?.id !== e.pointerId) return;
          if (action.next !== undefined) changePoint(action.index, action.next);
          cancel();
        }} onPointerCancel={e => { if (drag.current?.id === e.pointerId) cancel(); }}
        onLostPointerCapture={e => { if (drag.current?.id === e.pointerId) cancel(); }}
        onDragStart={e => e.preventDefault()}>
        {[500, 1000, 1500, 2000, 2500, 3000].filter(v => v < ymax).map(v => <g key={v}><line x1={left} x2={w - right} y1={y(v * 1000)} y2={y(v * 1000)} /><text x={left - 10} y={y(v * 1000) + 4} textAnchor="end">{v}</text></g>)}
        {Array.from({ length: 6 }, (_, i) => xmin + i * range / 5).map(v => <g key={v}><line x1={x(v)} x2={x(v)} y1={top} y2={h - bottom} /><text x={x(v)} y={h - 8} textAnchor="middle">{Math.round(v / 1000)}</text></g>)}
        <text x="7" y="15">МГц</text><text x={w - 25} y={h - 8}>мВ</text>
        <svg x={left} y={top} width={w - left - right} height={h - bottom - top} viewBox={`${left} ${top} ${w - left - right} ${h - bottom - top}`}>
          <polyline className="gpu-vf-current" points={points.map(p => `${x(p.voltage_uv)},${y(p.frequency_khz)}`).join(' ')} />
          <polyline className="gpu-vf-draft" points={points.map((p, i) => `${x(p.voltage_uv)},${y(freq(i))}`).join(' ')} />
          {points.map((p, i) => p.voltage_uv >= xmin && p.voltage_uv <= xmax && <circle key={p.index} data-vf-point={i} cx={x(p.voltage_uv)} cy={y(freq(i))} r={p.index === selected?.index ? 5 : 2.6} className={p.index === selected?.index ? 'selected' : ''} />)}
          {selected && <line className="gpu-vf-cursor" x1={x(selected.voltage_uv)} x2={x(selected.voltage_uv)} y1={top} y2={h - bottom} />}
        </svg>
      </svg>
      <div className="gpu-vf-legend"><span>··· В драйвере</span><span>— В форме</span><span>{editing ? 'Перетаскивайте точки вверх/вниз или вводите частоту числом.' : 'Выберите точку на графике для просмотра.'}</span></div>
      <fieldset disabled={disabled} className="gpu-vf-controls">
        <label>Точка напряжения<select aria-label="Точка напряжения V/F" value={selected?.index ?? ''} onChange={e => setSelection(Number(e.target.value))}>
          {points.map(p => <option key={p.index} value={p.index}>{(p.voltage_uv / 1000).toFixed(2)} мВ · #{p.index}</option>)}
        </select></label>
        <label>Частота, МГц<input aria-label="Частота точки V/F" type="number" min="100" max="4000" step="1" value={Math.round(selectedFrequency * 10) / 10} disabled={!editing || selected?.index === 0} onChange={e => changePoint(selectedPosition, Number(e.target.value))} /></label>
        <button type="button" className="btn" disabled={!editing || selected?.index === 0} onClick={flatten}>Выровнять справа</button>
        <button type="button" className="btn" disabled={!editing || !currentHistory?.past.length} onClick={() => step(true)}>Отменить шаг</button>
        <button type="button" className="btn" disabled={!editing || !currentHistory?.future.length} onClick={() => step(false)}>Повторить шаг</button>
        <button type="button" className="btn" disabled={!editing} onClick={() => commit(points.map(({ index, voltage_uv, offset_khz }) => ({ index, voltage_uv, offset_khz })))}>Взять кривую из драйвера</button>
      </fieldset>
      <p className="gpu-muted">Напряжения точек фиксированы драйвером. «Выровнять справа» задаёт выбранную частоту всем точкам с большим напряжением. Первая точка защищена. NVIDIA GPU Boost может сдвигать фактическую кривую с температурой. Изменения проходят общее 60-секундное испытание и сохраняются в профиле.</p>
    </>}
  </section>;
}
