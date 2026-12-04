import type { AppConfigDto, HistorySeriesDto, NetworkSnapshot, SystemSnapshot } from './types';

/**
 * Данные ОДНОГО компьютера: свой WebSocket, свой снапшот, свои буферы графиков.
 * Раньше это жило прямо в сторе в единственном экземпляре, поэтому переключение
 * вкладки стирало историю и увидеть две машины одновременно было нельзя.
 */

export interface KeySeries {
  ts: number[];
  v: (number | null)[];
  unit: string;
}

export type StreamStatus = 'connecting' | 'live' | 'lost';

export function valueOfKey(key: string, snap: SystemSnapshot): number | null {
  const parts = key.split('.');
  if (parts[0] === 'cpu') {
    const c = snap.cpu;
    if (!c) return null;
    switch (parts[1]) {
      case 'temperature': return c.temperature ?? null;
      case 'load': return c.load ?? null;
      case 'p_core_load': return c.p_core_load ?? null;
      case 'e_core_load': return c.e_core_load ?? null;
      case 'power': return c.power ?? null;
      default: return null;
    }
  }
  if (parts[0].startsWith('gpu')) {
    const g = snap.gpus.find(x => x.id === parts[0]) ?? snap.gpu ?? null;
    if (!g) return null;
    switch (parts[1]) {
      case 'temperature': return g.temperature ?? null;
      case 'hotspot': return g.hotspot ?? null;
      case 'load': return g.load ?? null;
      case 'memory_load': return g.memory_load ?? null;
      default: return null;
    }
  }
  if (parts[0] === 'memory') return snap.memory?.load ?? null;
  if (parts[0] === 'storage' && parts[2] === 'temperature') {
    const st = snap.storage.find(s => s.id === parts[1]);
    return st?.temperature ?? null;
  }
  if (parts[0] === 'net') {
    const nics = snap.network ?? [];
    // net.upload / net.download — сумма по интерфейсам; net.<id>.upload — конкретный
    if (parts.length === 2) {
      const pick = (n: NetworkSnapshot) => (parts[1] === 'upload' ? n.upload_bytes_sec : n.download_bytes_sec);
      let sum: number | null = null;
      for (const n of nics) {
        if (snap.source === 'openwrt' && n.id !== 'wan') continue;
        const v = pick(n);
        if (v != null) sum = (sum ?? 0) + v;
      }
      return sum;
    }
    const nic = nics.find(n => n.id === parts[1]);
    if (!nic) return null;
    return (parts[2] === 'upload' ? nic.upload_bytes_sec : nic.download_bytes_sec) ?? null;
  }
  return null;
}

export const BASE_KEYS = [
  'cpu.temperature',
  'cpu.load',
  'cpu.p_core_load',
  'cpu.e_core_load',
  'cpu.power',
  'gpu0.temperature',
  'gpu0.hotspot',
  'gpu0.load',
  'gpu0.memory_load',
  'memory.load',
  'net.upload',
  'net.download'
];

/** Кадры, которые касаются всего приложения, а не конкретной вкладки. */
export interface StreamHooks {
  onChange: () => void;
  onConfig: (cfg: AppConfigDto) => void;
  onGlobalMessage: (msg: { type: string; [k: string]: unknown }) => void;
  onSnapshot: (tabId: string, snap: SystemSnapshot) => void;
  windowMin: () => number;
}

export class TabStream {
  snap: SystemSnapshot | null = null;
  status: StreamStatus = 'connecting';

  private readonly series = new Map<string, KeySeries>();
  private ws: (WebSocket & { __int?: boolean }) | null = null;
  private reconnectTimer: ReturnType<typeof setTimeout> | null = null;
  private closedByUs = false;

  constructor(readonly tabId: string, private readonly hooks: StreamHooks) {}

  connect() {
    const prev = this.ws;
    if (prev) {
      prev.__int = true;
      try { prev.close(); } catch { /* ignore */ }
    }
    this.closedByUs = false;

    const proto = location.protocol === 'https:' ? 'wss' : 'ws';
    const ws = new WebSocket(`${proto}://${location.host}/ws?tab=${encodeURIComponent(this.tabId)}`) as
      WebSocket & { __int?: boolean };
    ws.__int = false;
    this.ws = ws;
    this.status = 'connecting';

    ws.onopen = () => {
      this.status = 'live';
      this.hooks.onChange();
    };

    ws.onmessage = ev => {
      try {
        const msg = JSON.parse(ev.data);
        if (msg.type === 'hello') this.onHello(msg);
        else if (msg.type === 'tick') this.onTick(msg.snapshot);
        else this.hooks.onGlobalMessage(msg);
      } catch { /* битый кадр игнорируем */ }
    };

    ws.onclose = () => {
      if (ws.__int || this.closedByUs) return;
      this.status = 'lost';
      this.hooks.onChange();
      if (this.reconnectTimer == null) {
        this.reconnectTimer = setTimeout(() => {
          this.reconnectTimer = null;
          this.connect();
        }, 2000);
      }
    };

    ws.onerror = () => { try { ws.close(); } catch { /* ignore */ } };
  }

