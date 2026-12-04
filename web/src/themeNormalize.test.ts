import { describe, it, expect } from 'vitest';
import { normalizeTheme, THEMES } from './theme';

/** Тема из localStorage может быть любой строкой: неизвестная не должна доезжать до таблиц цветов. */
describe('normalizeTheme', () => {
  it('каждая известная тема остаётся собой', () => {
    for (const t of THEMES) expect(normalizeTheme(t.id)).toBe(t.id);
  });

  it('всё остальное даёт midnight', () => {
    for (const bad of ['neon', '', 'MIDNIGHT', '__proto__', 'constructor', null, undefined]) {
      expect(normalizeTheme(bad)).toBe('midnight');
    }
  });
});
