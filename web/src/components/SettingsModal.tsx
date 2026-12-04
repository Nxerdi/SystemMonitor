import { TelegramSettings } from './TelegramSettings';
import { useEffect, useRef, useState } from 'react';
import { createPortal } from 'react-dom';
import { store } from '../store';
import { AlertsSection } from './AlertsPanel';
import { Badge } from './ui';
import type { GameModeDto, OverlayDto } from '../types';
import { draftFrom, formatInterval, intervalOptions, moduleStatusLabel, sensorsDirty, type SensorsDraft } from '../sensorsUi';

import { TAB_SORT_MODES } from '../tabsUi';
import { hotkeyFromKeyEvent, monitorLabel, overlayHotkeyProblem, settingsSections, type Section } from '../settingsUi';
export type { Section } from '../settingsUi';

/** Окно настроек: оповещения, игровой режим, оверлей, источник датчиков. Открывается из шапки. */
export function SettingsModal({ onClose, initial }: { onClose: () => void; initial?: Section }) {
  const sections = settingsSections(store.cfg?.platform);
  const bodyRef = useRef<HTMLDivElement>(null);
  useEffect(() => {
    if (initial) bodyRef.current?.querySelector(`#settings-${initial}`)?.scrollIntoView({ block: 'start' });
  }, [initial]);

  useEffect(() => {
    void store.loadAlerts();
    void store.loadGameMode();
    void store.loadOverlay();
    void store.loadSensors();
    void store.loadAutostart();
  }, []);

  useEffect(() => {
    const onKey = (e: KeyboardEvent) => { if (e.key === 'Escape' && !e.defaultPrevented) onClose(); };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [onClose]);

  // портал в body: у шапки backdrop-filter, а он делает position:fixed относительным
  return createPortal(
    <div className="modal-overlay" onClick={onClose}>
      <div className="modal modal-wide" onClick={e => e.stopPropagation()}>
        <div className="settings-head">
          <div className="modal-title">Настройки</div>
          <button className="btn btn-sm" onClick={onClose} title="закрыть (Esc)">✕</button>
        </div>

        <div className="settings-body" ref={bodyRef}>
          {sections.map(section => (
            <section key={section} id={`settings-${section}`} aria-labelledby={`settings-${section}-heading`}
              className={`settings-section settings-${section}`}>
              {section === 'alerts' && <><div className="card-head settings-section-head"><h2 id="settings-alerts-heading">Оповещения</h2></div><AlertsSection showLog={false} /><TelegramSettings /></>}
              {section === 'tabs' && <><div className="card-head settings-section-head"><h2 id="settings-tabs-heading">Вкладки и компьютеры</h2></div><TabsSection /></>}
              {section === 'game' && <GameModeSection />}
              {section === 'overlay' && <OverlaySection />}
              {section === 'sensors' && <SensorsSection />}
              {section === 'general' && <><div className="card-head settings-section-head"><h2 id="settings-general-heading">Запуск</h2></div><GeneralSection /></>}
            </section>
          ))}
        </div>
      </div>
    </div>,
    document.body
  );
}

/** Пороги оповещений живут в AlertsSection; здесь — соседство с играми и анти-читом. */
function GameModeSection() {
  const gm = store.gameMode;
  const [list, setList] = useState<string | null>(null);

  if (!gm) return <><div className="card-head"><h2 id="settings-game-heading">Игровой режим</h2></div><div className="chart-empty">загрузка…</div></>;

  const processesText = list ?? gm.processes.join('\n');

  const saveProcesses = () => {
    const processes = processesText
      .split(/[\n,;]+/)
      .map(s => s.trim())
      .filter(Boolean);
    void store.setGameMode({ processes });
    setList(null);
  };

  return (
    <section className="card card-alerts">
      <div className="card-head">
        <h2 id="settings-game-heading">Игровой режим</h2>
        <div className="alerts-switches">
          {gm.active
            ? <Badge tone="bad" title={`включил: ${gm.trigger ?? '—'}`}>включён</Badge>
            : <Badge tone="good">выключен</Badge>}
          <Badge title="источник данных прямо сейчас">{gm.source}</Badge>
        </div>
      </div>

      <div className="settings-note">
        Игры с анти-читом (Dota 2, CS2, EAC, BattlEye) отказываются запускаться, когда рядом
        работает монитор, читающий датчики CPU через кольцевой драйвер — та же беда у
        RivaTuner и HWiNFO. На время игры этот источник выгружается: остаются загрузка
        CPU/GPU, частоты, RAM, диски и сеть, а температуры и мощности CPU показываются N/A.
      </div>

      <div className="alert-editor-row">
        <label className="chk" title="следить за списком процессов и включать режим автоматически">
          <input
            type="checkbox"
            checked={gm.enabled}
            onChange={e => void store.setGameMode({ enabled: e.target.checked })}
          />
          включать автоматически
        </label>
        <label className="chk" title="включить прямо сейчас, независимо от игр">
          <input
            type="checkbox"
            checked={gm.manual}
            onChange={e => void store.setGameMode({ manual: e.target.checked })}
          />
          включить вручную
        </label>
      </div>

      <div className="alert-editor-row">
        <label>
          Что делать во время игры
          <select
            value={gm.action}
            onChange={e => void store.setGameMode({ action: e.target.value as GameModeDto['action'] })}
          >
            <option value="driver">выгрузить источник с драйвером</option>
            <option value="pause">полностью остановить сбор</option>
            <option value="off">ничего не делать</option>
          </select>
        </label>
        <label title="как часто проверять список процессов">
          Проверка, с
          <input
            type="number"
            min={1}
            max={60}
            value={gm.poll_seconds}
            onChange={e => void store.setGameMode({ poll_seconds: Number(e.target.value) })}
          />
        </label>
      </div>

      <label className="settings-processes">
        Процессы игр (по одному в строке, без «.exe»)
        <textarea
          rows={6}
          value={processesText}
          onChange={e => setList(e.target.value)}
          spellCheck={false}
        />
      </label>

      <div className="alert-editor-actions">
        <button className="btn" onClick={saveProcesses} disabled={list === null}>ОК (применить)</button>
        {list !== null && <button className="btn" onClick={() => setList(null)}>Отмена</button>}
      </div>
    </section>
  );
}

/** Оверлей поверх игры: режим показа и хоткей редактирования (см. web/src/App.tsx ?overlay=1). */
function OverlaySection() {
  const ov = store.overlay;
  const [capturing, setCapturing] = useState(false);
  const inputRef = useRef<HTMLInputElement>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (!capturing) return;
    inputRef.current?.focus();
    const onKey = (e: KeyboardEvent) => {
      e.preventDefault();
      e.stopPropagation();
      if (e.key === 'Escape') { setCapturing(false); return; }
      const hotkey = hotkeyFromKeyEvent(e);
      if (!hotkey || e.repeat) return;
      setCapturing(false);
      setError(null);
      void store.setOverlay({ hotkey }).then(res => {
        if (!res.ok) setError(res.error ?? 'не удалось сохранить');
      });
    };
    window.addEventListener('keydown', onKey, true);
    return () => window.removeEventListener('keydown', onKey, true);
  }, [capturing]);

  if (!ov) return <><div className="card-head"><h2 id="settings-overlay-heading">Оверлей</h2></div><div className="chart-empty">загрузка…</div></>;

  const monitors = ov.monitors ?? [];
  const hotkeyProblem = overlayHotkeyProblem(ov);
  const save = async (patch: Partial<Pick<OverlayDto, 'hotkey' | 'display_mode' | 'monitor'>>) => {
    setError(null);
    const res = await store.setOverlay(patch);
    if (!res.ok) setError(res.error ?? 'не удалось сохранить');
  };

  return (
    <section className="card card-alerts">
      <div className="card-head">
        <h2 id="settings-overlay-heading">Оверлей</h2>
        <div className="alerts-switches">
          <Badge tone={ov.visible_now ? 'good' : 'neutral'}>{ov.visible_now ? 'сейчас показан' : 'сейчас скрыт'}</Badge>
        </div>
      </div>

      <div className="settings-note">
        Второе прозрачное окно с компактными плитками поверх игры (свободно
        двигаются и меняют размер). Сочетание {ov.hotkey} переключает редактирование —
        тащить и менять размер плиток можно только пока оно включено, всё
        остальное время клики проходят сквозь оверлей прямо в игру.
      </div>

      <div className="alert-editor-row">
        <label>
          Показывать
          <select
            value={ov.display_mode}
            onChange={e => void save({ display_mode: e.target.value as OverlayDto['display_mode'] })}
          >
            <option value="always">всегда</option>
            <option value="game-only">только в игре</option>
            <option value="off">выключено</option>
          </select>
        </label>
      </div>

      {monitors.length > 0 && (
        <div className="alert-editor-row">
          <label>
            Монитор
            <select value={ov.monitor ?? 'primary'} onChange={e => void save({ monitor: e.target.value })}>
              <option value="primary">Основной</option>
              {ov.monitor && ov.monitor !== 'primary' && !monitors.some(m => m.id === ov.monitor) && (
                <option value={ov.monitor}>Недоступен · {ov.monitor} (используется основной)</option>
              )}
              {monitors.map(m => <option key={m.id} value={m.id}>{monitorLabel(m)}</option>)}
            </select>
          </label>
        </div>
      )}
      <div className="settings-hotkey">
        <label className="settings-processes">
          Хоткей редактирования
          <input ref={inputRef} type="text" readOnly
            value={capturing ? 'Нажмите сочетание клавиш…' : ov.hotkey}
            aria-live="polite" />
        </label>
        <button className="btn" onClick={() => { setCapturing(!capturing); setError(null); }}>
          {capturing ? 'Отмена' : 'Изменить'}
        </button>
      </div>
      {hotkeyProblem && <div className="banner banner-bad">{hotkeyProblem}</div>}
      {error && <div className="banner banner-bad">{error}</div>}
      <div className="settings-note">Все изменения применяются сразу.</div>
    </section>
  );
}

