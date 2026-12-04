import { describe, expect, it } from 'vitest';
import { findPreset, parsePresets, presetFromSearch, presetNameError, presetUrl, sameLayout, savedAtLabel, tilesLabel, pinMachine } from './presets';
import type { Widget } from './layout';

const w = (over: Partial<Widget> = {}): Widget => ({ id: 'cpu.card', type: 'cpu.card', x: 0, y: 0, w: 3, h: 2, ...over });
const preset = (name: string, widgets = [w()]) => ({ name, saved_at: 1, widgets });

describe('parsePresets', () => {
  it('keeps valid presets and sanitizes their widgets', () => {
    const r = parsePresets({ presets: [{ name: ' Игры ', saved_at: 5, widgets: [w(), { id: 'bad', type: 'nope', x: 0, y: 0, w: 1, h: 1 }] }] });
    expect(r).toEqual([{ name: 'Игры', saved_at: 5, widgets: [w()] }]);
  });

  it('drops presets without a name or without any valid widget, and survives garbage', () => {
    expect(parsePresets({ presets: [{ name: '', widgets: [w()] }, { name: 'a', widgets: [] }, { name: 'b', widgets: [{ nope: 1 }] }, null, 5] })).toEqual([]);
    for (const bad of [null, undefined, 5, 'x', [], {}, { presets: 'x' }]) expect(parsePresets(bad)).toEqual([]);
  });

  it('a missing or wrong saved_at becomes 0', () => {
    expect(parsePresets({ presets: [{ name: 'a', widgets: [w()], saved_at: 'x' }] })[0].saved_at).toBe(0);
  });
});

describe('names', () => {
  const list = [preset('Игры'), preset('Работа')];

  it('finds a preset ignoring case and spaces', () => {
    expect(findPreset(list, ' игры ')?.name).toBe('Игры');
    expect(findPreset(list, 'нет')).toBeUndefined();
  });

  it('validates a new name', () => {
    expect(presetNameError('Стримы', list)).toBeNull();
    expect(presetNameError('   ', list)).toBe('Введите название.');
    expect(presetNameError('x'.repeat(61), list)).toContain('60');
    expect(presetNameError('a\nb', list)).toContain('управляющие');
    expect(presetNameError('игры', list)).toContain('уже есть');
  });

  it('a renamed preset may keep its own name (even with another case) but not take a foreign one', () => {
    expect(presetNameError('ИГРЫ', list, 'Игры')).toBeNull();
    expect(presetNameError('работа', list, 'Игры')).toContain('уже есть');
  });
});

describe('addresses', () => {
  it('builds an encoded tab address and reads it back', () => {
    const url = presetUrl('http://127.0.0.1:8080/', 'Игры & Работа/1');
    expect(url).toBe('http://127.0.0.1:8080/?preset=%D0%98%D0%B3%D1%80%D1%8B%20%26%20%D0%A0%D0%B0%D0%B1%D0%BE%D1%82%D0%B0%2F1');
    expect(presetFromSearch(new URL(url).search)).toBe('Игры & Работа/1');
  });

  it('ignores a missing, empty or overlong preset parameter', () => {
    expect(presetFromSearch('')).toBeNull();
    expect(presetFromSearch('?preset=')).toBeNull();
    expect(presetFromSearch('?preset=%20')).toBeNull();
    expect(presetFromSearch('?overlay=1')).toBeNull();
    expect(presetFromSearch('?preset=' + 'x'.repeat(61))).toBeNull();
  });
});

describe('misc', () => {
  it('layouts are equal regardless of ids and order', () => {
    expect(sameLayout([w({ id: 'a' }), w({ id: 'b', x: 3 })], [w({ id: 'c', x: 3 }), w({ id: 'd' })])).toBe(true);
    expect(sameLayout([w()], [w({ w: 4 })])).toBe(false);
    expect(sameLayout([w()], [w(), w({ x: 3 })])).toBe(false);
    expect(sameLayout([w({ tab: 'remote-1' })], [w()])).toBe(false);
  });

  it('tile counts use Russian plural forms', () => {
    expect([1, 2, 5, 11, 12, 21, 22, 25, 111].map(tilesLabel)).toEqual(
      ['1 плитка', '2 плитки', '5 плиток', '11 плиток', '12 плиток', '21 плитка', '22 плитки', '25 плиток', '111 плиток']);
  });

  it('pins one machine on every card and unpins them again without touching the input', () => {
    const input = [w({ id: 'a' }), w({ id: 'b', tab: 'remote-2' })];
    const pinned = pinMachine(input, 'remote-1');
    expect(pinned.map(x => x.tab)).toEqual(['remote-1', 'remote-1']);
    expect(pinMachine(pinned, null).map(x => 'tab' in x)).toEqual([false, false]);
    expect(input[1].tab).toBe('remote-2');
    expect(pinned[0]).toMatchObject({ id: 'a', x: 0, w: 3 });
  });

  it('formats the save time or stays empty', () => {
    expect(savedAtLabel(0)).toBe('');
    expect(savedAtLabel(1793102400, 'en-GB')).toMatch(/^\d{2}\/\d{2}\/\d{4} \d{2}:\d{2}$/);
  });
});
