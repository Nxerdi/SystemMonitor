import { useCallback, useEffect, useRef, useState } from 'react';
import { createPortal } from 'react-dom';
import '../gpuControl.css';
import { GpuVfEditor } from './GpuVfEditor';
import { store } from '../store';
import { applyAndConfirm, tuningChanges, tuningDraft, tuningProblem, type TuningRange, type TuningSettings, type TuningView } from '../gpuControl';

export function GpuControl({ onClose, initialTab = store.activeTab }: { onClose: () => void; initialTab?: string }) {
  const [tab, setTab] = useState(() => store.tabs.find(tab => tab.id === initialTab)?.kind === 'infrastructure' ? 'local' : initialTab);
  const [gpuId, setGpuId] = useState('');
  const [view, setView] = useState<TuningView | null>(null);
  const [draft, setDraft] = useState<TuningSettings | null>(null);
  const [profile, setProfile] = useState('');
  const [profileName, setProfileName] = useState('');
  const [key, setKey] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');
  const [now, setNow] = useState(Date.now());
  const [connected, setConnected] = useState(false);
  const panel = useRef<HTMLDivElement>(null);
  const working = useRef(false);
  const sequence = useRef(0);
  const generation = useRef(0);
  const mounted = useRef(true);
  const host = store.tabs.find(t => t.id === tab);
  const device = view?.devices.find(d => d.id === gpuId);
  const profiles = view?.profiles.filter(p => p.gpu_id === gpuId) ?? [];
  const active = view?.active[gpuId];
  const baseline = device ? tuningDraft(device, active) : null;
  const changes = draft && baseline ? tuningChanges(baseline, draft) : [];
  const problem = draft && device ? tuningProblem(device, draft) : null;
  const trial = !!view?.trial_id;
  const remaining = view?.trial_expires ? Math.max(0, Math.ceil((Date.parse(view.trial_expires) - now) / 1000)) : 0;

  useEffect(() => {
    mounted.current = true;
    const previous = document.activeElement as HTMLElement | null;
    const timer = setInterval(() => setNow(Date.now()), 500);
    panel.current?.focus();
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape' && !e.defaultPrevented) { e.preventDefault(); onClose(); }
      if (e.key !== 'Tab') return;
      const items = [...panel.current!.querySelectorAll<HTMLElement>('button:not(:disabled), input:not(:disabled), select:not(:disabled), textarea, [tabindex="0"]')].filter(el => el.offsetParent !== null);
      const first = items[0], last = items[items.length - 1];
      if (e.shiftKey && (document.activeElement === first || document.activeElement === panel.current)) { e.preventDefault(); last?.focus(); }
      else if (!e.shiftKey && document.activeElement === last) { e.preventDefault(); first?.focus(); }
    };
    document.addEventListener('keydown', onKey);
    return () => { mounted.current = false; clearInterval(timer); document.removeEventListener('keydown', onKey); previous?.focus(); };
  }, [onClose]);

  const request = useCallback(async (command: Record<string, unknown>, pairKey?: string, polling = false) => {
    if (working.current && polling) return;
    const seq = ++sequence.current;
    working.current = true;
    if (!polling) { setBusy(true); setError(''); }
    const gen = generation.current;
    try {
      const send = async (nextCommand: Record<string, unknown>) => {
        const response = await fetch(pairKey === undefined ? '/api/gpu-control' : '/api/gpu-control/pair', {
          method: 'POST', headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify(pairKey === undefined ? { tab, command: nextCommand } : { tab, key: pairKey }), signal: AbortSignal.timeout(20000)
        });
        if (!response.ok) throw new Error(`Запрос не выполнен (${response.status}).`);
        return await response.json() as TuningView;
      };
      const result = await applyAndConfirm(command, send);
      if (!Array.isArray(result.devices) || !Array.isArray(result.profiles)) throw new Error('Неподдерживаемый ответ сервера.');
      if (!mounted.current || gen !== generation.current || seq !== sequence.current) return;
      if (!result.ok) {
        setError(result.error ?? 'Операция не выполнена.');
        // A transport error must not erase an in-progress local draft or pretend a trial disappeared.
        if (result.devices.length > 0) setView(result);
        else setConnected(false);
      } else {
        setConnected(true); setView(result); setError('');
        if (pairKey !== undefined) { setKey(''); setNotice('Управление подключено. Ключ сохранён для этого компьютера.'); }
        if (!polling && command.operation !== 'state') setNotice(result.message);
      }
    } catch (e) { if (mounted.current && gen === generation.current && seq === sequence.current) setError(e instanceof Error ? e.message : String(e)); }
    finally { if (seq === sequence.current) working.current = false; if (mounted.current && gen === generation.current && seq === sequence.current) setBusy(false); }
  }, [tab]);

  useEffect(() => {
    generation.current++; working.current = false; setView(null); setDraft(null); setGpuId(''); setProfile(''); setError(''); setNotice(''); setConnected(false); setBusy(false);
    const load = () => void request({ operation: 'state' }, undefined, true);
    load(); const timer = setInterval(load, 2000);
    return () => clearInterval(timer);
  }, [request]);
  useEffect(() => { if (view?.devices.length && !view.devices.some(d => d.id === gpuId)) setGpuId(view.devices[0].id); }, [view, gpuId]);
  useEffect(() => {
    if (device && !draft) setDraft(tuningDraft(device, view?.active[gpuId]));
  }, [device, draft, view, gpuId]);
  useEffect(() => {
    if (view?.trial_id) panel.current?.querySelector('.gpu-control-body')?.scrollTo({ top: 0, behavior: 'smooth' });
  }, [view?.trial_id]);

  const change = (patch: Partial<TuningSettings>) => setDraft(old => old ? { ...old, ...patch } : old);
  const action = (operation: string, extra: Record<string, unknown> = {}) => void request({ operation, gpu_id: gpuId, ...extra });
  const metric = (value: number | null | undefined, unit: string, digits = 0) => value == null ? '—' : `${value.toFixed(digits)} ${unit}`;
  const blocked = busy || trial || !connected || !view?.elevated || !!view?.conflict || !!problem;
  const selectGpu = (id: string) => { setGpuId(id); setDraft(null); setProfile(''); setNotice(''); };
  const trialDevice = view?.devices.find(d => d.id === view.trial_gpu_id);

  return createPortal(<div className="modal-overlay gpu-control-overlay" onMouseDown={e => { if (e.target === e.currentTarget) onClose(); }}>
    <div className="modal gpu-control" role="dialog" aria-modal="true" aria-labelledby="gpu-control-title" tabIndex={-1} ref={panel}>
      <div className="gpu-titlebar"><div><span className="gpu-eyebrow">SYSTEM MONITOR · АДДОН</span><h2 id="gpu-control-title">Управление GPU</h2></div>
        <button className="icon-btn" aria-label="Закрыть управление GPU" onClick={onClose}>✕</button></div>
      <div className="gpu-control-body">
        <div className="gpu-selectors">
          <label>Компьютер<select aria-label="Компьютер" value={tab} disabled={busy} onChange={e => setTab(e.target.value)}>
            {store.tabs.filter(t => t.kind !== 'infrastructure').map(t => <option key={t.id} value={t.id}>{t.name}{t.kind === 'local' ? ' · этот ПК' : ''}{!t.online ? ' · нет связи' : ''}</option>)}
          </select></label>
          <label>Видеокарта<select aria-label="Видеокарта" value={gpuId} disabled={busy || !view?.devices.length} onChange={e => selectGpu(e.target.value)}>
            {!view?.devices.length && <option value="">{connected ? 'Нет поддерживаемых NVIDIA GPU' : 'Подключение…'}</option>}
            {view?.devices.map(d => <option key={d.id} value={d.id}>{d.name} · {d.id.slice(-8)}</option>)}
          </select></label>
        </div>
        {trial && <div className="gpu-trial" role="status"><div><strong>Проверка настроек · {remaining} с</strong><p>{trialDevice?.name ?? 'GPU'}: без подтверждения вернутся предыдущие значения. Таймер работает и при закрытом окне.</p></div>
          </div>}
        {view?.conflict && <div className="gpu-warning" role="status">{view.conflict} Читать показатели и готовить настройки можно.</div>}
        {connected && !view?.elevated && <div className="gpu-warning">Для изменения настроек нужны права администратора на выбранном компьютере.</div>}
        {error && <div className="gpu-error" role="alert">{error}</div>}
        {notice && !error && <div className="gpu-notice" role="status">{notice}</div>}
        {!connected && tab !== 'local' && <div className="gpu-pair">
          <h3>Подключить удалённое управление</h3><p>На компьютере <strong>{host?.name}</strong> установите SM-server 1.2.0. Включите «Управление GPU» в установщике и скопируйте отдельный ключ сопряжения.</p>
          <details><summary>Как получить ключ вручную</summary><p>В терминале от администратора:</p><code>&amp; 'C:\Program Files\SystemMonitor Server\SystemMonitor.Server.exe' --enable-gpu-control</code><p>Затем перезапустите службу SystemMonitorServer.</p></details>
          <form className="gpu-pair-form" onSubmit={e => { e.preventDefault(); void request({ operation: 'state' }, key.trim()); }}>
            <label>Ключ сопряжения<input type="password" autoComplete="off" value={key} onChange={e => setKey(e.target.value)} placeholder="64 символа из окна сервера" /></label>
            <button className="btn gpu-primary" disabled={busy || !/^[a-f\d]{64}$/i.test(key.trim())}>Подключить</button>
          </form><p className="gpu-muted">Ключ хранится на этом ПК с защитой Windows. Для обычного просмотра датчиков он не нужен.</p>
        </div>}
        {device && draft && <>
          <div className="gpu-telemetry" aria-label="Текущие показатели">
            <div><span>Температура</span><strong className={device.temperature != null && device.temperature >= draft.temperature_limit ? 's-bad' : ''}>{metric(device.temperature, '°C')}</strong></div>
            <div><span>Потребление</span><strong>{metric(device.power, 'Вт', 1)}</strong></div>
            <div><span>Загрузка</span><strong>{metric(device.load, '%')}</strong></div>
            <div><span>Ядро / память</span><strong>{metric(device.core_clock_mhz, '')} / {metric(device.memory_clock_mhz, 'МГц')}</strong></div>
          </div>
          <div className="gpu-profilebar"><label>Профиль<select aria-label="Профиль GPU" value={profile} disabled={busy || trial} onChange={e => {
            setProfile(e.target.value); const p = profiles.find(p => p.id === e.target.value); if (p) { setDraft(tuningDraft(device, p.settings)); setNotice('Профиль загружен в форму. Для применения нажмите «ОК (применить)».'); }
          }}><option value="">Текущие настройки</option>{profiles.map(p => <option key={p.id} value={p.id}>{p.name}</option>)}</select></label>
            <button className="btn" disabled={busy || trial || !profile} onClick={() => action('delete_profile', { profile_id: profile })}>Удалить профиль</button>
          </div>
          <fieldset disabled={busy || trial} className="gpu-settings-grid">
            <section className="gpu-settings-block"><h3>Частоты и потребление</h3><p className="gpu-muted">Диапазоны получены от драйвера этой карты. Значения применятся только после нажатия кнопки.</p>
              <TuningSlider label="Лимит мощности" unit="Вт" value={draft.power_watts} current={device.current.power_watts} range={device.power_range} onChange={v => change({ power_watts: v })} />
              {draft.vf_curve ? <p className="gpu-muted">Общее смещение ядра не меняется: используется редактор V/F ниже.</p> : <TuningSlider label="Смещение ядра" unit="МГц" value={draft.core_offset_mhz} current={device.current.core_offset_mhz} range={device.core_range} onChange={v => change({ core_offset_mhz: v })} />}
              <TuningSlider label="Смещение памяти" unit="МГц" value={draft.memory_offset_mhz} current={device.current.memory_offset_mhz} range={device.memory_range} onChange={v => change({ memory_offset_mhz: v })} />
              <p className="gpu-muted">Смещения задаются в единицах NVIDIA NVML для режимов P0/P2. Они могут отличаться от чисел в других утилитах.</p>
            </section>
            <section className="gpu-settings-block"><h3>Охлаждение</h3>
              {!device.fan_range ? <p className="gpu-muted">Драйвер не предоставляет полный доступ к управлению вентиляторами. Сохраняется текущий режим.</p> : <>
                <div className="gpu-segments" role="group" aria-label="Режим вентилятора">{[['auto', 'Авто'], ['manual', 'Вручную'], ['curve', 'По температуре']].map(([mode, title]) =>
                  <button type="button" key={mode} className={draft.fan_mode === mode ? 'selected' : ''} aria-pressed={draft.fan_mode === mode} onClick={() => change({ fan_mode: mode })}>{title}</button>)}</div>
                {draft.fan_mode === 'auto' && <p className="gpu-muted">Скоростью управляет драйвер NVIDIA. Сейчас: {device.fans.map(f => `${f.percent}%`).join(' / ')}.</p>}
                {draft.fan_mode === 'manual' && <TuningSlider label="Скорость вентиляторов" unit="%" value={draft.fan_percent} current={device.fans[0]?.percent ?? null} range={device.fan_range} onChange={v => change({ fan_percent: v })} />}
                {draft.fan_mode === 'curve' && <div className="gpu-curve"><svg viewBox="0 0 320 130" role="img" aria-label="Кривая скорости вентиляторов по температуре">
                  {[40, 60, 80].map(t => <g key={t}><line x1={(t - 20) * 4} x2={(t - 20) * 4} y1="8" y2="108" /><text x={(t - 20) * 4} y="126">{t}°</text></g>)}
                  <polyline points={draft.fan_curve.map(p => `${(p.temperature - 20) * 4},${108 - p.percent}`).join(' ')} />
                  {draft.fan_curve.map((p, i) => <circle key={i} cx={(p.temperature - 20) * 4} cy={108 - p.percent} r="4" />)}
                </svg><div className="gpu-curve-points">{draft.fan_curve.map((p, i) => <div key={i}><label>Точка {i + 1}, °C<input aria-label={`Температура точки ${i + 1}`} type="number" min="20" max="85" value={p.temperature} onChange={e => change({ fan_curve: draft.fan_curve.map((x, j) => j === i ? { ...x, temperature: Number(e.target.value) } : x) })} /></label>
                  <label>Скорость, %<input aria-label={`Скорость точки ${i + 1}`} type="number" min={device.fan_range!.min} max={device.fan_range!.max} value={p.percent} onChange={e => change({ fan_curve: draft.fan_curve.map((x, j) => j === i ? { ...x, percent: Number(e.target.value) } : x) })} /></label>
                  <button type="button" className="icon-btn" aria-label={`Удалить точку ${i + 1}`} disabled={draft.fan_curve.length <= 2} onClick={() => change({ fan_curve: draft.fan_curve.filter((_, j) => j !== i) })}>×</button></div>)}</div>
                  <button type="button" className="btn btn-sm" disabled={draft.fan_curve.length >= 8 || draft.fan_curve[draft.fan_curve.length - 1].temperature >= 85} onClick={() => change({ fan_curve: [...draft.fan_curve, { temperature: Math.min(85, draft.fan_curve[draft.fan_curve.length - 1].temperature + 5), percent: 100 }] })}>+ Точка</button>
                  <p className="gpu-muted">Кривая работает на выбранном компьютере, даже когда окно управления закрыто.</p>
                </div>}
              </>}
              <TuningSlider label="Порог защиты" unit="°C" value={draft.temperature_limit} current={active?.temperature_limit ?? 79} range={{ min: 50, max: 85 }} onChange={v => change({ temperature_limit: v })} />
              <p className="gpu-muted">При достижении порога или потере датчика аддон вернёт исходные настройки и отключит профиль.</p>
            </section>
          </fieldset>
          <GpuVfEditor key={device.id} device={device} settings={draft} onChange={change} disabled={busy || trial} />
          <div className="gpu-review"><strong>{changes.length ? 'Что изменится' : active ? 'Профиль активен' : 'Готово к проверке'}</strong>
            {changes.length ? <ul>{changes.map(c => <li key={c}>{c}</li>)}</ul> : <p>Можно включить контроль текущих значений и проверить автоматический возврат.</p>}
            {problem && <p className="gpu-warning">{problem}</p>}
          </div>
          <div className="gpu-save"><label>Название профиля<input value={profileName} maxLength={60} placeholder="Например: тихий майнинг" onChange={e => setProfileName(e.target.value)} /></label>
            <button className="btn" disabled={busy || trial || !active || changes.length > 0 || !profileName.trim()} onClick={() => action('save_profile', { name: profileName.trim() })}>Сохранить профиль</button>
          </div>
          <p className="gpu-muted">В драйвере: {trial ? 'пробные настройки' : active ? 'подтверждённые настройки' : 'текущие настройки GPU'}. В форме: {changes.length ? 'черновик' : profile ? 'выбранный профиль' : 'текущие значения'}.</p>
          <details className="gpu-events"><summary>Состояние и журнал</summary><p>{view?.message}</p><ul>{view?.events.map((event, i) => <li key={i}>{event}</li>)}</ul><small>{device.id}</small></details>
          <p className="gpu-footnote">Температурная защита требует работающего {tab === 'local' ? 'System Monitor' : 'SM-server'} и драйвера. Она не заменяет защиту видеокарты и не восстанавливает зависшую ОС.</p>
        </>}
      </div>
      {device && draft && <div className="gpu-bottom-bar">
        {problem && <span role="status">{problem}</span>}
        {trial ? <><span>Проверка · {remaining} с</span><div className="gpu-actions">
          <button className="btn gpu-primary" disabled={busy || remaining === 0 || !!view?.conflict} onClick={() => action('confirm', { trial_id: view?.trial_id })}>ОК (применить)</button>
          <button className="btn" disabled={busy} onClick={() => action('cancel', { trial_id: view?.trial_id })}>Вернуть сейчас</button>
        </div></> : <><span>{changes.length ? `Изменений: ${changes.length}` : active ? 'Защита активна' : 'Настройки не применены'}</span><div className="gpu-actions">
          <button className="btn gpu-primary" disabled={blocked} onClick={() => action('apply', { settings: draft })}>ОК (применить)</button>
          <button className="btn" disabled={busy} onClick={() => { setDraft(tuningDraft(device, active)); setProfile(''); setNotice('Изменения в форме отменены.'); }}>Отменить правки</button>
          <button className="btn" disabled={busy || (!active && !view?.recovery?.includes(gpuId))} onClick={() => action('restore')}>Вернуть исходные</button>
        </div></>}
      </div>}
    </div>
  </div>, document.body);
}

function TuningSlider({ label, unit, value, current, range, onChange }: { label: string; unit: string; value: number | null; current: number | null; range: TuningRange | null; onChange: (v: number) => void }) {
  const id = `gpu-${label.replace(/\s/g, '-')}`;
  return <div className={`gpu-slider ${!range ? 'gpu-unsupported' : ''}`}><div><label htmlFor={id}>{label}</label>
    {range && value !== null ? <span><input id={id} aria-label={label} type="number" min={range.min} max={range.max} step="1" value={value} onChange={e => onChange(Number(e.target.value))} /> {unit}</span> : <span>Не поддерживается</span>}</div>
    {range && value !== null && <><input type="range" aria-label={`${label}, ползунок`} min={range.min} max={range.max} step="1" value={value} onChange={e => onChange(Number(e.target.value))} />
      <div className="gpu-slider-hint"><span>{range.min}…{range.max} {unit}</span><span>Сейчас: {current ?? '—'} {unit}</span></div></>}
  </div>;
}
