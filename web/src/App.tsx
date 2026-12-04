import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { AddMenu } from './components/ShellParts';
import { Rail } from './components/Rail';
import { Topbar } from './components/Topbar';
import { FleetView } from './components/FleetView';
import { DebugPanel } from './components/DebugPanel';
import { GridCanvas } from './components/GridCanvas';
import { OverlayCanvas } from './components/OverlayCanvas';
import { renderWidgetContent } from './components/Widgets';
import { AlertBanner } from './components/AlertsPanel';
import { store } from './store';
import { addOverlayWidget, defaultLayout, defaultOverlayLayout, loadLayout, newId, saveLayout, setLayoutSaver, widgetSupported, type Widget, type WidgetType } from './layout';
import { findPreset, pinMachine, presetFromSearch } from './presets';
import { defaultPage, pageToStorage, parsePage, type Page } from './shellUi';
import { timeLabel } from './format';

/** ?overlay=1 — второе окно приложения поверх игры (см. src/SystemMonitor/UI/OverlayWindow.cs). */
const isOverlay = new URLSearchParams(location.search).get('overlay') === '1';

/** Настройки подложки оверлея — не раскладка, отдельные ключи, переживают сброс раскладки. */
const LS_KEY_BG_ALPHA = 'sm.overlay.bgAlpha';
const LS_KEY_SNAP = 'sm.overlay.snap';
const LS_KEY_ACTIVE_PRESET = 'sm.preset.active';   // до рейки: только пресет; читается при переходе на LS_KEY_PAGE
const LS_KEY_PAGE = 'sm.page';
const LS_KEY_EDIT = 'sm.edit';
const LS_KEY_RAIL = 'sm.rail.open';

function loadNumber(key: string, fallback: number): number {
  try {
    const raw = localStorage.getItem(key);
    const n = raw == null ? NaN : parseFloat(raw);
    return Number.isFinite(n) ? n : fallback;
  } catch { return fallback; }
}

function loadBool(key: string, fallback: boolean): boolean {
  try {
    const raw = localStorage.getItem(key);
    return raw == null ? fallback : raw === '1';
  } catch { return fallback; }
}

