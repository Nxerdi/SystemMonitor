import type { AlertEventDto } from './types';

/**
 * Бэкенд шлёт событие тревоги всем WebSocket-клиентам, а у дашборда по соединению на каждый показанный компьютер,
 * поэтому одно и то же событие приходит несколько раз. Дубль — одинаковый числовой id.
 * Если у одного из событий нет id, сравниваем правило, вкладку, состояние и время.
 */
export function isDuplicateAlert(events: readonly AlertEventDto[], ev: AlertEventDto): boolean {
  return events.some(e =>
    typeof e.id === 'number' && typeof ev.id === 'number'
      ? e.id === ev.id
      : e.rule_id === ev.rule_id &&
        e.tab === ev.tab &&
        e.state === ev.state &&
        e.timestamp === ev.timestamp);
}

/** Добавляет событие в начало журнала; дубль не добавляется (возвращается копия), длина ограничена limit. */
export function addAlertEvent(events: readonly AlertEventDto[], ev: AlertEventDto, limit = 100): AlertEventDto[] {
  if (isDuplicateAlert(events, ev)) return events.slice();
  return [ev, ...events].slice(0, limit);
}
