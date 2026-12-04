import { useEffect, useRef, useState } from 'react';
import { store, type TabInfo } from '../store';
import { Badge } from './ui';
import {
  THEMES, PALETTES, DEFAULT_PALETTE, THEME_PREVIEW,
  currentTheme, setTheme, setPalette, activePaletteId,
  isLightBase, paletteColors
} from '../theme';
import { CATALOG } from './Widgets';
import { WIDGET_LABELS, widgetSupported, type WidgetType } from '../layout';
import { RemoteModal } from './RemoteModal';
import { AddSourceModal, type InfrastructureKind } from './AddSourceModal';
import { GameModeBadge } from './SettingsModal';
import { onMaximizedChange, sendWindowCommand } from '../appWindow';
import { sortTabs } from '../tabsUi';
import { IconPin } from './icons';

/** Свернуть / развернуть / закрыть — вместо системного заголовка. */
export function WindowControls() {
  const [maximized, setMaximized] = useState(false);

  useEffect(() => onMaximizedChange(setMaximized), []);

  return (
    <div className="win-controls" data-no-drag>
      <button className="win-btn" title="свернуть" onClick={() => sendWindowCommand('minimize')}>
        <svg width="10" height="10" viewBox="0 0 10 10"><path d="M0 5 H10" stroke="currentColor" strokeWidth="1.2" /></svg>
      </button>
      <button className="win-btn" title={maximized ? 'восстановить' : 'развернуть'} onClick={() => sendWindowCommand('maximize')}>
        {maximized ? (
          <svg width="10" height="10" viewBox="0 0 10 10"><path d="M2.5 2.5 H7.5 V7.5 H2.5 Z M0.8 7.2 V0.8 H7.2" stroke="currentColor" strokeWidth="1.1" fill="none" /></svg>
        ) : (
          <svg width="10" height="10" viewBox="0 0 10 10"><rect x="0.6" y="0.6" width="8.8" height="8.8" stroke="currentColor" strokeWidth="1.1" fill="none" /></svg>
        )}
      </button>
      <button className="win-btn win-close" title="свернуть в трей" onClick={() => sendWindowCommand('close')}>
        <svg width="10" height="10" viewBox="0 0 10 10"><path d="M0.5 0.5 L9.5 9.5 M9.5 0.5 L0.5 9.5" stroke="currentColor" strokeWidth="1.2" /></svg>
      </button>
    </div>
  );
}

/** Счётчик активных тревог; молчит, когда всё в норме. */
export function AlertBell() {
  const active = store.activeAlerts();
  if (active.length === 0) return null;
  return (
    <Badge tone="bad" title={active.map(a => a.text).join('\n')}>
      🔔 {active.length}
    </Badge>
  );
}

/**
 * Компьютеры: чипы с точкой состояния (на узкой панели — выпадающий список). Щелчок выбирает компьютер, правая кнопка — настройки и удаление,
 * «+» добавляет. Кнопка с булавкой закрепляет выбранный компьютер на всех карточках страницы.
 */
