import uPlot from 'uplot';
import 'uplot/dist/uPlot.min.css';
import { useEffect, useMemo, useReducer, useRef, useState } from 'react';
import { store, type KeySeries } from '../store';
import { fmtInt, fmtRate, STATUS_COLOR, statusOf } from '../format';
import { currentTheme, onThemeChange, palette, UPLOT_THEMES } from '../theme';
import type { Thresholds } from '../types';

const HEIGHT = 200;

export interface ChartDef {
  title: string;
  keys: string[];
  labels?: string[];
  unit: string;
  kind: 'temperature' | 'load' | 'health' | 'none';
  dynamic?: 'storage';
  /** значения — байты/с: подписи и ось форматируются как скорость */
  rate?: boolean;
}

interface Aligned {
  data: uPlot.AlignedData;
  cur: (number | null)[];
  min: (number | null)[];
  max: (number | null)[];
  empty: boolean;
}

function alignSeries(list: KeySeries[], windowMin: number, hardCap: number): Aligned {
  const cutoff = Math.floor(Date.now() / 1000) - windowMin * 60;
  const tset = new Set<number>();
  for (const s of list)
    for (let i = 0; i < s.ts.length; i++)
      if (s.ts[i] >= cutoff && !tset.has(s.ts[i])) {
        if (tset.size >= hardCap) break;
        tset.add(s.ts[i]);
      }
  const xs = [...tset].sort((a, b) => a - b);
  if (xs.length === 0 || list.length === 0) {
    return { data: [[] as number[]], cur: [], min: [], max: [], empty: true };
  }
  const posOf = new Map<number, number>();
  xs.forEach((t, i) => posOf.set(t, i));

  const ys: (number | null)[][] = list.map(() => new Array(xs.length).fill(null));
  list.forEach((s, si) => {
    for (let i = 0; i < s.ts.length; i++) {
      const p = posOf.get(s.ts[i]);
      if (p != null) ys[si][p] = s.v[i];
    }
  });

  const cur: (number | null)[] = [];
  const mn: (number | null)[] = [];
  const mx: (number | null)[] = [];
  for (const y of ys) {
    let last: number | null = null;
    let lo: number | null = null;
    let hi: number | null = null;
    for (const v of y) {
      if (v == null) continue;
      last = v;
      lo = lo == null ? v : Math.min(lo, v);
      hi = hi == null ? v : Math.max(hi, v);
    }
    cur.push(last);
    mn.push(lo);
    mx.push(hi);
  }
  return {
    // uPlot с time:true ждёт секунды (раньше сюда шли миллисекунды: окно в 15 минут выглядело как 10 суток, и ось подписывалась датами и «5am»)
    data: [xs, ...ys],
    cur,
    min: mn,
    max: mx,
    empty: false
  };
}

export function keyLabel(k: string): string {
  const map: Record<string, string> = {
    'cpu.temperature': 'CPU',
    'cpu.load': 'CPU',
    'cpu.p_core_load': 'P-Core',
    'cpu.e_core_load': 'E-Core',
    'gpu0.temperature': 'GPU',
    'gpu0.hotspot': 'Hot Spot',
    'gpu0.load': 'GPU',
    'memory.load': 'RAM'
  };
  return map[k] ?? k.split('.').slice(1).join(' ');
}

function yRange(kind: ChartDef['kind']): uPlot.Scale.Range {
  return (_u, dmin, dmax) => {
    if (dmin == null || dmax == null) return [0, 100];
    let lo = dmin;
    let hi = dmax;
    if (kind === 'load') {
      lo = Math.min(0, lo);
      hi = Math.max(hi, 5);
    }
    const pad = Math.max((hi - lo) * 0.14, kind === 'load' ? 2 : 1.5);
    return [Math.max(0, lo - pad), hi + pad];
  };
}