/** Источник датчиков, набор модулей собственного источника, интервал опроса и диагностика. */
/** Запуск приложения: автозапуск при входе в систему (на Windows — задача планировщика, на Linux — XDG autostart). */
function TabsSection() {
  const [error, setError] = useState<string | null>(null);
  const mode = store.tabSort;
  const remotes = store.tabs.filter(t => t.kind === 'remote').length;
  const choose = async (id: typeof mode) => {
    setError(null);
    const r = await store.setTabSort(id);
    if (!r.ok) setError(r.error ?? 'не удалось сохранить порядок');
  };
  return (
    <div>
      <div className="settings-note">
        Порядок компьютеров в верхней строке. Локальный компьютер всегда первый. Выбранный порядок не стирает ручную расстановку:
        вернувшись к «Вручную», вы увидите вкладки там, где их оставили.
      </div>
      <div className="alert-editor-row">
        <label className="field">
          <span>Порядок компьютеров в верхней строке</span>
          <select value={mode} onChange={e => void choose(e.target.value as typeof mode)}>
            {TAB_SORT_MODES.map(m => <option key={m.id} value={m.id}>{m.label}</option>)}
          </select>
        </label>
        <span className="settings-note">{TAB_SORT_MODES.find(m => m.id === mode)?.hint}{remotes === 0 ? ' (удалённых компьютеров пока нет)' : ''}</span>
      </div>
      {error && <div className="modal-status st-bad">{error}</div>}
    </div>
  );
}

