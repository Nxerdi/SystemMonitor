import { describe, it, expect } from 'vitest';
// сам текст стилей, а не файл через fs: так тесту не нужны типы node,
// а `tsc -b` в сборке остаётся зелёным (Vite отдаёт содержимое по ?raw)
import css from './styles.css?raw';
import {
  THEMES, PALETTES, DEFAULT_PALETTE, THEME_PREVIEW, UPLOT_THEMES, isLightBase
} from './theme';

/**
 * Тема — это запись сразу в нескольких местах: список, палитра по умолчанию,
 * цвета осей графиков, плитка пикера и блок переменных в styles.css. Типы
 * ловят только первые четыре, а забытый блок в CSS даёт молча сломанный вид:
 * тема выбирается, но выглядит как midnight. Этот тест и проверяет полноту.
 */

/** переменные, без которых оформление поедет: их задаёт каждая тема */
const REQUIRED_VARS = [
  '--bg', '--panel', '--panel-2', '--border', '--border-soft',
  '--text', '--text-dim', '--accent', '--good', '--warn', '--bad',
  '--radius', '--shadow', '--panel-grad', '--scanlines', '--hard-border', '--glow'
];

function themeBlock(id: string): string | null {
  // у midnight селектор общий с :root, поэтому ищем вхождение, а не начало строки
  const re = new RegExp(`\\[data-theme="${id}"\\][^{]*\\{([^}]*)\\}`);
  return re.exec(css)?.[1] ?? null;
}

describe('темы', () => {
  it('идентификаторы уникальны', () => {
    const ids = THEMES.map(t => t.id);
    expect(new Set(ids).size).toBe(ids.length);
  });

  it('у каждой темы есть блок переменных в styles.css', () => {
    for (const t of THEMES) {
      const block = themeBlock(t.id);
      expect(block, `нет блока [data-theme="${t.id}"] в styles.css`).not.toBeNull();
      for (const v of REQUIRED_VARS) {
        expect(block, `${t.id}: не задана ${v}`).toContain(`${v}:`);
      }
    }
  });

  it('палитра по умолчанию существует', () => {
    for (const t of THEMES) {
      const id = DEFAULT_PALETTE[t.id];
      expect(PALETTES.find(p => p.id === id), `${t.id}: неизвестная палитра ${id}`).toBeDefined();
    }
  });

  it('заданы оси графиков и плитка пикера', () => {
    for (const t of THEMES) {
      expect(UPLOT_THEMES[t.id], `${t.id}: нет цветов осей`).toBeDefined();
      const [bg, tint] = THEME_PREVIEW[t.id] ?? [];
      expect(bg, `${t.id}: нет плитки`).toMatch(/^#[0-9a-f]{6}$/i);
      expect(tint, `${t.id}: нет цвета плитки`).toMatch(/^#[0-9a-f]{6}$/i);
    }
  });

  it('светлые темы объявлены светлыми — от этого зависит выбор ряда цветов палитры', () => {
    // фон светлой темы яркий; проверяем по --bg из CSS, а не по списку в коде
    for (const t of THEMES) {
      const bg = /--bg:\s*(#[0-9a-f]{6})/i.exec(themeBlock(t.id) ?? '')?.[1];
      expect(bg, `${t.id}: не найден --bg`).toBeDefined();
      const n = parseInt(bg!.slice(1), 16);
      const luma = (((n >> 16) & 255) * 0.299 + ((n >> 8) & 255) * 0.587 + (n & 255) * 0.114) / 255;
      expect(isLightBase(t.id), `${t.id}: --bg ${bg} против isLightBase`).toBe(luma > 0.5);
    }
  });
});
