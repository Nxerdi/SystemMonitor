import { afterEach, describe, expect, it, vi } from 'vitest';
import { FpsStore, mergeFrameTimes, selectFpsProcess, type FpsProcess, type FpsStatus } from './fps';

afterEach(() => { vi.useRealTimers(); vi.unstubAllGlobals(); });

const game: FpsProcess = { pid: 5, process_name: 'dota2', fps: 60, frametime_ms: 16.7, low1_pct_fps: null, low01_pct_fps: null, sample_count: 60 };
const browser = { ...game, pid: 6, process_name: 'chrome', fps: 144 };
const status: FpsStatus = { supported: true, error: null, collected_at: 100, processes: [browser, game], game_process_id: 5 };
describe('FPS process selection and frame history', () => {
  it('chooses the game instead of the fastest process', () => {
    expect(selectFpsProcess(status, 'auto')).toBe(game);
    expect(selectFpsProcess(status, 'chrome')).toBe(browser);
    expect(selectFpsProcess({ ...status, game_process_id: null }, 'auto')).toBeUndefined();
    expect(selectFpsProcess(null, 'auto')).toBeUndefined();
  });
  it('does not switch a missing manual selection to another process', () => {
    expect(selectFpsProcess({ ...status, processes: [browser] }, 'dota2')).toBeUndefined();
  });
  it('deduplicates overlapping polling windows', () => {
    const point = (t: number) => ({ timestamp_ms: t, duration_ms: 10 });
    expect(mergeFrameTimes([point(10), point(20)], [point(20), point(30)]))
      .toEqual([point(10), point(20), point(30)]);
  });
  it('resets history when the collection session restarts', () => {
    expect(mergeFrameTimes([{ timestamp_ms: 90000, duration_ms: 20 }], [{ timestamp_ms: 10, duration_ms: 10 }]))
      .toEqual([{ timestamp_ms: 10, duration_ms: 10 }]);
  });
  it('bounds history and rejects invalid intervals', () => {
    const data = Array.from({ length: 7000 }, (_, i) => ({ timestamp_ms: i * 2, duration_ms: 2 }));
    const history = mergeFrameTimes([], [...data, { timestamp_ms: 14000, duration_ms: NaN }]);
    expect(history.length).toBeLessThanOrEqual(6000);
    expect(history[0].timestamp_ms).toBeGreaterThanOrEqual(3998);
  });
});

describe('shared FPS polling', () => {
  it('shares requests between tiles and stops when the last tile unmounts', async () => {
    vi.useFakeTimers();
    const fetcher = vi.fn().mockResolvedValue({ ok: true, json: async () => status });
    vi.stubGlobal('fetch', fetcher);
    const store = new FpsStore();
    const off1 = store.subscribe(() => {});
    const off2 = store.subscribe(() => {});
    await vi.advanceTimersByTimeAsync(0);
    expect(fetcher).toHaveBeenCalledTimes(1);
    expect(store.getSnapshot().status).toEqual(status);
    off1();
    await vi.advanceTimersByTimeAsync(1000);
    expect(fetcher).toHaveBeenCalledTimes(2);
    off2();
    await vi.advanceTimersByTimeAsync(5000);
    expect(fetcher).toHaveBeenCalledTimes(2);
  });
  it('clears stale FPS after failure and recovers on the next request', async () => {
    vi.useFakeTimers();
    const fetcher = vi.fn().mockResolvedValueOnce({ ok: true, json: async () => status })
      .mockRejectedValueOnce(new Error('offline')).mockResolvedValue({ ok: true, json: async () => status });
    vi.stubGlobal('fetch', fetcher);
    const store = new FpsStore();
    const off = store.subscribe(() => {});
    await vi.advanceTimersByTimeAsync(1000);
    expect(store.getSnapshot().status).toBeNull();
    expect(store.getSnapshot().error).not.toBeNull();
    await vi.advanceTimersByTimeAsync(1000);
    expect(store.getSnapshot().status).toEqual(status);
    expect(store.getSnapshot().error).toBeNull();
    off();
  });
});
