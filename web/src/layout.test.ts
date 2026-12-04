import { describe, it, expect } from 'vitest';
import {
  AUTOSCROLL_MAX, AUTOSCROLL_ZONE,
  addOverlayWidget, applyOverlayResize, autoScrollSpeed, clampOverlayWidget, defaultOverlayLayout, fitOverlayWidgetsToViewport, overlapArea,
  overlayMinSize, pickSwapTarget, snapOverlayResize, snapOverlayWidget, widgetSupported, WINDOWS_ONLY_WIDGETS, type Widget
} from './layout';

/**
 * Перетаскивание окон. Здесь ловятся две вещи, из-за которых окно нельзя было
 * перенести снизу вверх: без автопрокрутки мышь должна была проехать всю высоту
 * раскладки (строка сетки 110 px, раскладка — тысячи px), а при попадании сразу
 * на несколько окон местами менялись не с тем, на кого целились.
 */

function w(id: string, x: number, y: number, width = 4, height = 3): Widget {
  return { id, type: 'cpu.card', x, y, w: width, h: height };
}

describe('оверлей: стартовая раскладка', () => {
  it('FPS идёт после вентиляторов, плитки не перекрываются', () => {
    const widgets = defaultOverlayLayout();
    expect(widgets.map(widget => widget.type)).toEqual(['cpu.card', 'gpu.card', 'mem.card', 'fans.row', 'fps.card']);
    expect(widgets[4]).toMatchObject({ w: 260, h: 150 });
    for (let i = 1; i < widgets.length; i++) {
      expect(widgets[i].y).toBe(widgets[i - 1].y + widgets[i - 1].h + 10);
    }
  });
});

describe('оверлей: смена размера экрана', () => {
  it('внутри экрана сохраняет массив и объекты', () => {
    const widgets = [w('cpu', 16, 56, 220, 78)];
    expect(fitOverlayWidgetsToViewport(widgets, 1600, 900)).toBe(widgets);
  });

  it('сдвигает плитку от правого и нижнего краёв без изменения исходника', () => {
    const widgets = [w('inside', 16, 56, 220, 78), w('outside', 1500, 860, 220, 78)];
    const fitted = fitOverlayWidgetsToViewport(widgets, 1600, 900);
    expect(fitted).not.toBe(widgets);
    expect(fitted[0]).toBe(widgets[0]);
    expect(fitted[1]).toMatchObject({ x: 1380, y: 822, w: 220, h: 78 });
    expect(widgets[1]).toMatchObject({ x: 1500, y: 860 });
    expect(fitOverlayWidgetsToViewport(fitted, 1600, 900)).toBe(fitted);
  });

  it('уменьшает плитку больше экрана', () => {
    expect(fitOverlayWidgetsToViewport([w('big', 100, 200, 2000, 1000)], 1600, 900)[0])
      .toMatchObject({ x: 0, y: 0, w: 1600, h: 900 });
  });

  it('на экране меньше минимума сохраняет минимум типа', () => {
    expect(fitOverlayWidgetsToViewport([w('big', 100, 200, 220, 78)], 100, 50)[0])
      .toMatchObject({ x: 0, y: 0, ...overlayMinSize('cpu.card') });
  });

  it('возвращает исходный пустой массив', () => {
    const widgets: Widget[] = [];
    expect(fitOverlayWidgetsToViewport(widgets, 1600, 900)).toBe(widgets);
  });
});

