import type { OverlayDto, OverlayMonitorDto } from './types';

export function overlayHotkeyProblem(ov: Pick<OverlayDto, 'hotkey'> & { hotkey_registered?: boolean | null }): string | null {
  return ov.hotkey_registered === false
    ? `Сочетание ${ov.hotkey} не удалось зарегистрировать: оно зарезервировано Windows или занято другой программой. Выберите другое.`
    : null;
}

export type Section = 'alerts' | 'tabs' | 'game' | 'overlay' | 'sensors' | 'general';

export function settingsSections(platform: 'windows' | 'linux' | undefined): Section[] {
  return platform === 'linux'
    ? ['alerts', 'tabs', 'sensors', 'general']
    : ['alerts', 'tabs', 'game', 'overlay', 'sensors', 'general'];
}

interface HotkeyEvent {
  key: string;
  code: string;
  ctrlKey: boolean;
  shiftKey: boolean;
  altKey: boolean;
  metaKey: boolean;
}

export function hotkeyFromKeyEvent(e: HotkeyEvent): string | null {
  if (/^(shift|control|ctrl|alt|meta|os|win|altgraph)$/i.test(e.key)) return null;
  const modifiers = [
    e.ctrlKey && 'Ctrl', e.altKey && 'Alt', e.shiftKey && 'Shift', e.metaKey && 'Win'
  ].filter(Boolean);
  const fKey = /^F([1-9]|1\d|2[0-4])$/i.test(e.key);
  let key: string | undefined;
  if (fKey) key = e.key.toUpperCase();
  else if (/^Key[A-Z]$/i.test(e.code)) key = e.code.slice(3).toUpperCase();
  else if (/^Digit[0-9]$/i.test(e.code)) key = e.code.slice(5);
  else key = ['Insert', 'Delete', 'Home', 'End', 'PageUp', 'PageDown']
    .find(k => k.toLowerCase() === e.key.toLowerCase());
  if (!key || (!modifiers.length && !fKey)) return null;
  return [...modifiers, key].join('+');
}

export function monitorLabel(m: OverlayMonitorDto): string {
  return `${m.name} · ${m.width}×${m.height}${m.primary ? ' (основной)' : ''}`;
}
