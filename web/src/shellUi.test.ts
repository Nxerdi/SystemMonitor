import { describe, expect, it } from 'vitest';
import { defaultPage, fleetRow, layoutMode, pageInitial, pageToStorage, parsePage, sparkPath, spansFullRow, stackOrder } from './shellUi';
import type { Widget } from './layout';
import type { SystemSnapshot } from './types';

const w = (id: string, x: number, y: number, ww = 3): Widget => ({ id, type: 'cpu.card', x, y, w: ww, h: 2 });

describe('pages', () => {
  it('round-trips through the storage string', () => {
    for (const raw of ['fleet', 'main', 'preset:Игры', 'preset:a:b']) expect(pageToStorage(parsePage(raw)!)).toBe(raw);
  });

  it('ignores garbage so the default page is used', () => {
    for (const bad of [null, undefined, '', 'x', 'preset:', 'Fleet']) expect(parsePage(bad)).toBeNull();
  });

  it('opens the fleet overview from two machines on, the main layout otherwise', () => {
    expect(defaultPage(1)).toEqual({ kind: 'main' });
    expect(defaultPage(2)).toEqual({ kind: 'fleet' });
    expect(defaultPage(5)).toEqual({ kind: 'fleet' });
  });

  it('takes the first letter of a page name for its icon', () => {
    expect(pageInitial('игры')).toBe('И');
    expect(pageInitial('  mining')).toBe('M');
    expect(pageInitial('')).toBe('?');
    expect(pageInitial('😀 fun')).toBe('😀');
  });
});

describe('responsive layout', () => {
  it('picks the grid, two columns or one by width', () => {
    expect(layoutMode(1400)).toBe('grid');
    expect(layoutMode(960)).toBe('grid');
    expect(layoutMode(959)).toBe('stack2');
    expect(layoutMode(620)).toBe('stack2');
    expect(layoutMode(619)).toBe('stack1');
    expect(layoutMode(320)).toBe('stack1');
  });

  it('orders tiles top to bottom and left to right, stably', () => {
    const order = stackOrder([w('d', 3, 2), w('b', 3, 0), w('a', 0, 0), w('c', 0, 2), w('e', 0, 0)]);
    expect(order.map(x => x.id)).toEqual(['a', 'e', 'b', 'c', 'd']);
  });

  it('does not reorder the input', () => {
    const input = [w('b', 3, 0), w('a', 0, 0)];
    stackOrder(input);
    expect(input.map(x => x.id)).toEqual(['b', 'a']);
  });

  it('wide tiles take the full row in two columns', () => {
    expect(spansFullRow(w('a', 0, 0, 6), 12)).toBe(false);
    expect(spansFullRow(w('a', 0, 0, 7), 12)).toBe(true);
    expect(spansFullRow(w('a', 0, 0, 12), 12)).toBe(true);
  });
});

describe('fleetRow', () => {
  const snap = (over: Partial<SystemSnapshot> = {}): SystemSnapshot => ({
    timestamp: 1, source: 'x', elevated: true, gpus: [], storage: [], network: [], fans: [], ...over
  });

  it('has no data before the stream is up', () => {
    const r = fleetRow(null);
    expect(r).toMatchObject({ online: false, hasData: false, cpuLoad: null, gpuLoad: null, netDown: null });
  });

  it('reads cpu, ram, the discrete gpu and sums the network', () => {
    const r = fleetRow(snap({
      cpu: { load: 8.5, temperature: 44 },
      memory: { load: 50, used_gb: 16, total_gb: 32 },
      gpus: [
        { index: 0, id: 'i', name: 'Intel UHD', vendor: 'intel', discrete: false, load: 3 },
        { index: 1, id: 'n', name: 'RTX 3060', vendor: 'nvidia', discrete: true, temperature: 55, load: 100, power: 93 }
      ],
      network: [
        { id: 'a', name: 'eth', kind: '', download_bytes_sec: 1000, upload_bytes_sec: 100 },
        { id: 'b', name: 'wifi', kind: '', download_bytes_sec: 500, upload_bytes_sec: null }
      ]
    }));
    expect(r).toMatchObject({ online: true, hasData: true, cpuLoad: 8.5, cpuTemp: 44, ramLoad: 50, ramTotalGb: 32,
      gpuName: 'RTX 3060', gpuTemp: 55, gpuLoad: 100, gpuPower: 93, netDown: 1500, netUp: 100 });
  });

  it('prefers the primary gpu field and falls back to the first gpu', () => {
    expect(fleetRow(snap({ gpu: { index: 0, id: 'p', name: 'Primary', vendor: 'amd', discrete: true, load: 7 } })).gpuName).toBe('Primary');
    expect(fleetRow(snap({ gpus: [{ index: 0, id: 'i', name: 'Only', vendor: 'intel', discrete: false }] })).gpuName).toBe('Only');
  });

  it('marks an offline machine and ignores non-finite values', () => {
    const r = fleetRow(snap({ online: false, cpu: { load: Number.NaN, temperature: Infinity } }));
    expect(r.online).toBe(false);
    expect(r.cpuLoad).toBeNull();
    expect(r.cpuTemp).toBeNull();
  });
});

describe('sparkPath', () => {
  it('needs at least two points', () => {
    expect(sparkPath([], 100, 20)).toBe('');
    expect(sparkPath([50], 100, 20)).toBe('');
  });

  it('maps 0..max onto the height (0 at the bottom) and spreads points across the width', () => {
    expect(sparkPath([0, 100], 100, 20)).toBe('M0 20 L100 0');
    expect(sparkPath([50, 50, 50], 100, 20)).toBe('M0 10 L50 10 L100 10');
  });

  it('breaks the line at gaps and clamps out-of-range values', () => {
    expect(sparkPath([0, null, 100, 200], 90, 10)).toBe('M0 10 M60 0 L90 0');
  });

  it('keeps only as many points as there are two-pixel steps', () => {
    const many = Array.from({ length: 500 }, (_, i) => i % 100);
    const points = (sparkPath(many, 60, 10).match(/[ML]/g) ?? []).length;
    expect(points).toBeLessThanOrEqual(30);
  });
});
