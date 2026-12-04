import { describe, it, expect, beforeEach } from 'vitest';
import { TabStream, valueOfKey, type StreamHooks } from './tabStream';
import type { AppConfigDto, HistorySeriesDto, SystemSnapshot } from './types';

/**
 * Буферы графиков одного компьютера. Здесь ловится баг, из-за которого у части
 * датчиков график «пропадал»: все серии получали ОДИН массив меток времени,
 * первая же дописанная точка сдвигала lastT для остальных, и они замолкали.
 */

const now = () => Math.floor(Date.now() / 1000);

function config(): AppConfigDto {
  return {
    thresholds: { temperature: { warning: 60, critical: 80 }, load: { warning: 70, critical: 90 }, fanStalledRpm: 200 },
    dashboard: { title: 'TEST', default_window_minutes: 15 },
    server: { port: 8080 },
    collector: { refresh_interval_ms: 1000, source: 'mock' },
    elevated: false,
    debug: false
  };
}

function snapshot(ts: number, load: number, temp: number): SystemSnapshot {
  return {
    timestamp: ts,
    source: 'mock',
    elevated: false,
    online: true,
    cpu: { load, temperature: temp },
    gpus: [],
    storage: [],
    network: [],
    fans: []
  };
}

function history(base: number): HistorySeriesDto[] {
  const points = (f: (i: number) => number): [number, number | null][] =>
    [0, 1, 2].map(i => [base - 3 + i, f(i)]);
  return [
    { key: 'cpu.temperature', unit: '°C', points: points(i => 50 + i) },
    { key: 'cpu.load', unit: '%', points: points(i => 10 + i) }
  ];
}

const hooks = (): StreamHooks => ({
  onChange: () => { },
  onConfig: () => { },
  onGlobalMessage: () => { },
  onSnapshot: () => { },
  windowMin: () => 15
});

/** Приватные обработчики зовём напрямую: WebSocket в тестах не поднимаем. */
type Internals = { onHello: (m: unknown) => void; onTick: (s: SystemSnapshot) => void };

describe('буферы серий', () => {
  let base: number;
  let stream: TabStream;
  let inner: Internals;

  const seriesOf = (key: string) => stream.getSeries([key])[0];

  beforeEach(() => {
    base = now();
    stream = new TabStream('local', hooks());
    inner = stream as unknown as Internals;
    inner.onHello({
      type: 'hello',
      tab: 'local',
      config: config(),
      snapshot: snapshot(base, 10, 50),
      history: history(base)
    });
  });

  it('после hello у каждой серии свой массив меток времени', () => {
    const temp = seriesOf('cpu.temperature');
    const load = seriesOf('cpu.load');

    expect(temp.ts).not.toBe(load.ts);          // именно разные объекты, не только равные
    expect(temp.ts).toEqual(load.ts);
  });

  it('тик дописывает значение ВО ВСЕ серии, а не только в первую', () => {
    const before = seriesOf('cpu.load').v.length;

    inner.onTick(snapshot(base + 1, 42, 61));

    const temp = seriesOf('cpu.temperature');
    const load = seriesOf('cpu.load');
    expect(load.v.length).toBe(before + 1);
    expect(load.v[load.v.length - 1]).toBe(42);
    expect(temp.v[temp.v.length - 1]).toBe(61);
  });

  it('серии остаются выровненными после серии тиков', () => {
    for (let i = 1; i <= 20; i++) inner.onTick(snapshot(base + i, 30 + i, 50 + i));

    for (const key of ['cpu.temperature', 'cpu.load', 'memory.load']) {
      const s = seriesOf(key);
      expect(s.ts.length, `${key}: ts и v разъехались`).toBe(s.v.length);
      expect(s.ts[s.ts.length - 1]).toBe(base + 20);
    }
  });

  it('ключ без истории всё равно набирает точки с тиков', () => {
    // memory.load есть в BASE_KEYS, но в history его нет
    expect(seriesOf('memory.load').v.every(v => v === null)).toBe(true);

    inner.onTick({ ...snapshot(base + 1, 42, 61), memory: { load: 73 } });

    const after = seriesOf('memory.load');
    expect(after.v[after.v.length - 1]).toBe(73);
  });

  it('повторный тик с той же меткой времени не дублирует точку', () => {
    const len = seriesOf('cpu.load').ts.length;
    inner.onTick(snapshot(base + 1, 42, 61));
    inner.onTick(snapshot(base + 1, 99, 99));

    const s = seriesOf('cpu.load');
    expect(s.ts.length).toBe(len + 1);
    expect(s.v[s.v.length - 1]).toBe(42);
  });

  it('появившийся позже GPU получает свои серии', () => {
    expect(stream.getSeries(['gpu1.temperature'])).toHaveLength(0);

    const snap = snapshot(base + 1, 42, 61);
    snap.gpus = [
      { index: 0, id: 'gpu0', name: 'A', vendor: 'nvidia', discrete: true, temperature: 60 },
      { index: 1, id: 'gpu1', name: 'B', vendor: 'intel', discrete: false, temperature: 45 }
    ];
    inner.onTick(snap);

    const g1 = seriesOf('gpu1.temperature');
    expect(g1).toBeDefined();
    expect(g1.ts.length).toBe(g1.v.length);
  });
});

