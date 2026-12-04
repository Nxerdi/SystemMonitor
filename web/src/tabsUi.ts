export type TabSort = 'manual' | 'name' | 'status' | 'address';

export const TAB_SORT_MODES: { id: TabSort; label: string; hint: string }[] = [
  { id: 'manual', label: 'Вручную', hint: 'порядок задаётся перетаскиванием вкладок' },
  { id: 'name', label: 'По имени', hint: 'по алфавиту, числа в именах учитываются (ПК2 раньше ПК10)' },
  { id: 'status', label: 'Онлайн первыми', hint: 'сначала доступные компьютеры, внутри — по имени' },
  { id: 'address', label: 'По адресу', hint: 'по IP-адресу или имени хоста' }
];

/** Значение из конфигурации или чужого ответа: неизвестное — ручной порядок, а не ошибка. */
export function normalizeTabSort(raw: unknown): TabSort {
  return TAB_SORT_MODES.find(m => m.id === raw)?.id ?? 'manual';
}

interface SortableTab {
  id: string;
  name: string;
  kind: string;
  url?: string | null;
  online: boolean;
}

/** Сравнение по кодам символов: localeCompare считал бы знак «~» раньше цифр, а адреса должны идти перед именами хостов. */
const plain = (a: string, b: string) => (a < b ? -1 : a > b ? 1 : 0);

const collator = new Intl.Collator('ru', { numeric: true, sensitivity: 'base' });

/** Ключ адреса: IPv4 сравнивается по числам (192.168.2.9 раньше 192.168.2.10), остальное — как текст после адресов. */
export function addressKey(url: string | null | undefined): string {
  let host = '';
  try { host = new URL(url ?? '').hostname; } catch { host = url ?? ''; }
  const m = /^(\d{1,3})\.(\d{1,3})\.(\d{1,3})\.(\d{1,3})$/.exec(host);
  return m ? m.slice(1).map(p => p.padStart(3, '0')).join('.') : `~${host.toLowerCase()}`;
}

/**
 * Порядок вкладок для показа. Локальная вкладка всегда первая; при ручном порядке остальные идут как есть.
 * Сортировка не меняет сохранённый ручной порядок: вернувшись к «Вручную», пользователь видит свою расстановку.
 */
export function sortTabs<T extends SortableTab>(tabs: readonly T[], mode: TabSort): T[] {
  const local = tabs.filter(t => t.kind !== 'remote');
  const remote = tabs.filter(t => t.kind === 'remote');
  const byName = (a: T, b: T) => collator.compare(a.name, b.name) || a.id.localeCompare(b.id);
  let sorted: T[];
  switch (mode) {
    case 'name': sorted = [...remote].sort(byName); break;
    case 'status': sorted = [...remote].sort((a, b) => Number(b.online) - Number(a.online) || byName(a, b)); break;
    case 'address': sorted = [...remote].sort((a, b) => plain(addressKey(a.url), addressKey(b.url)) || byName(a, b)); break;
    default: sorted = remote;
  }
  return [...local, ...sorted];
}
