import { describe, expect, it } from 'vitest';
import { draftFrom, formatInterval, intervalOptions, moduleStatusLabel, sensorsDirty } from './sensorsUi';
import type { SensorsDto } from './types';

const dto = (over: Partial<SensorsDto> = {}): SensorsDto => ({
  source: 'pawn',
  running_kind: 'native+pawn',
  reloading: false,
  driver_suspended: false,
  sources: [],
  modules: [
    { id: 'intel-cpu', title: 'Intel', status: 'active', detail: '', sensors: 105, enabled: true },
    { id: 'gpu-amd', title: 'AMD', status: 'not_applicable', detail: '', sensors: 0, enabled: true },
    { id: 'storage', title: 'Диски', status: 'disabled', detail: '', sensors: 0, enabled: false }
  ],
  pawnio_driver: true,
  elevated: true,
  refresh_interval_ms: 1000,
  min_interval_ms: 250,
  max_interval_ms: 10000,
  config_path: 'C:\\cfg.json',
  ...over
});

describe('sensorsUi', () => {
  it('draftFrom takes source, interval and the modules turned off by the user', () => {
    expect(draftFrom(dto())).toEqual({ source: 'pawn', disabled: ['storage'], intervalMs: 1000 });
  });

  it('sensorsDirty ignores the order of disabled modules but notices real changes', () => {
    const d = dto({
      modules: [
        { id: 'a', title: 'a', status: 'disabled', detail: '', sensors: 0, enabled: false },
        { id: 'b', title: 'b', status: 'disabled', detail: '', sensors: 0, enabled: false }
      ]
    });
    expect(sensorsDirty(d, { source: 'pawn', disabled: ['b', 'a'], intervalMs: 1000 })).toBe(false);
    expect(sensorsDirty(d, { source: 'pawn', disabled: ['a'], intervalMs: 1000 })).toBe(true);
    expect(sensorsDirty(d, { source: 'auto', disabled: ['a', 'b'], intervalMs: 1000 })).toBe(true);
    expect(sensorsDirty(d, { source: 'pawn', disabled: ['a', 'b'], intervalMs: 500 })).toBe(true);
  });

  it('module status labels: broken is red, absent hardware is neutral, running is green', () => {
    expect(moduleStatusLabel('active').tone).toBe('good');
    expect(moduleStatusLabel('failed').tone).toBe('bad');
    expect(moduleStatusLabel('not_applicable').tone).toBe('neutral');
    expect(moduleStatusLabel('idle').text).toBe('не используется');
  });

  it('interval options include the current value when it is not a standard one', () => {
    expect(intervalOptions(1000, 250, 10000)).toEqual([250, 500, 1000, 2000, 5000]);
    expect(intervalOptions(750, 250, 10000)).toEqual([250, 500, 750, 1000, 2000, 5000]);
  });

  it('formats intervals', () => {
    expect(formatInterval(500)).toBe('500 мс');
    expect(formatInterval(2000)).toBe('2 с');
  });
});