export default function App() {
  const [, force] = useState(0);
  const [debugOpen, setDebugOpen] = useState(false);
  // вкладка пресета (?preset=Имя): своя раскладка, правки уходят в сам пресет, основная раскладка не трогается
  const presetParam = useMemo(() => (isOverlay ? null : presetFromSearch(window.location.search)), []);
  const [presetState, setPresetState] = useState<'loading' | 'ready' | 'missing'>(presetParam ? 'loading' : 'ready');
  const [widgets, setWidgets] = useState<Widget[]>(() => (presetParam ? [] : loadLayout(isOverlay).widgets));
  const [overlayEditing, setOverlayEditing] = useState(false);
  const [overlaySnap, setOverlaySnap] = useState(() => loadBool(LS_KEY_SNAP, true));
  const [overlayBgAlpha, setOverlayBgAlpha] = useState(() => loadNumber(LS_KEY_BG_ALPHA, 0.55));

  useEffect(() => { try { localStorage.setItem(LS_KEY_SNAP, overlaySnap ? '1' : '0'); } catch { /* ignore */ } }, [overlaySnap]);
  useEffect(() => { try { localStorage.setItem(LS_KEY_BG_ALPHA, String(overlayBgAlpha)); } catch { /* ignore */ } }, [overlayBgAlpha]);

  // click-through — состояние нативного окна, странице оно само по себе не видно;
  // OverlayWindow.cs шлёт "edit-on"/"edit-off" через PostWebMessageAsString при каждом Shift+B
  useEffect(() => {
    if (!isOverlay) return;
    const webview = (window as unknown as { chrome?: { webview?: { addEventListener: (e: string, cb: (ev: { data: unknown }) => void) => void } } }).chrome?.webview;
    if (!webview) return;
    const onMessage = (e: { data: unknown }) => setOverlayEditing(e.data === 'edit-on');
    webview.addEventListener('message', onMessage);
  }, []);

  // Активный пресет: его раскладка сейчас на экране, и правки уходят в него (а не в основную раскладку).
  // Основная раскладка (localStorage) — это «пресет по умолчанию», когда активного пресета нет.
  const [activePreset, setActivePreset] = useState<string | null>(null);
  const [fleet, setFleet] = useState(false);
  const [editing, setEditing] = useState(() => loadBool(LS_KEY_EDIT, false));
  const [railOpen, setRailOpen] = useState(() => loadBool(LS_KEY_RAIL, true));
  useEffect(() => { try { localStorage.setItem(LS_KEY_EDIT, editing ? '1' : '0'); } catch { /* ignore */ } }, [editing]);
  useEffect(() => { try { localStorage.setItem(LS_KEY_RAIL, railOpen ? '1' : '0'); } catch { /* ignore */ } }, [railOpen]);
  const pending = useRef<{ name: string; widgets: Widget[] } | null>(null);
  const saveTimer = useRef<ReturnType<typeof setTimeout> | undefined>(undefined);

  const flushPreset = useCallback(() => {
    clearTimeout(saveTimer.current);
    const p = pending.current;
    pending.current = null;
    if (p) void store.savePreset(p.name, p.widgets);
  }, []);

  const selectPreset = useCallback((name: string | null) => {
    flushPreset();   // несохранённые правки прежнего пресета не должны потеряться при переключении
    setFleet(false);
    if (name === null) {
      setLayoutSaver(null);
      setActivePreset(null);
      setWidgets(loadLayout(false).widgets);
      try { localStorage.setItem(LS_KEY_PAGE, 'main'); } catch { /* ignore */ }
      document.title = 'System Monitor';
      return;
    }
    const p = findPreset(store.presets ?? [], name);
    if (!p) return;
    setActivePreset(p.name);
    setWidgets(p.widgets);
    // правки сохраняются с небольшой задержкой: перетаскивание даёт десятки записей подряд
    setLayoutSaver(next => {
      pending.current = { name: p.name, widgets: next };
      clearTimeout(saveTimer.current);
      saveTimer.current = setTimeout(flushPreset, 600);
    });
    try { localStorage.setItem(LS_KEY_PAGE, pageToStorage({ kind: 'preset', name: p.name })); } catch { /* ignore */ }
    document.title = `${p.name} — System Monitor`;
  }, [flushPreset]);

  const selectPage = useCallback((page: Page) => {
    if (page.kind === 'fleet') {
      flushPreset();
      setLayoutSaver(null);
      setActivePreset(null);
      setFleet(true);
      try { localStorage.setItem(LS_KEY_PAGE, 'fleet'); } catch { /* ignore */ }
      document.title = 'Обзор парка — System Monitor';
    } else selectPreset(page.kind === 'preset' ? page.name : null);
  }, [flushPreset, selectPreset]);

  // страница при открытии: ?preset=Имя открывает именно его; иначе — последняя выбранная; при первом запуске — обзор парка (от двух компьютеров) или основная
  const restored = useRef(false);
  useEffect(() => {
    if (isOverlay || restored.current || store.presets === null || !store.cfg) return;
    restored.current = true;
    if (presetParam) {
      if (findPreset(store.presets, presetParam)) { selectPage({ kind: 'preset', name: presetParam }); setPresetState('ready'); }
      else setPresetState('missing');
      return;
    }
    let saved: Page | null = null;
    try {
      saved = parsePage(localStorage.getItem(LS_KEY_PAGE));
      const legacy = localStorage.getItem(LS_KEY_ACTIVE_PRESET);
      if (!saved && legacy) saved = { kind: 'preset', name: legacy };
    } catch { /* ignore */ }
    if (saved?.kind === 'preset' && !findPreset(store.presets, saved.name)) saved = null;
    const page = saved ?? defaultPage(store.tabs.length);
    if (page.kind !== 'main') selectPage(page);
  });

  useEffect(() => () => flushPreset(), [flushPreset]);

  // закрепить выбранный компьютер на всех карточках (или открепить: карточки снова следуют за выбранным)
  const pinAll = (tabId: string | null) => {
    const next = pinMachine(widgets, tabId);
    setWidgets(next);
    saveLayout(next, false);
  };

  const createPreset = async (name: string) => {
    const r = await store.savePreset(name, widgets);
    if (r.ok) selectPreset(name);
    return r;
  };

  useEffect(() => {
    store.bootstrap();   // тема уже применена в main.tsx, до первой отрисовки
    return () => store.disconnect();
  }, []);

  useEffect(() => store.subscribe(() => force(x => x + 1)), []);

  // держим соединения со всеми компьютерами, которые сейчас показаны на экране
  const boundTabs = (fleet ? store.tabs.map(t => t.id) : widgets.map(w => w.tab).filter((t): t is string => !!t)).sort().join(',');
  useEffect(() => {
    store.useTabs(boundTabs ? boundTabs.split(',') : []);
  }, [boundTabs, store.activeTab]);

  const addWidget = (type: WidgetType) => {
    const nw = isOverlay
      ? addOverlayWidget(widgets, type, newId, window.innerWidth, window.innerHeight)
      : { id: newId(type), type, x: 0, y: widgets.reduce((m, w) => Math.max(m, w.y + w.h), 0), w: type.startsWith('chart') ? 6 : 4, h: type.startsWith('chart') ? 5 : 4 };
    const next = [...widgets, nw];
    setWidgets(next);
    saveLayout(next, isOverlay);
  };

  const resetLayout = () => {
    const def = isOverlay ? defaultOverlayLayout() : defaultLayout();
    setWidgets(def);
    saveLayout(def, isOverlay);
  };

  // стабильная ссылка: иначе эффект перетаскивания в GridCanvas пересоздаётся
  // на каждом снапшоте, то есть раз в секунду прямо посреди переноса окна
  const snap = store.snap;
  const cfg = store.cfg;

  // на Linux виджеты, которым нужна Windows, не показываем (но и не теряем из сохранённой раскладки)
  const platform = cfg?.platform;
  const hiddenWidgets = widgets.filter(w => !widgetSupported(w.type, platform));
  const visibleWidgets = hiddenWidgets.length === 0 ? widgets : widgets.filter(w => widgetSupported(w.type, platform));
  const hiddenRef = useRef<Widget[]>([]);
  hiddenRef.current = hiddenWidgets;
  const changeWidgets = useCallback((next: Widget[]) => setWidgets([...hiddenRef.current, ...next]), []);

  // Оверлей: холст на весь экран, без шапки/подвала/баннеров. В игровом режиме
  // (click-through включён, редактирование выключено) на экране остаются только
  // сами плитки — тулбар, крестики и ручки ресайза не рендерятся вовсе, а не
  // просто некликабельны: они бы отвлекали поверх игры без всякой пользы.
  if (isOverlay) {
    const bgStyle = { '--overlay-bg-alpha': overlayBgAlpha } as React.CSSProperties;
    return (
      <div className={`app app-overlay ${overlayEditing ? 'app-overlay-editing' : ''}`} style={bgStyle}>
        <OverlayCanvas
          widgets={widgets}
          onChange={changeWidgets}
          renderContent={renderWidgetContent}
          editing={overlayEditing}
          snap={overlaySnap}
        />
        {overlayEditing && (
          <div className="overlay-toolbar" data-no-drag>
            <span className="overlay-mode-badge on">✎ редактирование</span>
            {store.overlay?.hotkey && <span className="overlay-hotkey-hint">{store.overlay.hotkey} - выйти</span>}
            <AddMenu onAdd={addWidget} />
            <button className="btn" onClick={resetLayout} title="вернуть раскладку оверлея по умолчанию">⟲</button>
            <label className="overlay-toolbar-check" title="Притяжение к краям экрана и соседним плиткам">
              <input type="checkbox" checked={overlaySnap} onChange={e => setOverlaySnap(e.target.checked)} />
              прилипание
            </label>
            <label className="overlay-toolbar-slider" title="Прозрачность подложки плиток">
              фон
              <input
                type="range" min={0.15} max={1} step={0.05}
                value={overlayBgAlpha}
                onChange={e => setOverlayBgAlpha(parseFloat(e.target.value))}
              />
            </label>
          </div>
        )}
      </div>
    );
  }

  const pageTitle = fleet ? 'Обзор парка' : activePreset ?? 'Основная';
  const page: Page = fleet ? { kind: 'fleet' } : activePreset ? { kind: 'preset', name: activePreset } : { kind: 'main' };
  const openSource = (id: string) => { store.setActiveTab(id); selectPage({ kind: 'main' }); };

  return (
    <div className="app app-shell">
      <Rail page={page} onSelect={selectPage} onCreate={createPreset} debugOpen={debugOpen} onDebug={() => setDebugOpen(o => !o)}
        expanded={railOpen} onToggle={() => setRailOpen(o => !o)} />
      <div className="shell-main">
      <Topbar title={pageTitle} editable={!fleet} editing={editing && !fleet} onToggleEdit={() => setEditing(e => !e)}
        onAdd={addWidget} onReset={resetLayout} onPinAll={pinAll} onOpenSource={openSource} />

      <main>
        <AlertBanner />
        {!cfg?.elevated && platform !== 'linux' && (
          <div className="banner banner-warn">
            Запущено без прав администратора. Загрузка CPU/GPU, частоты, RAM и NVIDIA-датчики работают нативно;
            температуры CPU, мощности, напряжения и SMART дисков требуют запуска от администратора
            (или WMI-режима LibreHardwareMonitor: <code>source: "wmi"</code>).
          </div>
        )}
        {store.isTabOffline() && (
          <div className="banner banner-bad">
            Компьютер «{store.tabs.find(t => t.id === store.activeTab)?.name ?? store.activeTab}» не отвечает —
            сервер датчиков недоступен. Показаны последние полученные значения; остальные вкладки работают.
          </div>
        )}
        {store.status === 'lost' && (
          <div className="banner banner-bad">Соединение с backend потеряно — переподключение…</div>
        )}

        {presetState === 'loading' && <div className="banner">Загружаю пресет «{presetParam}»…</div>}
        {presetState === 'missing' && (
          <div className="banner banner-bad">
            Пресет «{presetParam}» не найден: его удалили или переименовали. <a href="/">Открыть основную панель</a>
          </div>
        )}
        {presetState === 'ready' && (fleet
          ? <FleetView onOpen={openSource} />
          : <GridCanvas widgets={visibleWidgets} onChange={changeWidgets} renderContent={renderWidgetContent} editing={editing} />)}

        <footer className="footer">
          <span>
            {cfg ? `refresh ${cfg.collector.refresh_interval_ms} ms · ` : ''}
            обновлено: {snap ? timeLabel(snap.timestamp) : '—'}{!fleet && editing ? ' · правка: перетаскивайте плитки за заголовок, тяните правый нижний угол для размера' : ''}
          </span>
          <span>{cfg?.version ? `SystemMonitor v${cfg.version}` : ''}</span>
        </footer>
      </main>
      </div>

      <DebugPanel open={debugOpen} onClose={() => setDebugOpen(false)} />
    </div>
  );
}