export function ChartCard({ def, tab }: { def: ChartDef; tab?: string }) {
  const tabId = tab ?? store.activeTab;
  const wrapRef = useRef<HTMLDivElement>(null);
  const plotRef = useRef<uPlot | null>(null);
  const [, force] = useReducer((x: number) => x + 1, 0);
  const [themeTick, setThemeTick] = useState(0);
  const [stats, setStats] = useState<{ cur: (number | null)[]; min: (number | null)[]; max: (number | null)[] }>({ cur: [], min: [], max: [] });
  const th = store.cfg?.thresholds ?? null;

  useEffect(() => onThemeChange(() => setThemeTick(t => t + 1)), []);

  const isDynamic = def.dynamic === 'storage';
  const dynKeys = useDynamicKeys(isDynamic, tabId);

  const keys = isDynamic ? dynKeys.keys : def.keys;
  const labels = isDynamic ? dynKeys.labels : def.labels ?? def.keys.map(keyLabel);
  // tabId в подписи: сменили компьютер у виджета — график пересоздаётся с нуля
  const sig = keys.join('|') + '#' + labels.join('|') + '#' + themeTick + '#' + tabId;

  useEffect(() => {
    const el = wrapRef.current;
    if (!el) return;
    const colors = palette();
    const ut = UPLOT_THEMES[currentTheme()];

    const opts: uPlot.Options = {
      width: el.clientWidth || 600,
      height: el.clientHeight || HEIGHT,
      tzDate: ts => new Date(ts * 1000),
      legend: { show: true, live: true, isolate: false },
      cursor: {
        drag: { setScale: false, x: false },
        points: { size: 5, width: 1.6 }
      },
      scales: { x: { time: true }, y: { range: yRange(def.kind) } },
      axes: [
        {
          stroke: ut.axis,
          grid: { stroke: ut.grid, width: 1 },
          ticks: { stroke: ut.tick },
          font: '11px system-ui',
          space: 70
        },
        {
          stroke: ut.axis,
          grid: { stroke: ut.grid, width: 1 },
          ticks: { stroke: ut.tick },
          font: '11px system-ui',
          side: 1,
          ...(def.rate ? { values: (_u, ticks) => ticks.map(v => fmtRate(v)) } : {})
        }
      ],
      series: [
        {},
        ...labels.map((label, i) => ({
          label,
          stroke: colors[i % colors.length],
          width: 1.7,
          spanGaps: true,
          points: { show: false }
        }))
      ]
    };

    const up = new uPlot(opts, [[], ...labels.map(() => [])], el);
    plotRef.current = up;

    // Размер графика = размер контейнера минус легенда uPlot. Раньше стояло «высота − 46 > 100»: у небольших плиток (две строки
    // сетки) условие не выполнялось никогда, и после изменения ширины окна или плитки график оставался старой ширины.
    const fit = () => {
      const w = el.clientWidth;
      const legend = (up.root.querySelector('.u-legend') as HTMLElement | null)?.offsetHeight ?? 0;
      const h = el.clientHeight - legend;
      if (w < 50 || h < 40) return;
      if (w !== up.width || h !== up.height) up.setSize({ width: w, height: h });
    };
    const ro = new ResizeObserver(fit);
    ro.observe(el);
    fit();

    const refresh = () => {
      const aligned = alignSeries(store.getSeriesFor(tabId, keys), store.windowMin, 4000);
      if (!aligned.empty && aligned.data.length === labels.length + 1) up.setData(aligned.data);
      setStats(prev => {
        const same = prev.cur.length === aligned.cur.length &&
          prev.cur.every((v, i) => v === aligned.cur[i]) &&
          prev.min.every((v, i) => v === aligned.min[i]) &&
          prev.max.every((v, i) => v === aligned.max[i]);
        return same ? prev : { cur: aligned.cur, min: aligned.min, max: aligned.max };
      });
    };
    // график пересоздаётся при смене темы, вкладки или хоста: без немедленного заполнения он пуст до следующего тика
    refresh();
    const unsub = store.subscribe(refresh);

    return () => {
      ro.disconnect();
      unsub();
      up.destroy();
      plotRef.current = null;
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [sig]);

  const th2 = store.cfg?.thresholds ?? null;
  const unitSuffix = def.unit === '%' ? '%' : def.unit === '°C' ? '°C' : '';
  const showVal = (v: number | null) => (def.rate ? fmtRate(v) : `${fmtInt(v)}${unitSuffix}`);

  if (isDynamic && keys.length === 0) {
    return <div className="chart-empty">данные о дисках недоступны</div>;
  }

  return (
    <div className="chart-card">
      <div className="chart-head">
        <span className="chart-title">{def.title}</span>
        <span className="chart-stats">
          {stats.cur.map((c, i) => (
            <span key={i} className="chart-stat">
              <b style={{ color: STATUS_COLOR[statusOf(c, def.kind, th2)] }}>{showVal(c)}</b>
              <small>min {showVal(stats.min[i])} · max {showVal(stats.max[i])}</small>
            </span>
          ))}
          {stats.cur.length === 0 && <span className="na">N/A</span>}
        </span>
      </div>
      <div ref={wrapRef} className="chart-wrap" />
    </div>
  );
}

function useDynamicKeys(enabled: boolean, tabId: string): { keys: string[]; labels: string[] } {
  const [, force] = useReducer((x: number) => x + 1, 0);
  useEffect(() => store.subscribe(force), []);
  void enabled;
  return useMemo(
    () => ({ keys: store.storageKeys(tabId), labels: store.storageLabels(tabId) }),
    // eslint-disable-next-line react-hooks/exhaustive-deps
    [tabId, store.snapFor(tabId)?.storage.map(s => s.id).join(','), force]
  );
}

export const CHART_BY_TYPE = (type: string): ChartDef | null => {
  const map: Record<string, ChartDef> = {
    'chart.cpu.temp': { title: 'CPU Temperature', keys: ['cpu.temperature'], unit: '°C', kind: 'temperature' },
    'chart.cpu.load': { title: 'CPU Load', keys: ['cpu.load'], unit: '%', kind: 'load' },
    'chart.cpu.pe': { title: 'P/E', keys: ['cpu.p_core_load', 'cpu.e_core_load'], labels: ['P-Core', 'E-Core'], unit: '%', kind: 'load' },
    'chart.cpu.power': { title: 'CPU Power', keys: ['cpu.power'], unit: 'W', kind: 'none' },
    'chart.gpu.temp': { title: 'GPU Temperature', keys: ['gpu0.temperature'], unit: '°C', kind: 'temperature' },
    'chart.gpu.hotspot': { title: 'GPU Hot Spot', keys: ['gpu0.hotspot'], unit: '°C', kind: 'temperature' },
    'chart.gpu.load': { title: 'GPU Load', keys: ['gpu0.load'], unit: '%', kind: 'load' },
    'chart.mem.load': { title: 'RAM Load', keys: ['memory.load'], unit: '%', kind: 'load' },
    'chart.drive.temp': { title: 'Drive Temperature', keys: [], unit: '°C', kind: 'temperature', dynamic: 'storage' },
    'chart.net.throughput': {
      title: 'Network Throughput',
      keys: ['net.download', 'net.upload'],
      labels: ['Download', 'Upload'],
      unit: 'B/s',
      kind: 'none',
      rate: true
    }
  };
  return map[type] ?? null;
};
