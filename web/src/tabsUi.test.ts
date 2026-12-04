import { describe, expect, it } from 'vitest';
import { addressKey, normalizeTabSort, sortTabs } from './tabsUi';

const t = (id: string, name: string, url: string | null, online = true, kind = 'remote') => ({ id, name, url, online, kind });
const local = t('local', 'Я', null, true, 'local');

describe('sortTabs', () => {
  const tabs = [local, t('r1', 'ПК10', 'http://192.168.2.10:8086'), t('r2', 'ПК2', 'http://192.168.2.9:8086', false), t('r3', 'alpha', 'http://nas.lan:8086'), t('r4', 'Бета', 'http://10.0.0.5:8086', false)];

  it('manual keeps the given order', () => {
    expect(sortTabs(tabs, 'manual').map(x => x.id)).toEqual(['local', 'r1', 'r2', 'r3', 'r4']);
  });

  it('the local tab is always first, whatever the mode', () => {
    for (const mode of ['manual', 'name', 'status', 'address'] as const)
      expect(sortTabs([...tabs].reverse(), mode)[0].id).toBe('local');
  });

  it('by name uses natural order and ignores case', () => {
    expect(sortTabs(tabs, 'name').map(x => x.name)).toEqual(['Я', 'Бета', 'ПК2', 'ПК10', 'alpha']);   // русская сортировка: кириллица раньше латиницы
  });

  it('online first, then by name', () => {
    expect(sortTabs(tabs, 'status').map(x => x.id)).toEqual(['local', 'r1', 'r3', 'r4', 'r2']);
  });

  it('by address compares IPv4 numerically and puts host names after addresses', () => {
    expect(sortTabs(tabs, 'address').map(x => x.id)).toEqual(['local', 'r4', 'r2', 'r1', 'r3']);
  });

  it('does not change the input array', () => {
    const copy = [...tabs];
    sortTabs(tabs, 'name');
    expect(tabs).toEqual(copy);
  });

  it('ties are broken by id so the order is stable', () => {
    const same = [local, t('r2', 'X', null), t('r1', 'X', null)];
    expect(sortTabs(same, 'name').map(x => x.id)).toEqual(['local', 'r1', 'r2']);
  });
});

describe('helpers', () => {
  it('addressKey pads IPv4 octets and survives garbage', () => {
    expect(addressKey('http://192.168.2.9:8086')).toBe('192.168.002.009');
    expect(addressKey('http://NAS.lan:8086')).toBe('~nas.lan');
    expect(addressKey('not a url')).toBe('~not a url');
    expect(addressKey(null)).toBe('~');
  });

  it('unknown sort modes fall back to manual', () => {
    expect(normalizeTabSort('name')).toBe('name');
    expect(normalizeTabSort('whatever')).toBe('manual');
    expect(normalizeTabSort(undefined)).toBe('manual');
  });
});
