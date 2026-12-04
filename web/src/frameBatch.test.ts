import { afterEach, describe, expect, it, vi } from 'vitest';
import { frameBatch } from './frameBatch';

afterEach(() => vi.unstubAllGlobals());

function harness() {
  const pending = new Map<number, FrameRequestCallback>();
  let id = 0;
  vi.stubGlobal('requestAnimationFrame', (fn: FrameRequestCallback) => { pending.set(++id, fn); return id; });
  vi.stubGlobal('cancelAnimationFrame', (n: number) => pending.delete(n));
  const tick = () => {
    const callbacks = [...pending.values()];
    pending.clear();
    callbacks.forEach(fn => fn(0));
  };
  return { pending, tick };
}

describe('drag frame batching', () => {
  it('coalesces a burst of mouse events and does no work while idle', () => {
    const { pending, tick } = harness();
    let position = 0;
    const seen: number[] = [];
    const frames = frameBatch(() => seen.push(position));
    for (position = 0; position < 100; position++) frames.schedule();
    expect(pending.size).toBe(1);
    tick();
    expect(seen).toEqual([100]);
    expect(pending.size).toBe(0);
  });

  it('saves the release coordinates even before the next animation frame', () => {
    const { tick } = harness();
    let position = 10;
    const seen: number[] = [];
    const frames = frameBatch(() => seen.push(position));
    frames.schedule();
    position = 25;
    frames.flush();
    tick();
    expect(seen).toEqual([25]);
  });

  it('cancels pending work on unmount', () => {
    const { tick } = harness();
    const draw = vi.fn();
    const frames = frameBatch(draw);
    frames.schedule();
    frames.cancel();
    tick();
    expect(draw).not.toHaveBeenCalled();
  });
});