function GeneralSection() {
  const a = store.autostart;
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  if (!a) return <div className="settings-note">Загрузка…</div>;
  if (!a.supported) return <div className="settings-note">Автозапуск на этой системе не поддерживается.</div>;

  const toggle = async (enabled: boolean) => {
    setBusy(true);
    setError(null);
    const res = await store.setAutostart(enabled);
    setBusy(false);
    if (!res.ok) setError(res.error ?? 'не удалось изменить автозапуск');
  };

  return (
    <div>
      <div className="settings-note">
        Приложение стартует в фоне при входе в систему, без окна. Окно открывается из меню приложений
        (ярлык «System Monitor») или повторным запуском.
      </div>
      <div className="alert-editor-row">
        <label className="chk">
          <input type="checkbox" checked={a.enabled} disabled={busy} onChange={e => void toggle(e.target.checked)} />
          запускать при входе в систему
        </label>
        {a.enabled && a.path_matches === false && (
          <Badge tone="warn" title={`Автозапуск указывает на ${a.path ?? '—'}, а приложение сейчас запущено из ${a.exe_path}`}>
            путь устарел
          </Badge>
        )}
      </div>
      {a.enabled && a.path_matches === false && (
        <div className="settings-note">
          Автозапуск указывает на другое место ({a.path ?? '—'}). Выключите и включите его снова, чтобы он вёл на текущую копию.
        </div>
      )}
      {error && <div className="alert-editor-error">{error}</div>}
      {store.cfg?.platform === 'linux' && (
        <div className="alert-editor-row">
          <button
            className="btn btn-sm"
            title="У приложения нет значка в трее: остановить его можно здесь или командой systemmonitor --stop"
            onClick={() => {
              if (window.confirm('Остановить System Monitor? Графики и тревоги перестанут собираться, пока приложение не запустят снова.'))
                void store.stopApp();
            }}
          >Остановить System Monitor</button>
        </div>
      )}
    </div>
  );
}

