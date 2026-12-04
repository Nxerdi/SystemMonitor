import { describe, expect, it } from 'vitest';
import { hotkeyFromKeyEvent, monitorLabel, overlayHotkeyProblem, settingsSections } from './settingsUi';

describe('overlayHotkeyProblem', () => {
  it('explains registration failure and includes the hotkey', () => {
    expect(overlayHotkeyProblem({ hotkey: 'Win+B', hotkey_registered: false })).toBe(
      'Сочетание Win+B не удалось зарегистрировать: оно зарезервировано Windows или занято другой программой. Выберите другое.'
    );
  });

  it.each([true, null, undefined])('has no warning for status %s', hotkey_registered => {
    expect(overlayHotkeyProblem({ hotkey: 'Shift+B', hotkey_registered })).toBeNull();
  });

  it('has no warning when status is omitted', () => {
    expect(overlayHotkeyProblem({ hotkey: 'Shift+B' })).toBeNull();
  });
});

describe('settingsSections', () => {
  it('keeps the Windows section order by default', () => {
    const order = ['alerts', 'tabs', 'game', 'overlay', 'sensors', 'general'];
    expect(settingsSections(undefined)).toEqual(order);
    expect(settingsSections('windows')).toEqual(order);
  });

  it('omits Windows-only sections on Linux', () => {
    expect(settingsSections('linux')).toEqual(['alerts', 'tabs', 'sensors', 'general']);
  });
});

describe('hotkeyFromKeyEvent', () => {
  const base = { key: 'b', code: 'KeyB', ctrlKey: false, shiftKey: false, altKey: false, metaKey: false };
  it.each([
    [{ shiftKey: true }, 'Shift+B'],
    [{ key: 'o', code: 'KeyO', ctrlKey: true, altKey: true }, 'Ctrl+Alt+O'],
    [{ key: 'F9', code: 'F9' }, 'F9'],
    [{ key: 'f24', code: 'F24' }, 'F24'],
    [{ key: 'F25', code: 'F25', ctrlKey: true }, null],
    [{}, null],
    [{ metaKey: true }, 'Win+B'],
    [{ key: 'и', shiftKey: true }, 'Shift+B'],
    [{ key: '5', code: 'Digit5', ctrlKey: true }, 'Ctrl+5'],
    [{ key: '%', code: 'Digit5', shiftKey: true }, 'Shift+5'],
    [{ key: '0', code: 'Digit0' }, null],
    [{ key: 'Home', code: 'Home' }, null],
    [{ key: 'Home', code: 'Home', ctrlKey: true }, 'Ctrl+Home'],
    [{ key: 'pagedown', code: 'PageDown', altKey: true }, 'Alt+PageDown'],
    [{ key: ' ', code: 'Space', ctrlKey: true }, null],
    [{ key: 'Enter', code: 'Enter', altKey: true }, null],
    [{ key: '1', code: 'Numpad1', ctrlKey: true }, null],
    [{ ctrlKey: true, altKey: true, shiftKey: true, metaKey: true }, 'Ctrl+Alt+Shift+Win+B'],
    [{ key: 'F1', code: 'F1', ctrlKey: true }, 'Ctrl+F1'],
  ])('captures %j as %s', (patch, expected) => {
    expect(hotkeyFromKeyEvent({ ...base, ...patch })).toBe(expected);
  });

  it.each(['Shift', 'Control', 'Alt', 'Meta', 'AltGraph', 'OS'])('ignores modifier %s', key => {
    expect(hotkeyFromKeyEvent({ ...base, key, code: `${key}Left`, ctrlKey: true })).toBeNull();
  });

  it.each(['Insert', 'Delete', 'Home', 'End', 'PageUp', 'PageDown'])('supports %s with a modifier', key => {
    expect(hotkeyFromKeyEvent({ ...base, key, code: key, shiftKey: true })).toBe(`Shift+${key}`);
  });
});

describe('monitorLabel', () => {
  const monitor = { id: '\\\\.\\DISPLAY2', name: 'Монитор 2', width: 3440, height: 1440, primary: false };
  it('shows the name and resolution', () => {
    expect(monitorLabel(monitor)).toBe('Монитор 2 · 3440×1440');
  });
  it('marks the primary monitor', () => {
    expect(monitorLabel({ ...monitor, primary: true })).toBe('Монитор 2 · 3440×1440 (основной)');
  });
});