describe('автопрокрутка при перетаскивании', () => {
  const TOP = 100;
  const BOTTOM = 800;

  it('в середине области не прокручивает', () => {
    expect(autoScrollSpeed(450, TOP, BOTTOM)).toBe(0);
    expect(autoScrollSpeed(TOP + AUTOSCROLL_ZONE, TOP, BOTTOM)).toBe(0);
    expect(autoScrollSpeed(BOTTOM - AUTOSCROLL_ZONE, TOP, BOTTOM)).toBe(0);
  });

  it('у верхнего края тянет вверх, у нижнего — вниз', () => {
    expect(autoScrollSpeed(TOP + 10, TOP, BOTTOM)).toBeLessThan(0);
    expect(autoScrollSpeed(BOTTOM - 10, TOP, BOTTOM)).toBeGreaterThan(0);
  });

  it('чем ближе к краю, тем быстрее, но не быстрее предела', () => {
    const near = Math.abs(autoScrollSpeed(TOP + 5, TOP, BOTTOM));
    const far = Math.abs(autoScrollSpeed(TOP + AUTOSCROLL_ZONE - 5, TOP, BOTTOM));
    expect(near).toBeGreaterThan(far);
    expect(near).toBeLessThanOrEqual(AUTOSCROLL_MAX);
  });

  it('за пределами области скорость не растёт дальше предела', () => {
    expect(autoScrollSpeed(TOP - 500, TOP, BOTTOM)).toBe(-AUTOSCROLL_MAX);
    expect(autoScrollSpeed(BOTTOM + 500, TOP, BOTTOM)).toBe(AUTOSCROLL_MAX);
  });

  it('в низкой области не прокручивает вовсе — полосы у краёв сомкнулись бы', () => {
    expect(autoScrollSpeed(50, 0, AUTOSCROLL_ZONE)).toBe(0);
  });
});

describe('обмен местами при отпускании', () => {
  it('без пересечений менять не с кем', () => {
    expect(pickSwapTarget(w('drag', 0, 0), [w('a', 6, 0), w('b', 0, 6)])).toBeNull();
  });

  it('выбирается перекрытое сильнее всего, а не первое в списке', () => {
    const dragged = { ...w('drag', 2, 0, 6, 3) };
    const slight = w('slight', 0, 0, 3, 3);   // пересечение по x: 2..3 → 1 колонка
    const big = w('big', 4, 0, 6, 3);         // пересечение по x: 4..8 → 4 колонки
    expect(overlapArea(dragged, slight)).toBeLessThan(overlapArea(dragged, big));
    expect(pickSwapTarget(dragged, [slight, big])?.id).toBe('big');
  });

  it('касание краями пересечением не считается', () => {
    expect(overlapArea(w('a', 0, 0, 4, 3), w('b', 4, 0, 4, 3))).toBe(0);
    expect(overlapArea(w('a', 0, 0, 4, 3), w('b', 0, 3, 4, 3))).toBe(0);
  });
});

/**
 * Оверлей — свободные пиксели, не сетка: своя арифметика для клампа, мягкого
 * притяжения и ресайза за грань/угол (см. layout.ts, OverlayCanvas.tsx).
 */
describe('оверлей: клампинг в пикселях', () => {
  it('не даёт плитке вылезти за правый/нижний край экрана', () => {
    const clamped = clampOverlayWidget(w('cpu', 1900, 1060, 200, 80), 1920, 1080);
    expect(clamped.x).toBe(1920 - 200);
    expect(clamped.y).toBe(1080 - 80);
  });

  it('не даёт вылезти за левый/верхний край', () => {
    const clamped = clampOverlayWidget(w('cpu', -50, -30, 200, 80), 1920, 1080);
    expect(clamped.x).toBe(0);
    expect(clamped.y).toBe(0);
  });

  it('не ужимает меньше минимума своего типа', () => {
    const min = overlayMinSize('cpu.card');
    const clamped = clampOverlayWidget(w('cpu', 0, 0, 10, 10), 1920, 1080);
    expect(clamped.w).toBe(min.w);
    expect(clamped.h).toBe(min.h);
  });
});

