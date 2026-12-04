import { describe, it, expect } from 'vitest';
import { sanitizeWidgets } from './layout';

/** Раскладка из localStorage — недоверенный ввод: годные окна остаются, битые отбрасываются. */
describe('sanitizeWidgets', () => {
  it('годная запись проходит со всеми полями', () => {
    const input = [{ id: 'a', type: 'cpu.card', x: 0, y: 0, w: 100, h: 50, tab: 'main' }];
    expect(sanitizeWidgets(input)).toEqual(input);
  });

  it('tab остаётся только непустой строкой', () => {
    const result = sanitizeWidgets([
      { id: 'a', type: 'cpu.card', x: 0, y: 0, w: 100, h: 50, tab: 'main' },
      { id: 'b', type: 'mem.card', x: 10, y: 10, w: 50, h: 50, tab: '' },
      { id: 'c', type: 'cpu.card', x: 20, y: 20, w: 50, h: 50, tab: 42 }
    ]);
    expect(result[0].tab).toBe('main');
    expect(result[1]).toEqual({ id: 'b', type: 'mem.card', x: 10, y: 10, w: 50, h: 50 });
    expect(result[2]).toEqual({ id: 'c', type: 'cpu.card', x: 20, y: 20, w: 50, h: 50 });
  });

  it('не массив — пустой результат', () => {
    for (const bad of [null, undefined, {}, 'hello', 42]) expect(sanitizeWidgets(bad)).toEqual([]);
  });

  it('битые записи отбрасываются, годные соседи остаются', () => {
    const good1 = { id: 'a', type: 'cpu.card', x: 0, y: 0, w: 100, h: 50 };
    const good2 = { id: 'h', type: 'mem.card', x: 10, y: 10, w: 50, h: 50 };
    const result = sanitizeWidgets([
      good1,
      { id: 'b', type: 'unknown', x: 0, y: 0, w: 100, h: 50 },
      { id: 'b2', type: 'toString', x: 0, y: 0, w: 100, h: 50 },
      { id: 'b3', type: 'constructor', x: 0, y: 0, w: 100, h: 50 },
      { id: 'c', type: 'cpu.card', x: NaN, y: 0, w: 100, h: 50 },
      { id: 'd', type: 'cpu.card', x: Infinity, y: 0, w: 100, h: 50 },
      { id: 'e', type: 'cpu.card', x: '5', y: 0, w: 100, h: 50 },
      { id: 'f', type: 'cpu.card', x: -1, y: 0, w: 100, h: 50 },
      { id: 'g', type: 'cpu.card', x: 0, y: 0, w: 0, h: 50 },
      { id: '', type: 'cpu.card', x: 0, y: 0, w: 100, h: 50 },
      { type: 'cpu.card', x: 0, y: 0, w: 100, h: 50 },
      null,
      5,
      'x',
      good2
    ]);
    expect(result).toEqual([good1, good2]);
  });

  it('при повторе id остаётся первая запись', () => {
    const result = sanitizeWidgets([
      { id: 'a', type: 'cpu.card', x: 0, y: 0, w: 100, h: 50 },
      { id: 'a', type: 'mem.card', x: 10, y: 10, w: 50, h: 50 }
    ]);
    expect(result).toEqual([{ id: 'a', type: 'cpu.card', x: 0, y: 0, w: 100, h: 50 }]);
  });

  it('дробные значения принимаются (оверлей считает в пикселях)', () => {
    const input = [{ id: 'a', type: 'cpu.card', x: 10.5, y: 0, w: 220.25, h: 50 }];
    expect(sanitizeWidgets(input)).toEqual(input);
  });
});