  close() {
    this.closedByUs = true;
    if (this.reconnectTimer) { clearTimeout(this.reconnectTimer); this.reconnectTimer = null; }
    try { this.ws?.close(); } catch { /* ignore */ }
    this.ws = null;
  }

  getSeries(keys: string[]): KeySeries[] {
    return keys.map(k => this.series.get(k)).filter((s): s is KeySeries => !!s);
  }

  hasData(): boolean {
    for (const s of this.series.values()) if (s.ts.length > 1) return true;
    return false;
  }

  /** Обрезка всех буферов под новое окно времени. */
  retrim(windowMin: number) {
    for (const s of this.series.values()) trimKey(s, windowMin, maxCap());
  }

  private onHello(msg: {
    type: 'hello'; tab?: string; config: AppConfigDto;
    snapshot: SystemSnapshot; history: HistorySeriesDto[];
  }) {
    this.hooks.onConfig(msg.config);
    this.hooks.onGlobalMessage(msg as unknown as { type: string });
    this.snap = msg.snapshot;
    this.hooks.onSnapshot(this.tabId, msg.snapshot);
    this.series.clear();

    const cap = maxCap();
    const tset = new Set<number>();
    for (const h of msg.history)
      for (const p of h.points)
        if (p[0] >= nowSec() - cap) tset.add(p[0]);

    const xs = [...tset].sort((a, b) => a - b);
    const posOf = new Map<number, number>();
    xs.forEach((t, i) => posOf.set(t, i));

    const keys = new Set<string>(BASE_KEYS);
    for (const h of msg.history) keys.add(h.key);

    for (const key of keys) {
      const arr: (number | null)[] = new Array(xs.length).fill(null);
      const src = msg.history.find(h => h.key === key);
      if (src) {
        for (const [ts, v] of src.points) {
          const i = posOf.get(ts);
          if (i != null) arr[i] = v;
        }
      }
      // КАЖДОЙ серии — свой массив меток времени. Общий на всех (ts: xs) означал бы,
      // что первая же серия, дописав тик, сдвигает lastT для остальных: они получают
      // `t <= lastT` и замолкают навсегда, а обрезка окна ещё и рассинхронизирует
      // ts с их v. Симптом — «график датчика пропал, а значение в карточке живое».
      this.series.set(key, { ts: [...xs], v: arr, unit: src?.unit ?? '' });
    }
    this.syncDynamicKeys();
    this.status = 'live';
    this.hooks.onChange();
  }

  private onTick(snap: SystemSnapshot) {
    this.snap = snap;
    this.hooks.onSnapshot(this.tabId, snap);
    const t = snap.timestamp;
    this.syncDynamicKeys();

    for (const [key, s] of this.series) {
      const lastT = s.ts.length > 0 ? s.ts[s.ts.length - 1] : 0;
      if (t <= lastT) continue;
      s.ts.push(t);
      s.v.push(valueOfKey(key, snap));
      trimKey(s, this.hooks.windowMin(), maxCap());
    }
    this.hooks.onChange();
  }

  /** storage.<id>, net.<id> и gpuN появляются и исчезают вместе с железом. */
  private syncDynamicKeys() {
    if (!this.snap) return;
    const ensure = (key: string, unit: string) => {
      if (this.series.has(key)) return;
      const templateTs = firstNonEmptyTs(this.series);
      this.series.set(key, {
        ts: templateTs ? [...templateTs] : [],
        v: templateTs ? templateTs.map(() => null) : [],
        unit
      });
    };
    // видеокарта могла появиться позже (второй GPU, remote-вкладка): BASE_KEYS знает
    // только про gpu0, а в истории ключа ещё нет — без этого график так и не заведётся
    for (const g of this.snap.gpus ?? []) {
      const p = `gpu${g.index}`;
      ensure(`${p}.temperature`, '°C');
      ensure(`${p}.hotspot`, '°C');
      ensure(`${p}.load`, '%');
      ensure(`${p}.memory_load`, '%');
    }
    for (const st of this.snap.storage) ensure(`storage.${st.id}.temperature`, '°C');
    for (const nic of this.snap.network ?? []) {
      ensure(`net.${nic.id}.upload`, 'B/s');
      ensure(`net.${nic.id}.download`, 'B/s');
    }
  }
}

export function maxCap(): number {
  return Math.max(180, Math.ceil(60 * 60 * 1.2));
}

function firstNonEmptyTs(map: Map<string, KeySeries>): number[] | null {
  for (const s of map.values()) if (s.ts.length > 0) return s.ts;
  return null;
}

export function trimKey(s: KeySeries, windowMin: number, hardCap: number) {
  const cutoff = nowSec() - Math.max(windowMin * 60 * 1.3, 120);
  let drop = 0;
  while (drop < s.ts.length && s.ts[drop] < cutoff) drop++;
  if (drop > 0) {
    s.ts.splice(0, drop);
    s.v.splice(0, drop);
  }
  if (s.ts.length > hardCap) {
    const over = s.ts.length - hardCap;
    s.ts.splice(0, over);
    s.v.splice(0, over);
  }
}

export function nowSec(): number {
  return Math.floor(Date.now() / 1000);
}