function SensorsSection() {
  const dto = store.sensors;
  const [draft, setDraft] = useState<SensorsDraft | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  const reloading = dto?.reloading ?? false;

  // форма заполняется из сохранённого, пока пользователь её не тронул, и после каждого сохранения
  useEffect(() => {
    if (dto && draft === null) setDraft(draftFrom(dto));
  }, [dto, draft]);

  // пока источник пересоздаётся (драйвер поднимается десятки секунд) — опрашиваем состояние
  useEffect(() => {
    if (!reloading) return;
    const id = window.setInterval(() => void store.loadSensors(), 1000);
    return () => window.clearInterval(id);
  }, [reloading]);

  if (!dto || !draft) return <><div className="card-head"><h2 id="settings-sensors-heading">Датчики</h2></div><div className="chart-empty">загрузка…</div></>;

  const dirty = sensorsDirty(dto, draft);
  const pawnSelected = draft.source === 'pawn';
  const selected = dto.sources.find(x => x.id === draft.source);

  const toggleModule = (id: string, use: boolean) =>
    setDraft({ ...draft, disabled: use ? draft.disabled.filter(x => x !== id) : [...draft.disabled, id] });

  const save = async () => {
    setSaving(true);
    setError(null);
    const res = await store.setSensors({
      source: draft.source,
      disabled_modules: draft.disabled,
      refresh_interval_ms: draft.intervalMs
    });
    setSaving(false);
    if (res.ok) setDraft(null); // форма перечитается из ответа сервера
    else setError(res.error ?? 'не удалось сохранить');
  };

  return (
    <section className="card card-alerts">
      <div className="card-head">
        <h2 id="settings-sensors-heading">Датчики</h2>
        <div className="alerts-switches">
          <Badge title="источник, который работает прямо сейчас">{dto.running_kind}</Badge>
          {reloading && <Badge tone="warn" title="источник пересоздаётся, данные на время пропадут">применяется…</Badge>}
          {dto.driver_suspended && <Badge tone="warn" title="игровой режим выгрузил драйвер">драйвер выгружен</Badge>}
        </div>
      </div>

      <div className="settings-note">
        Откуда берутся температуры, мощности, вентиляторы и напряжения. Изменения вступают в силу сразу,
        без перезапуска приложения; на время переключения данные могут ненадолго пропасть.
      </div>

      <div className="alert-editor-row">
        <label>
          Источник датчиков
          <select value={draft.source} onChange={e => setDraft({ ...draft, source: e.target.value })}>
            {dto.sources.map(x => <option key={x.id} value={x.id}>{x.title}</option>)}
          </select>
        </label>
        <label>
          Интервал опроса
          <select value={draft.intervalMs} onChange={e => setDraft({ ...draft, intervalMs: Number(e.target.value) })}>
            {intervalOptions(draft.intervalMs, dto.min_interval_ms, dto.max_interval_ms).map(ms =>
              <option key={ms} value={ms}>{formatInterval(ms)}</option>)}
          </select>
        </label>
      </div>
      {selected && <div className="settings-note">{selected.hint}</div>}

      {pawnSelected && (
        <>
          <div className="card-head">
            <h2>МОДУЛИ</h2>
            <div className="alerts-switches">
              <Badge
                tone={dto.pawnio_driver ? 'good' : 'bad'}
                title={dto.pawnio_driver ? 'драйвер PawnIO найден' : 'драйвер PawnIO не найден или нет прав администратора'}
              >{dto.pawnio_driver ? 'драйвер PawnIO найден' : 'драйвер PawnIO не найден'}</Badge>
            </div>
          </div>
          {!dto.pawnio_driver && (
            <div className="banner banner-bad">
              Без драйвера PawnIO (pawnio.eu) и прав администратора модули не смогут читать железо.
            </div>
          )}
          <div className="settings-note">
            Модуль можно выключить, если он мешает (например, конфликтует с другой программой).
            «Нет такого железа» значит лишь, что модуль не нашёл своё устройство на этой машине — это нормально.
          </div>
          <div className="module-list">
            {dto.modules.map(m => {
              const label = moduleStatusLabel(m.status);
              const use = !draft.disabled.includes(m.id);
              return (
                <div className="alert-editor-row" key={m.id} title={m.detail}>
                  <label className="chk">
                    <input type="checkbox" checked={use} onChange={e => toggleModule(m.id, e.target.checked)} />
                    {m.title}
                  </label>
                  <Badge tone={label.tone} title={m.detail}>
                    {label.text}{m.status === 'active' && m.sensors > 0 ? ` · ${m.sensors}` : ''}
                  </Badge>
                </div>
              );
            })}
          </div>
        </>
      )}

      {error && <div className="banner banner-bad">{error}</div>}

      <div className="alert-editor-actions">
        <button className="btn" onClick={() => void save()} disabled={saving || reloading}>ОК (применить)</button>
        {dirty && <button className="btn" onClick={() => { setDraft(null); setError(null); }}>Отмена</button>}
      </div>

      <div className="card-head">
        <h2>ДИАГНОСТИКА</h2>
      </div>
      <div className="sysinfo">
        <span className="k">Версия</span><span className="v">{dto.version ?? '—'}</span>
        <span className="k">Права</span><span className="v">{dto.elevated ? 'администратор' : 'пользователь (температуры могут быть недоступны)'}</span>
        <span className="k">Драйвер PawnIO</span><span className="v">{dto.pawnio_driver ? 'найден' : 'не найден'}</span>
        <span className="k">Конфиг</span><span className="v">{dto.config_path || '—'}</span>
      </div>
    </section>
  );
}

/** Значок в шапке, когда режим активен: понятно, почему пропали температуры. */
export function GameModeBadge() {
  const gm = store.gameMode;
  if (!gm?.active) return null;
  return (
    <Badge tone="warn" title={`Игровой режим (${gm.trigger ?? '—'}): источник ${gm.source}`}>
      🎮 игра
    </Badge>
  );
}