describe('оверлей: мягкое притяжение при переносе', () => {
  it('притягивает к краю экрана в пределах порога', () => {
    const snapped = snapOverlayWidget(w('cpu', 3, 3, 200, 80), [], 1920, 1080, 8);
    expect(snapped.widget.x).toBe(0);
    expect(snapped.widget.y).toBe(0);
    expect(snapped.guides).toContainEqual({ axis: 'x', pos: 0 });
    expect(snapped.guides).toContainEqual({ axis: 'y', pos: 0 });
  });

  it('не трогает позицию за пределами порога и не показывает линию', () => {
    const snapped = snapOverlayWidget(w('cpu', 40, 40, 200, 80), [], 1920, 1080, 8);
    expect(snapped.widget.x).toBe(40);
    expect(snapped.widget.y).toBe(40);
    expect(snapped.guides).toEqual([]);
  });

  it('притягивает к грани соседней плитки', () => {
    const other = w('gpu', 300, 100, 200, 80);
    const snapped = snapOverlayWidget(w('cpu', 296, 100, 200, 80), [other], 1920, 1080, 8);
    expect(snapped.widget.x).toBe(300);
    expect(snapped.guides).toContainEqual({ axis: 'x', pos: 300 });
  });
});

describe('оверлей: ресайз за грань/угол', () => {
  it('тянем правую грань — левая остаётся на месте', () => {
    const orig = w('cpu', 100, 100, 200, 80);
    const next = applyOverlayResize(orig, 'e', 40, 0, 1920, 1080);
    expect(next.x).toBe(100);
    expect(next.w).toBe(240);
  });

  it('тянем левую грань — правая остаётся на месте', () => {
    const orig = w('cpu', 100, 100, 200, 80);
    const next = applyOverlayResize(orig, 'w', -40, 0, 1920, 1080);
    expect(next.x).toBe(60);
    expect(next.w).toBe(240);
    expect(next.x + next.w).toBe(orig.x + orig.w);
  });

  it('не сжимает меньше минимума типа при сжатии слева', () => {
    const orig = w('cpu', 100, 100, 200, 80);
    const min = overlayMinSize('cpu.card');
    const next = applyOverlayResize(orig, 'w', 1000, 0, 1920, 1080);
    expect(next.w).toBe(min.w);
    expect(next.x + next.w).toBe(orig.x + orig.w);
  });

  it('не выезжает за правый край экрана при растяжении вправо', () => {
    const orig = w('cpu', 1700, 100, 100, 80);
    const next = applyOverlayResize(orig, 'e', 500, 0, 1920, 1080);
    expect(next.w).toBe(1920 - 1700);
  });
});

describe('оверлей: притяжение при ресайзе', () => {
  it('правая грань притягивается к левой грани соседа и показывает линию', () => {
    const raw = w('cpu', 100, 100, 195, 80);   // почти достаёт до x=300
    const other = w('gpu', 300, 300, 150, 80); // сосед в другом месте по y — только грань по x совпадает
    const snapped = snapOverlayResize(raw, 'e', [other], 1920, 1080, 8);
    expect(snapped.widget.x).toBe(100);
    expect(snapped.widget.w).toBe(200);
    expect(snapped.guides).toContainEqual({ axis: 'x', pos: 300 });
    expect(snapped.matchIds).toEqual([]);
  });

  it('левая грань притягивается — правая остаётся на месте', () => {
    const raw = w('cpu', 105, 100, 195, 80);
    const other = w('gpu', 100, 500, 150, 80);
    const snapped = snapOverlayResize(raw, 'w', [other], 1920, 1080, 8);
    expect(snapped.widget.x).toBe(100);
    expect(snapped.widget.x + snapped.widget.w).toBe(raw.x + raw.w);
  });

  it('без совпадения по грани — ширина притягивается к ширине другой плитки', () => {
    const raw = w('cpu', 100, 100, 196, 80);
    const other = w('gpu', 900, 900, 200, 80);  // далеко, грани не близки, но ширина почти совпадает
    const snapped = snapOverlayResize(raw, 'e', [other], 1920, 1080, 8);
    expect(snapped.widget.w).toBe(200);
    expect(snapped.matchIds).toEqual(['gpu']);
  });

  it('совпадение размера подсвечивает плитку, а не квантует к сетке', () => {
    const raw = w('cpu', 100, 100, 80, 118);
    const other = w('ram', 900, 900, 80, 120);
    const snapped = snapOverlayResize(raw, 's', [other], 1920, 1080, 8);
    expect(snapped.widget.h).toBe(120);
    expect(snapped.matchIds).toEqual(['ram']);
  });

  it('без притяжения рядом ничего не меняет и не выдаёт линий', () => {
    const raw = w('cpu', 100, 100, 200, 80);
    const other = w('gpu', 900, 900, 500, 500);
    const snapped = snapOverlayResize(raw, 'e', [other], 1920, 1080, 8);
    expect(snapped.widget.w).toBe(200);
    expect(snapped.guides).toEqual([]);
    expect(snapped.matchIds).toEqual([]);
  });
});

