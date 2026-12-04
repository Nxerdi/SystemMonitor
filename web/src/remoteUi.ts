import type { RemoteKind } from './store';
import type { FoundRemote, ScanResponse } from './types';

/** Порт по умолчанию: SM-server слушает 8086, сторонний LHM Web Server — 8085. */
export function defaultPort(kind: RemoteKind): string {
  return kind === 'sm' ? '8086' : '8085';
}

/** Что покажем под полями адреса: какой именно адрес будет опрашиваться. */
export function previewUrl(kind: RemoteKind, ip: string, port: string): string {
  const base = `http://${ip.trim() || '192.168.1.5'}:${port.trim() || defaultPort(kind)}`;
  return kind === 'sm' ? `${base}/api/v1/tree` : `${base}/data.json`;
}

/** Можно ли отправлять форму добавления: нужен только адрес. Ключ у SM-server необязателен (нужен, лишь если включён на сервере). */
export function canSubmitAdd(ip: string): boolean {
  return ip.trim().length > 0;
}

// ---------- поиск SM-server в локальной сети ----------

export const SCAN_DEFAULT_PORT = 8086;

/** Подсказка, когда поиск завершился без находок. */
export const SCAN_EMPTY_HINT =
  'SM-server в сети не найден. Проверьте, что он запущен, что порт 8086 открыт и что вы в той же сети.';

/** Порт для поиска из поля «Порт»: целое от 1 до 65535, иначе стандартный 8086. */
export function scanPortFrom(text: string): number {
  const t = text.trim();
  if (!/^\d{1,5}$/.test(t)) return SCAN_DEFAULT_PORT;
  const n = Number(t);
  return n >= 1 && n <= 65535 ? n : SCAN_DEFAULT_PORT;
}

/** Кнопка «Найти в сети» доступна при добавлении SM-server, пока поиск не идёт. */
export function canScan(kind: RemoteKind, mode: 'add' | 'edit', busy: boolean): boolean {
  return kind === 'sm' && mode === 'add' && !busy;
}

function pluralRu(n: number, forms: [string, string, string]): string {
  const m10 = n % 10;
  const m100 = n % 100;
  if (m10 === 1 && m100 !== 11) return forms[0];
  if (m10 >= 2 && m10 <= 4 && (m100 < 12 || m100 > 14)) return forms[1];
  return forms[2];
}

/** Строка под кнопкой поиска: что просмотрено и сколько найдено, либо причина неудачи. */
export function scanSummary(res: ScanResponse): string {
  if (!res.ok) return res.error || 'Поиск не удался.';
  const where = res.ranges.length > 0 ? ` в ${res.ranges.join(', ')}` : '';
  const text = `Просмотрено ${res.scanned} ${pluralRu(res.scanned, ['адрес', 'адреса', 'адресов'])}${where}: найдено ${res.found.length}.`;
  return res.timed_out ? `${text} Поиск прерван по времени — список может быть неполным.` : text;
}

/** Подпись найденной машины: «Example-Remote · 192.168.2.50:8086 · 1.1.0» (версия — если известна). */
export function foundLabel(f: FoundRemote): string {
  return [f.machine, `${f.host}:${f.port}`, f.version].filter(p => p && String(p).length > 0).join(' · ');
}

/** Что подставить в форму добавления при выборе найденной машины. */
export function applyFoundToForm(f: FoundRemote): { name: string; ip: string; port: string } {
  return { name: f.machine, ip: f.host, port: String(f.port) };
}

/** Состояние строки в списке найденных: уже добавлена, нужен ключ или можно добавить сразу. */
export function foundState(f: FoundRemote, addedNow: readonly string[] = []): 'added' | 'key' | 'open' {
  if (f.added || addedNow.includes(f.url)) return 'added';
  return f.auth_required ? 'key' : 'open';
}

function str(v: unknown, max: number): string {
  return typeof v === 'string' ? v.slice(0, max) : '';
}

/**
 * Ответ backend в безопасный для интерфейса вид: чужие и испорченные поля не должны ронять рендер.
 * Строки обрезаются, записи без адреса и с невозможным портом отбрасываются.
 */
export function parseScanResponse(json: unknown): ScanResponse {
  const o = (json && typeof json === 'object' ? json : {}) as Record<string, unknown>;
  const found: FoundRemote[] = [];
  if (Array.isArray(o.found)) {
    for (const raw of o.found) {
      if (!raw || typeof raw !== 'object') continue;
      const f = raw as Record<string, unknown>;
      const port = typeof f.port === 'number' && Number.isInteger(f.port) ? f.port : 0;
      const host = str(f.host, 64);
      if (!host || port < 1 || port > 65535) continue;
      found.push({
        url: str(f.url, 200) || `http://${host}:${port}`,
        host,
        port,
        machine: str(f.machine, 64) || host,
        server: str(f.server, 32),
        version: str(f.version, 32),
        auth_required: f.auth_required === true,
        added: f.added === true
      });
    }
  }
  const ranges = Array.isArray(o.ranges) ? o.ranges.filter((r): r is string => typeof r === 'string').slice(0, 8) : [];
  return {
    ok: o.ok === true,
    scanned: typeof o.scanned === 'number' && Number.isFinite(o.scanned) ? o.scanned : 0,
    ranges,
    found,
    timed_out: o.timed_out === true,
    error: typeof o.error === 'string' ? o.error : null
  };
}