export function MachineBar({ onPinAll }: { onPinAll: (tabId: string | null) => void }) {
  const [, force] = useState(0);
  const [menu, setMenu] = useState<{ x: number; y: number; tab: TabInfo } | null>(null);
  const [modal, setModal] = useState<{ mode: 'add' | 'edit'; tab?: TabInfo } | null>(null);
  const [source, setSource] = useState<InfrastructureKind | 'add' | null>(null);
  const dragId = useRef<string | null>(null);
  const tabs = sortTabs(store.tabs, store.tabSort);
  const manual = store.tabSort === 'manual';
  const active = store.tabs.find(t => t.id === store.activeTab);

  const onDropOn = (target: TabInfo) => {
    const src = dragId.current;
    dragId.current = null;
    if (!src || src === target.id || !manual) return;
    const remoteIds = store.tabs.filter(t => t.kind === 'remote').map(t => t.id);
    if (!remoteIds.includes(src)) return;
    const without = remoteIds.filter(id => id !== src);
    let next: string[];
    if (target.id === 'local') next = [src, ...without];
    else {
      next = [];
      for (const id of without) {
        if (id === target.id) next.push(src);
        next.push(id);
      }
    }
    store.reorderTabs(next).then(() => force(x => x + 1));
  };

  return (
    <div className={`machines ${tabs.length > 5 && !manual ? 'machines-many' : ''}`} data-no-drag>
      <div className="machine-chips">
        {tabs.map(t => (
          <button
            key={t.id}
            className={`chip ${store.activeTab === t.id ? 'chip-active' : ''}`}
            onClick={() => store.setActiveTab(t.id)}
            onContextMenu={e => {
              if (t.kind !== 'remote' && t.kind !== 'infrastructure') return;
              e.preventDefault();
              setMenu({ x: e.clientX, y: e.clientY, tab: t });
            }}
            draggable={t.kind === 'remote' && manual}
            onDragStart={e => { dragId.current = t.id; e.dataTransfer.effectAllowed = 'move'; }}
            onDragOver={e => e.preventDefault()}
            onDrop={e => { e.preventDefault(); onDropOn(t); }}
            title={t.url ? `${t.name}\n${t.url}` : t.name}
          >
            <span className={`tab-dot ${t.online ? 'on' : 'off'}`} />
            <span className="chip-label">{t.name}</span>
          </button>
        ))}
      </div>
      {/* узкая панель: те же компьютеры одним списком */}
      <select className="machine-select" value={store.activeTab} onChange={e => store.setActiveTab(e.target.value)} title="Источник" aria-label="Источник">
        {tabs.map(t => <option key={t.id} value={t.id}>{t.online ? '' : '× '}{t.name}</option>)}
      </select>
      <button className="btn machine-add" title="Добавить источник" aria-label="Добавить источник" onClick={() => setSource('add')}>+ Источник</button>
      {(active?.kind === 'remote' || active?.kind === 'infrastructure') &&
        <button className="icon-btn" aria-label="Настройки источника" title={`Настройки: ${active.name}`}
          onClick={() => {
            if (active.kind === 'remote') setModal({ mode: 'edit', tab: active });
            else setSource(active.id === 'infra-router' ? 'openwrt' : 'proxmox');
          }}>⚙</button>}
      <button
        className="icon-btn"
        title={`закрепить «${active?.name ?? 'выбранный компьютер'}» на всех карточках этой страницы`}
        onClick={() => onPinAll(store.activeTab)}
      >
        <IconPin />
      </button>

      {menu && (
        <>
          <div className="pop-overlay" data-no-drag onClick={() => setMenu(null)} onContextMenu={e => { e.preventDefault(); setMenu(null); }} />
          <div className="ctx-menu" data-no-drag style={{ left: menu.x, top: menu.y }}>
            <button onClick={() => {
              if (menu.tab.kind === 'infrastructure') setSource(menu.tab.id === 'infra-router' ? 'openwrt' : 'proxmox');
              else setModal({ mode: 'edit', tab: menu.tab });
              setMenu(null);
            }}>⚙ Настройки…</button>
            {menu.tab.kind === 'remote' && <button
              className="ctx-danger"
              onClick={() => {
                if (confirm(`Убрать «${menu.tab.name}» из мониторинга?`)) void store.removeRemote(menu.tab.id).then(result => {
                  if (!result.ok) alert(result.error);
                  force(x => x + 1);
                });
                setMenu(null);
              }}
            >
              ✕ Удалить
            </button>}
          </div>
        </>
      )}
      {modal && <RemoteModal mode={modal.mode} tab={modal.tab} onClose={() => { setModal(null); force(x => x + 1); }} />}
      {source && <AddSourceModal initial={source === 'add' ? undefined : source} onClose={() => setSource(null)} />}
    </div>
  );
}

/** Окно времени графиков: 5 / 15 / 30 / 60 минут (на узкой панели — список). */
export function WindowSwitch() {
  const opts = [5, 15, 30, 60];
  return (
    <div className="seg" data-no-drag>
      <div className="seg-buttons">
        {opts.map(m => (
          <button key={m} className={`seg-btn ${store.windowMin === m ? 'seg-active' : ''}`} onClick={() => store.setWindow(m)} title={`график за ${m} мин`}>
            {m}
          </button>
        ))}
      </div>
      <select className="seg-select" value={store.windowMin} onChange={e => store.setWindow(Number(e.target.value))} title="окно графиков, минут">
        {opts.map(m => <option key={m} value={m}>{m} мин</option>)}
      </select>
    </div>
  );
}

