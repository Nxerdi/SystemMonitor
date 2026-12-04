import { describe, it, expect } from 'vitest';
import { addAlertEvent, isDuplicateAlert } from './alertEvents';
import type { AlertEventDto } from './types';

const ev = (over: Partial<AlertEventDto> = {}): AlertEventDto => ({
  rule_id: 'r1',
  name: 'Правило 1',
  tab: 't1',
  tab_name: 'Вкладка 1',
  metric: 'cpu.temperature',
  metric_label: 'CPU — температура',
  unit: '°C',
  condition: 'above',
  threshold: 90,
  value: 95,
  state: 'fired',
  timestamp: 1000,
  notify: true,
  text: '',
  ...over
});

describe('isDuplicateAlert', () => {
  it('одинаковый id — дубль независимо от остальных полей', () => {
    expect(isDuplicateAlert([ev({ id: 1 })], ev({ id: 1, rule_id: 'r2', tab: 't2', state: 'cleared', timestamp: 2000 }))).toBe(true);
  });

  it('разные id при одинаковых полях — не дубль', () => {
    expect(isDuplicateAlert([ev({ id: 1 })], ev({ id: 2 }))).toBe(false);
  });

  it('без id у любого события сравнивает старый ключ', () => {
    expect(isDuplicateAlert([ev()], ev({ id: 1 }))).toBe(true);
    expect(isDuplicateAlert([ev({ id: 1 })], ev())).toBe(true);
    expect(isDuplicateAlert([ev()], ev({ id: 1, timestamp: 2000 }))).toBe(false);
    expect(isDuplicateAlert([ev({ id: 1 })], ev({ timestamp: 2000 }))).toBe(false);
  });

  it('то же правило, вкладка, состояние и время — дубль', () => {
    expect(isDuplicateAlert([ev()], ev())).toBe(true);
  });

  it('другое время, состояние, вкладка или правило — не дубль', () => {
    const events = [ev()];
    expect(isDuplicateAlert(events, ev({ timestamp: 2000 }))).toBe(false);
    expect(isDuplicateAlert(events, ev({ state: 'repeat' }))).toBe(false);
    expect(isDuplicateAlert(events, ev({ tab: 't2' }))).toBe(false);
    expect(isDuplicateAlert(events, ev({ rule_id: 'r2' }))).toBe(false);
  });
});

describe('addAlertEvent', () => {
  it('сохраняет fired → cleared → fired за одну секунду, новые первыми', () => {
    const fired = ev({ id: 1 });
    const cleared = ev({ id: 2, state: 'cleared' });
    const firedAgain = ev({ id: 3 });
    let events: AlertEventDto[] = [];
    for (const event of [fired, cleared, firedAgain]) events = addAlertEvent(events, event);
    expect(events).toHaveLength(3);
    expect(events).toEqual([firedAgain, cleared, fired]);
  });

  it('новое событие встаёт в начало', () => {
    const result = addAlertEvent([ev({ timestamp: 2000 })], ev());
    expect(result).toHaveLength(2);
    expect(result[0]).toEqual(ev());
  });

  it('дубль не добавляется, возвращается копия, а не тот же массив', () => {
    const events = [ev()];
    const result = addAlertEvent(events, ev());
    expect(result).toHaveLength(1);
    expect(result).not.toBe(events);
  });

  it('соблюдает лимит: пять разных событий при limit 3 — три, свежие первыми', () => {
    let events: AlertEventDto[] = [];
    for (let i = 0; i < 5; i++) events = addAlertEvent(events, ev({ timestamp: 1000 + i }), 3);
    expect(events.map(e => e.timestamp)).toEqual([1004, 1003, 1002]);
  });
});
