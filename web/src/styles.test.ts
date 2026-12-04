import { describe, it, expect } from 'vitest';
// текст стилей через ?raw — так же, как в theme.test.ts (без node-типов)
import css from './styles.css?raw';
import { GAP, MIN_H, ROW_H } from './layout';

/**
 * Содержимое окна должно масштабироваться вместе с самим окном. Это держится
 * на двух вещах, которые легко сломать молча: объявлении query-контейнера на
 * `.widget` и на единицах `cq*` вместо `vw` в карточках. Если контейнер убрать
 * или переименовать, `@container`-правила просто перестанут применяться —
 * ошибки не будет, вид тихо вернётся к «окно ужимается, текст стоит».
 */

/** тело правила верхнего уровня (внутри @container правила с отступом — не ловятся) */
function ruleBody(selector: string): string | null {
  const esc = selector.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
  return new RegExp(`^${esc}\\s*\\{([^{}]*)\\}`, 'm').exec(css)?.[1] ?? null;
}

describe('адаптация содержимого к размеру окна', () => {
  it('окно объявлено query-контейнером с именем widget и типом size', () => {
    const widget = ruleBody('.widget');
    expect(widget, 'не найдено правило .widget').not.toBeNull();
    expect(widget).toMatch(/container:\s*widget\s*\/\s*size/);
  });

  it('все @container-запросы обращаются к этому контейнеру', () => {
    const names = [...css.matchAll(/@container\s+([\w-]+)/g)].map(m => m[1]);
    expect(names.length, 'нет ни одного @container').toBeGreaterThan(0);
    for (const n of names) expect(n, `@container ${n} — такого контейнера нет`).toBe('widget');
  });

  it('размеры в карточках считаются от окна, а не от экрана', () => {
    for (const sel of ['.hero-row', '.hero-value', '.chart-stat b']) {
      const body = ruleBody(sel);
      expect(body, `не найдено правило ${sel}`).not.toBeNull();
      expect(body, `${sel}: vw мерит экран, окно на него не влияет`).not.toMatch(/\dvw/);
      expect(body, `${sel}: нет ни одной единицы cq*`).toMatch(/\dcq[whib]/);
    }
  });

  it('самое низкое окно раскладки попадает в компактный режим', () => {
    // окно высотой MIN_H рядов — минимум, который разрешает clampWidget;
    // порог в CSS должен быть выше, иначе ступень не сработает ни на чём
    const minHeightPx = MIN_H * ROW_H + (MIN_H - 1) * GAP;
    const threshold = /@container\s+widget\s*\(\s*block-size\s*<\s*(\d+)px/.exec(css)?.[1];
    expect(threshold, 'нет запроса по высоте окна').toBeDefined();
    expect(Number(threshold)).toBeGreaterThan(minHeightPx);
  });
});
