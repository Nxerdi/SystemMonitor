import { describe, expect, it } from 'vitest';
import { overlayFanCapacity } from './FansSection';

describe('оверлей: целые строки вентиляторов', () => {
  it('показывает все строки, если они целиком помещаются', () => {
    expect(overlayFanCapacity(0, 0)).toBe(0);
    expect(overlayFanCapacity(1, 24)).toBe(1);
    expect(overlayFanCapacity(2, 52)).toBe(2);
    expect(overlayFanCapacity(3, 80)).toBe(3);
  });

  it('при переполнении оставляет место для +N', () => {
    expect(overlayFanCapacity(2, 51)).toBe(1);
    expect(overlayFanCapacity(10, 80)).toBe(2);
    expect(overlayFanCapacity(10, 75)).toBe(1);
    expect(overlayFanCapacity(10, 20)).toBe(0);
    expect(overlayFanCapacity(10, 0)).toBe(0);
  });

  it('не рисует неполную строку при любом числе вентиляторов', () => {
    for (const count of [1, 2, 3, 10, 1000]) {
      for (let height = 20; height < 500; height++) {
        const shown = overlayFanCapacity(count, height);
        const used = shown === count ? shown * 24 + (shown - 1) * 4 : shown * 28 + 20;
        expect(used).toBeLessThanOrEqual(height);
      }
    }
  });
});
