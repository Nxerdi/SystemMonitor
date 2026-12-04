// Буферы истории метрик на клиенте.
//
// ВАЖНО (пункт 38 в DEVELOPMENT.md): раньше каждая серия хранила собственную пару
// массивов { ts, v }, но в onHello ВСЕМ сериям присваивалась ССЫЛКА на один и тот же
// массив ts. Первый же тик (onTick перебирает серии по порядку вставки) дописывал
// точку в общий ts через первую серию — и все остальные серии видели свой lastT уже
// сдвинутым, срабатывало `t <= lastT` и они замолкали НАВСЕГДА. Симптом: у пользователя
// рисовался только первый график из BASE_KEYS (cpu.temperature), а cpu.load и прочие
// показывали N/A.
//
// Теперь модель другая: ОДНА общая шкала времени `ts` и по массиву значений `v` на
// каждый ключ, жёстко выровненные по индексу — инвариант `v.length === ts.length`
// поддерживается во всех операциях. Дописывание тика идёт сразу по всем ключам.

export interface KeySeries {
  ts: number[];
  v: (number | null)[];
  unit: string;
}

export interface HistoryInput {
  key: string;
  unit: string;
  points: [number, number | null][];
}

interface Col {
  v: (number | null)[];
  unit: string;
}

/**
 * Общая шкала времени + значения метрик по ключам.
 * Инвариант: для любого ключа `col.v.length === ts.length`.
 */
export class SeriesBuffer {
  ts: number[] = [];
  private cols = new Map<string, Col>();

  get lastTs(): number {
    return this.ts.length > 0 ? this.ts[this.ts.length - 1] : 0;
  }

  get keys(): string[] {
    return [...this.cols.keys()];
  }

  clear(): void {
    this.ts = [];
    this.cols.clear();
  }

  /** Пересобрать из истории hello + обязательного набора ключей. */
  reset(history: HistoryInput[], baseKeys: readonly string[], capSeconds: number, nowSec: number): void {
    this.cols.clear();

    const tset = new Set<number>();
    for (const h of history)
      for (const p of h.points)
        if (p[0] >= nowSec - capSeconds) tset.add(p[0]);
    const xs = [...tset].sort((a, b) => a - b);
    this.ts = xs;

    const posOf = new Map<number, number>();
    xs.forEach((t, i) => posOf.set(t, i));

    const keys = new Set<string>(baseKeys);
    for (const h of history) keys.add(h.key);

    for (const key of keys) {
      const v: (number | null)[] = new Array(xs.length).fill(null);
      const src = history.find(h => h.key === key);
      if (src) {
        for (const [t, val] of src.points) {
          const i = posOf.get(t);
          if (i != null) v[i] = val;
        }
      }
      this.cols.set(key, { v, unit: src?.unit ?? '' });
    }
  }

  /** Ключ существует и выровнен по ts (для железа, появившегося позже старта). */
  ensure(key: string, unit: string): void {
    const col = this.cols.get(key);
    if (!col) {
      this.cols.set(key, { v: new Array(this.ts.length).fill(null), unit });
      return;
    }
    if (!col.unit && unit) col.unit = unit;
    // страховка инварианта
    while (col.v.length < this.ts.length) col.v.unshift(null);
    if (col.v.length > this.ts.length) col.v.splice(0, col.v.length - this.ts.length);
  }

  /**
   * Добавить тик. `read(key)` возвращает значение метрики из снапшота.
   * Возврат false — тик отброшен (дубль по времени или пустой снапшот).
   */
  append(t: number, read: (key: string) => number | null): boolean {
    if (!Number.isFinite(t) || t <= 0) return false;
    const last = this.lastTs;
    if (t === last) return false;
    if (t < last) {
      // бэкенд перезапущен / часы прыгнули назад: срезаем «будущие» точки и продолжаем,
      // иначе серия замолкала бы навсегда
      let keep = this.ts.length;
      while (keep > 0 && this.ts[keep - 1] >= t) keep--;
      this.ts.length = keep;
      for (const col of this.cols.values()) col.v.length = keep;
    }
    this.ts.push(t);
    for (const [key, col] of this.cols) col.v.push(read(key));
    return true;
  }

  /** Окно + жёсткий предел; ts и все серии режутся синхронно с головы. */
  trim(windowMin: number, hardCap: number, nowSec: number): void {
    const cutoff = nowSec - Math.max(windowMin * 60 * 1.3, 120);
    let drop = 0;
    while (drop < this.ts.length && this.ts[drop] < cutoff) drop++;
    if (this.ts.length - drop > hardCap) drop = this.ts.length - hardCap;
    if (drop <= 0) return;
    this.ts.splice(0, drop);
    for (const col of this.cols.values()) col.v.splice(0, drop);
  }

  get(key: string): KeySeries | undefined {
    const col = this.cols.get(key);
    return col ? { ts: this.ts, v: col.v, unit: col.unit } : undefined;
  }

  /** Сколько точек на общей шкале. */
  get length(): number {
    return this.ts.length;
  }
}