/** Значок состояния: связь с приложением; по щелчку — источник данных, права, игровой режим. */
export function StatusMenu() {
  const [open, setOpen] = useState(false);
  const cfg = store.cfg;
  return (
    <div className="add-menu" data-no-drag>
      <button className="icon-btn" onClick={() => setOpen(o => !o)} title={`состояние: websocket ${store.status}`}>
        <span className={`ws-dot ws-${store.status}`} />
      </button>
      {open && (
        <>
          <div className="pop-overlay" data-no-drag onClick={() => setOpen(false)} />
          <div className="add-popup status-pop" data-no-drag>
            <div className="add-group">Состояние</div>
            <div className="status-row"><span>связь</span><b>{store.status === 'live' ? 'есть' : store.status === 'lost' ? 'потеряна' : 'подключение…'}</b></div>
            {cfg && (
              <>
                <div className="status-row"><span>источник</span><Badge tone={cfg.collector.source === 'mock' ? 'warn' : 'accent'} title="источник данных">{cfg.collector.source}</Badge></div>
                <div className="status-row"><span>права</span>
                  {cfg.elevated
                    ? <Badge tone="good" title="запущено с правами администратора">admin</Badge>
                    : <Badge tone="warn" title="без прав администратора температуры и мощность могут быть недоступны">no admin</Badge>}
                </div>
              </>
            )}
            <div className="status-row"><span>игра</span><GameModeBadge /> {!store.gameMode?.active && <span className="dim">не запущена</span>}</div>
          </div>
        </>
      )}
    </div>
  );
}

/** Тема и акцентная палитра. */
export function ThemePanel({ onClose }: { onClose: () => void }) {
  const [, force] = useState(0);
  const theme = currentTheme();
  const palId = activePaletteId();
  const pal = PALETTES.find(p => p.id === palId) ?? PALETTES[0];

  return (
    <>
      {/* data-no-drag: в своём окне шапка ловит pointerdown и отдаёт перетаскивание системе, а та съедает отпускание кнопки —
          клик по подложке тогда не закрывал бы меню */}
      <div className="pop-overlay" data-no-drag onClick={onClose} />
      <div className="add-popup appearance-pop" data-no-drag>
        <div className="add-group">Тема</div>
        <div className="theme-grid">
          {THEMES.map(t => {
            const p = PALETTES.find(x => x.id === (DEFAULT_PALETTE[t.id] ?? 'cyan')) ?? PALETTES[0];
            const ac = isLightBase(t.id) ? p.light[0] : p.dark[0];
            const pv = THEME_PREVIEW[t.id];
            return (
              <button key={t.id} className={`theme-card ${theme === t.id ? 'theme-card-active' : ''}`} title={t.hint}
                onClick={() => { setTheme(t.id); force(x => x + 1); }}>
                <span className="theme-swatch" style={{ background: pv[0], borderColor: ac }}>
                  <i style={{ background: pv[1] }} />
                  <i style={{ background: ac }} />
                </span>
                {t.label}
              </button>
            );
          })}
        </div>
        <div className="add-group">Акцент</div>
        <div className="pal-row">
          {PALETTES.map(p => {
            const c = isLightBase(theme) ? p.light[0] : p.dark[0];
            return (
              <button key={p.id} className={`pal-dot ${palId === p.id ? 'pal-dot-active' : ''}`} style={{ background: c }} title={p.label}
                onClick={() => { setPalette(p.id === palId ? null : p.id); force(x => x + 1); }} />
            );
          })}
        </div>
        <div className="appearance-note">палитра: {pal.label} · сброс — повторный клик по активной</div>
      </div>
    </>
  );
}

/** Значок акцентного цвета для кнопки темы. */
export function AccentDot() {
  return <span className="appearance-dot" style={{ background: paletteColors()[0] }} />;
}

/** Меню «добавить плитку» (каталог по группам). */
export function AddMenu({ onAdd, label = '+ окно', className = 'btn' }: { onAdd: (t: WidgetType) => void; label?: React.ReactNode; className?: string }) {
  const [open, setOpen] = useState(false);
  return (
    <div className="add-menu" data-no-drag>
      <button className={className} onClick={() => setOpen(o => !o)} title="добавить плитку на страницу">{label}</button>
      {open && (
        <>
          <div className="pop-overlay" data-no-drag onClick={() => setOpen(false)} />
          <div className="add-popup" data-no-drag>
            {CATALOG.map(group => ({ ...group, types: group.types.filter(t => widgetSupported(t, store.cfg?.platform)) })).filter(group => group.types.length > 0).map(group => (
              <div key={group.group}>
                <div className="add-group">{group.group}</div>
                {group.types.map(t => (
                  <button key={t} onClick={() => { onAdd(t); setOpen(false); }}>
                    {WIDGET_LABELS[t]}
                  </button>
                ))}
              </div>
            ))}
          </div>
        </>
      )}
    </div>
  );
}