describe('несколько компьютеров сразу', () => {
  it('потоки разных вкладок независимы', () => {
    const base = now();
    const a = new TabStream('local', hooks());
    const b = new TabStream('remote-1', hooks());
    const innerA = a as unknown as Internals;
    const innerB = b as unknown as Internals;

    const hello = (s: Internals, load: number) => s.onHello({
      type: 'hello', config: config(), snapshot: snapshot(base, load, 50), history: history(base)
    });
    hello(innerA, 10);
    hello(innerB, 10);

    innerA.onTick(snapshot(base + 1, 11, 51));
    innerB.onTick(snapshot(base + 1, 88, 77));

    const la = a.getSeries(['cpu.load'])[0];
    const lb = b.getSeries(['cpu.load'])[0];
    expect(la.v[la.v.length - 1]).toBe(11);
    expect(lb.v[lb.v.length - 1]).toBe(88);
    expect(a.snap?.cpu?.load).toBe(11);
    expect(b.snap?.cpu?.load).toBe(88);
  });

  it('снапшот вкладки помечается своим id', () => {
    const seen: string[] = [];
    const s = new TabStream('remote-2', { ...hooks(), onSnapshot: id => seen.push(id) });
    (s as unknown as Internals).onTick(snapshot(now(), 1, 2));
    expect(seen).toEqual(['remote-2']);
  });
});

describe('valueOfKey', () => {
  it('читает метрики всех секций снапшота', () => {
    const snap = snapshot(now(), 42, 61);
    snap.gpus = [{ index: 0, id: 'gpu0', name: 'A', vendor: 'nvidia', discrete: true, hotspot: 70 }];
    snap.memory = { load: 55 };
    snap.storage = [{ id: 'hdd-0', model: 'X', media: 'HDD', temperature: 34 }];
    snap.network = [
      { id: 'eth0', name: 'Ethernet', kind: 'Ethernet', upload_bytes_sec: 100, download_bytes_sec: 900 },
      { id: 'wifi', name: 'Wi-Fi', kind: 'Wi-Fi', upload_bytes_sec: 50, download_bytes_sec: null }
    ];

    expect(valueOfKey('cpu.load', snap)).toBe(42);
    expect(valueOfKey('gpu0.hotspot', snap)).toBe(70);
    expect(valueOfKey('memory.load', snap)).toBe(55);
    expect(valueOfKey('storage.hdd-0.temperature', snap)).toBe(34);
    expect(valueOfKey('net.upload', snap)).toBe(150);
    expect(valueOfKey('net.download', snap)).toBe(900);
    expect(valueOfKey('cpu.flux', snap)).toBeNull();
  });
});