/**
 * Новая плитка оверлея кнопкой "+ окно" — раньше вставала ниже последней
 * без оглядки на высоту экрана, и после нескольких добавлений уезжала за
 * видимую область (прокрутки у оверлея нет — обрезалась). Столбец правее
 * при нехватке высоты, и в любом случае никогда за пределами экрана.
 */
describe('оверлей: место для новой плитки', () => {
  const id = (t: string) => t;

  it('пустой холст — у верхнего левого угла, под тулбаром', () => {
    const nw = addOverlayWidget([], 'mem.card', id, 1920, 1080);
    expect(nw.x).toBe(16);
    expect(nw.y).toBeGreaterThan(0);
    expect(nw.y + nw.h).toBeLessThanOrEqual(1080);
  });

  it('есть место в столбце — встаёт под последней в нём же', () => {
    const existing = [w('mem.card', 16, 60, 190, 64)];
    const nw = addOverlayWidget(existing, 'mem.card', id, 1920, 1080);
    expect(nw.x).toBe(16);
    expect(nw.y).toBeGreaterThan(existing[0].y + existing[0].h);
  });

  it('столбец переполнен по высоте — уходит в следующий столбец, а не за экран', () => {
    // одна огромная плитка занимает весь первый столбец по вертикали
    const existing = [w('mem.card', 16, 60, 190, 1000)];
    const nw = addOverlayWidget(existing, 'mem.card', id, 1920, 1080);
    expect(nw.x).toBeGreaterThan(16);              // ушла в другой столбец
    expect(nw.y + nw.h).toBeLessThanOrEqual(1080);  // и всё равно целиком видна
  });

  it('результат никогда не выходит за границы экрана даже при явной нехватке места', () => {
    // много "занятых" столбцов подряд — деться совсем некуда
    const existing = Array.from({ length: 30 }, (_, i) => w(`x${i}`, i * 260, 0, 190, 1080));
    const nw = addOverlayWidget(existing, 'mem.card', id, 1920, 1080);
    expect(nw.x).toBeGreaterThanOrEqual(0);
    expect(nw.x + nw.w).toBeLessThanOrEqual(1920);
    expect(nw.y).toBeGreaterThanOrEqual(0);
    expect(nw.y + nw.h).toBeLessThanOrEqual(1080);
  });
});

describe('виджеты по платформам', () => {
  it('на Linux виджеты с Windows-замером FPS и твиками ОС недоступны, остальные — да', () => {
    expect(widgetSupported('fps.card', 'linux')).toBe(false);
    expect(widgetSupported('chart.fps.frametime', 'linux')).toBe(false);
    expect(widgetSupported('sys.tweaks', 'linux')).toBe(false);
    expect(widgetSupported('cpu.card', 'linux')).toBe(true);
    expect(widgetSupported('chart.cpu.temp', 'linux')).toBe(true);
  });

  it('на Windows и со старым backend (платформа неизвестна) доступно всё', () => {
    for (const type of WINDOWS_ONLY_WIDGETS) {
      expect(widgetSupported(type, 'windows')).toBe(true);
      expect(widgetSupported(type, undefined)).toBe(true);
    }
  });
});
