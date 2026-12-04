import { useState } from 'react';
import { store } from '../store';
import { presetNameError, presetUrl, type Preset } from '../presets';
import { pageInitial, type Page } from '../shellUi';
import { SettingsModal } from './SettingsModal';
import { AccentDot, ThemePanel } from './ShellParts';
import { IconBug, IconChevronsLeft, IconChevronsRight, IconFleet, IconGear, IconMain, IconPlus } from './icons';

interface Props {
  page: Page;
  onSelect: (page: Page) => void;
  onCreate: (name: string) => Promise<{ ok: boolean; error?: string }>;
  debugOpen: boolean;
  onDebug: () => void;
  expanded: boolean;
  onToggle: () => void;
}

/**
 * Левая рейка: страницы панели (обзор парка, основная раскладка, пресеты) и редкие инструменты внизу (тема, настройки, отладка).
 * Свёрнутая — только значки; развёрнутая — с названиями.
 */
export function Rail({ page, onSelect, onCreate, debugOpen, onDebug, expanded, onToggle }: Props) {
  const presets: Preset[] = store.presets ?? [];
  const [adding, setAdding] = useState<string | null>(null);
  const [renaming, setRenaming] = useState<{ from: string; to: string } | null>(null);
  const [menu, setMenu] = useState<{ x: number; y: number; preset: Preset } | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [settings, setSettings] = useState(false);
  const [theme, setThemeOpen] = useState(false);

  const isActive = (p: Page) => p.kind === page.kind && (p.kind !== 'preset' || (page.kind === 'preset' && page.name.toLowerCase() === p.name.toLowerCase()));

  const create = async () => {
    if (adding === null) return;
    const problem = presetNameError(adding, presets);
    if (problem) { setError(problem); return; }
    const r = await onCreate(adding.trim());
    if (!r.ok) { setError(r.error ?? 'не удалось сохранить'); return; }
    setAdding(null);
    setError(null);
  };

  const rename = async () => {
    if (!renaming) return;
    const problem = presetNameError(renaming.to, presets, renaming.from);
    if (problem) { setError(problem); return; }
    const wasActive = page.kind === 'preset' && page.name.toLowerCase() === renaming.from.toLowerCase();
    const r = await store.renamePreset(renaming.from, renaming.to.trim());
    if (!r.ok) { setError(r.error ?? 'не удалось переименовать'); return; }
    setError(null);
    setRenaming(null);
    if (wasActive) onSelect({ kind: 'preset', name: renaming.to.trim() });
  };

  const remove = async (p: Preset) => {
    setMenu(null);
    if (!confirm(`Удалить пресет «${p.name}»?`)) return;
    const wasActive = page.kind === 'preset' && page.name.toLowerCase() === p.name.toLowerCase();
    const r = await store.deletePreset(p.name);
    if (!r.ok) { setError(r.error ?? 'не удалось удалить'); return; }
    if (wasActive) onSelect({ kind: 'main' });
  };

  const item = (key: string, active: boolean, icon: React.ReactNode, label: string, onClick: () => void, extra?: Partial<React.HTMLAttributes<HTMLButtonElement>>) => (
    <button key={key} className={`rail-item ${active ? 'rail-item-active' : ''}`} onClick={onClick} title={label} {...extra}>
      <span className="rail-icon">{icon}</span>
      {expanded && <span className="rail-label">{label}</span>}
    </button>
  );

  return (
    <nav className={`rail ${expanded ? 'rail-open' : ''}`} data-no-drag aria-label="Страницы панели">
      <button className="rail-logo" onClick={onToggle} title={expanded ? 'свернуть панель' : 'развернуть панель'}>
        <svg width="22" height="22" viewBox="0 0 32 32"><path d="M4 22 L12 12 L18 17 L28 6" stroke="var(--accent)" strokeWidth="3" fill="none" strokeLinecap="round" strokeLinejoin="round" /></svg>
        {expanded && <span className="rail-brand">SYSTEM MONITOR</span>}
      </button>

      <div className="rail-pages">
        {item('fleet', isActive({ kind: 'fleet' }), <IconFleet />, 'Обзор парка', () => onSelect({ kind: 'fleet' }))}
        {item('main', isActive({ kind: 'main' }), <IconMain />, 'Основная', () => onSelect({ kind: 'main' }))}
        {presets.map(p => {
          if (renaming?.from === p.name) {
            return (
              <input
                key={p.name}
                className="preset-input rail-input"
                autoFocus
                value={renaming.to}
                onChange={e => { setRenaming({ from: p.name, to: e.target.value }); setError(null); }}
                onKeyDown={e => { if (e.key === 'Enter') void rename(); if (e.key === 'Escape') { setRenaming(null); setError(null); } }}
                onBlur={() => setRenaming(null)}
              />
            );
          }
          return item(`p:${p.name}`, isActive({ kind: 'preset', name: p.name }), <span className="rail-letter">{pageInitial(p.name)}</span>, p.name,
            () => onSelect({ kind: 'preset', name: p.name }),
            { onContextMenu: e => { e.preventDefault(); setMenu({ x: e.clientX, y: e.clientY, preset: p }); }, title: `${p.name}\nправая кнопка — переименовать, открыть в новой вкладке, удалить` });
        })}
        {adding === null
          ? item('add', false, <IconPlus />, 'Новая страница', () => { if (!expanded) onToggle(); setAdding(''); setError(null); }, { title: 'сохранить текущую раскладку как новую страницу' })
          : (
            <input
              className="preset-input rail-input"
              autoFocus
              value={adding}
              placeholder="название страницы"
              maxLength={60}
              onChange={e => { setAdding(e.target.value); setError(null); }}
              onKeyDown={e => { if (e.key === 'Enter') void create(); if (e.key === 'Escape') { setAdding(null); setError(null); } }}
              onBlur={() => { if (!adding.trim()) setAdding(null); }}
            />
          )}
        {error && <div className="preset-error rail-error">{error}</div>}
      </div>

      <div className="rail-bottom">
        <div className="rail-theme">
          {item('theme', theme, <AccentDot />, 'Тема и цвета', () => setThemeOpen(o => !o))}
          {theme && <ThemePanel onClose={() => setThemeOpen(false)} />}
        </div>
        {item('settings', false, <IconGear />, 'Настройки', () => setSettings(true))}
        {item('debug', debugOpen, <IconBug />, 'Отладка', onDebug)}
        {item('toggle', false, expanded ? <IconChevronsLeft /> : <IconChevronsRight />, expanded ? 'Свернуть' : 'Развернуть', onToggle)}
      </div>

      {menu && (
        <>
          <div className="pop-overlay" data-no-drag onClick={() => setMenu(null)} onContextMenu={e => { e.preventDefault(); setMenu(null); }} />
          <div className="ctx-menu" data-no-drag style={{ left: menu.x, top: menu.y }}>
            <button onClick={() => { setRenaming({ from: menu.preset.name, to: menu.preset.name }); setMenu(null); if (!expanded) onToggle(); }}>✎ Переименовать</button>
            <button onClick={() => { window.open(presetUrl(window.location.origin, menu.preset.name), '_blank'); setMenu(null); }}>↗ Открыть в новой вкладке</button>
            <button className="ctx-danger" onClick={() => void remove(menu.preset)}>✕ Удалить</button>
          </div>
        </>
      )}
      {settings && <SettingsModal onClose={() => setSettings(false)} />}
    </nav>
  );
}
