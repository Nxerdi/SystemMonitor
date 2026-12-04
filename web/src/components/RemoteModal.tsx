import { useEffect, useRef, useState } from 'react';
import { createPortal } from 'react-dom';
import { store, type RemoteKind, type TabInfo } from '../store';
import type { FoundRemote, ScanResponse } from '../types';
import {
  SCAN_EMPTY_HINT, applyFoundToForm, canScan, canSubmitAdd, defaultPort, foundLabel, foundState, previewUrl, scanPortFrom, scanSummary
} from '../remoteUi';

interface Props {
  mode: 'add' | 'edit';
  tab?: TabInfo;
  onClose: () => void;
  onBack?: () => void;
}

export function RemoteModal({ mode, tab, onClose, onBack }: Props) {
  const initialUrl = mode === 'edit' ? tab?.url ?? '' : '';
  const [name, setName] = useState(mode === 'edit' ? tab?.name ?? '' : '');
  const [ip, setIp] = useState(mode === 'edit' ? hostOf(initialUrl) : '');
  // новые вкладки по умолчанию — SM-server; существующая сохраняет свой тип
  const [kind, setKind] = useState<RemoteKind>(mode === 'edit' ? (tab?.remote_kind ?? 'lhm') : 'sm');
  const [token, setToken] = useState('');
  const [port, setPort] = useState(mode === 'edit' ? portOf(initialUrl, kind) : defaultPort('sm'));
  const [url, setUrl] = useState(initialUrl);
  const [status, setStatus] = useState('');
  const [busy, setBusy] = useState(false);
  const [ok, setOk] = useState<boolean | null>(null);

  // поиск SM-server в сети
  const [scanBusy, setScanBusy] = useState(false);
  const [scan, setScan] = useState<ScanResponse | null>(null);
  const [showAdv, setShowAdv] = useState(false);
  const [range, setRange] = useState('');
  const [addedNow, setAddedNow] = useState<string[]>([]);
  const alive = useRef(true);
  const keyInput = useRef<HTMLInputElement | null>(null);
  const title = useRef<HTMLHeadingElement>(null);

  // окно могли закрыть во время поиска: запоздавший ответ не должен ничего менять
  useEffect(() => {
    alive.current = true;
    title.current?.focus();
    return () => { alive.current = false; };
  }, []);

  const builtUrl = `http://${ip.trim()}:${port.trim() || defaultPort(kind)}`;
  const effectiveUrl = mode === 'edit' ? url.trim() : builtUrl;

  const changeKind = (next: RemoteKind) => {
    // порт подменяем, только пока пользователь не вписал свой
    if (port === defaultPort(kind)) setPort(defaultPort(next));
    setKind(next);
    setOk(null);
    setStatus('');
  };


  const remove = async () => {
    if (!tab || !confirm(`Убрать «${tab.name}» из мониторинга?`)) return;
    setBusy(true);
    const result = await store.removeRemote(tab.id);
    if (result.ok) onClose();
    else { setOk(false); setStatus(result.error ?? 'Не удалось убрать компьютер.'); }
    setBusy(false);
  };

  const submit = async () => {
    setBusy(true);
    if (mode === 'add') {
      const r = await store.addRemote(name.trim(), effectiveUrl, kind, token.trim());
      if (!r.ok) { setOk(false); setStatus('ошибка: ' + r.error); setBusy(false); return; }
    } else if (tab) {
      if (name.trim() && name.trim() !== tab.name) await store.renameRemote(tab.id, name.trim());
      const newToken = kind === 'sm' ? token.trim() : '';
      if (effectiveUrl && effectiveUrl !== tab.url) {
        // адрес и ключ — одним запросом: при переезде на другой сервер сохранённый ключ туда не отправляется
        const r = await store.updateRemoteUrl(tab.id, effectiveUrl, newToken || undefined);
        if (!r.ok) { setOk(false); setStatus('ошибка: ' + r.error); setBusy(false); return; }
      } else if (newToken) {
        const r = await store.updateRemoteToken(tab.id, newToken);
        if (!r.ok) { setOk(false); setStatus('ошибка: ' + r.error); setBusy(false); return; }
      }
    }
    setBusy(false);
    onClose();
  };

  const runScan = async () => {
    setScanBusy(true);
    setScan(null);
    const res = await store.scanRemotes({ port: scanPortFrom(port), range });
    if (!alive.current) return;
    setScan(res);
    setScanBusy(false);
  };

  /** Подставляет найденную машину в форму; если она требует ключ — переводит курсор в поле ключа. */
  const pick = (f: FoundRemote) => {
    const v = applyFoundToForm(f);
    setKind('sm');
    setName(v.name);
    setIp(v.ip);
    setPort(v.port);
    setOk(null);
    setStatus('');
    if (f.auth_required) setTimeout(() => keyInput.current?.focus(), 0);
  };

  /** Машина без ключа добавляется сразу, окно остаётся открытым: так можно добавить несколько машин подряд. */
  const addFound = async (f: FoundRemote) => {
    setBusy(true);
    const r = await store.addRemote(f.machine, f.url, 'sm', '');
    if (!alive.current) return;
    if (r.ok) {
      setAddedNow(list => [...list, f.url]);
      setOk(true);
      setStatus(`добавлено: ${f.machine}`);
    } else {
      setOk(false);
      setStatus('ошибка: ' + r.error);
    }
    setBusy(false);
  };

  // портал в body: модалка живёт внутри шапки, а её backdrop-filter ломает position:fixed
  return createPortal(
    <div className="modal-overlay" onClick={busy ? undefined : onClose}>
      <div className="modal remote-dialog" role="dialog" aria-modal="true" aria-labelledby="remote-title" onClick={e => e.stopPropagation()}
        onKeyDown={e => { if (e.key === 'Escape' && !busy) onClose(); }}
        onChange={() => { setOk(null); setStatus(''); }}>
        <h2 id="remote-title" className="modal-title" ref={title} tabIndex={-1}>{mode === 'add' ? 'Добавить удалённый ПК' : `Настройки: ${tab?.name}`}</h2>

        {mode === 'add' && (
          <label className="field">
            <span>Тип</span>
            <select value={kind} onChange={e => changeKind(e.target.value as RemoteKind)}>
              <option value="sm">SM-server (наш сервер на той машине)</option>
              <option value="lhm">LHM Web Server (стороннее ПО)</option>
            </select>
          </label>
        )}

        {mode === 'add' && kind === 'sm' && (
          <div className="scan-box">
            <div className="scan-head">
              <button className="btn btn-active" disabled={!canScan(kind, mode, scanBusy) || busy} onClick={runScan}>
                {scanBusy ? 'Ищу…' : 'Найти в сети'}
              </button>
              <span className="scan-hint">серверы в вашей локальной сети, порт {scanPortFrom(port)}</span>
              <span className="flex-spacer" />
              <button type="button" className="scan-adv-toggle" onClick={() => setShowAdv(v => !v)}>
                {showAdv ? 'Скрыть' : 'Дополнительно'}
              </button>
            </div>
            {showAdv && (
              <label className="field">
                <span>Диапазон поиска (необязательно)</span>
                <input
                  value={range}
                  onChange={e => setRange(e.target.value)}
                  placeholder="авто, или напр. 192.168.2.0/24"
                  spellCheck={false}
                />
              </label>
            )}
            {scan && (
              <>
                <div className={`scan-summary ${scan.ok ? '' : 'st-bad'}`}>{scanSummary(scan)}</div>
                {scan.ok && scan.found.length === 0 && <div className="scan-empty">{SCAN_EMPTY_HINT}</div>}
                {scan.found.length > 0 && (
                  <ul className="scan-list">
                    {scan.found.map(f => {
                      const state = foundState(f, addedNow);
                      return (
                        <li key={f.url} className={`scan-item${state === 'added' ? ' scan-item-added' : ''}`}>
                          <button
                            type="button"
                            className="scan-item-main"
                            disabled={state === 'added' || busy}
                            title={foundLabel(f)}
                            onClick={() => pick(f)}
                          >
                            <span className="scan-item-name">{f.machine}</span>
                            <span className="scan-item-addr">{f.host}:{f.port}{f.version ? ` · ${f.version}` : ''}</span>
                          </button>
                          {f.auth_required && <span className="scan-badge">нужен ключ</span>}
                          {state === 'added' && <span className="scan-added">уже добавлен</span>}
                          {state === 'key' && <button className="btn" disabled={busy} onClick={() => pick(f)}>Выбрать</button>}
                          {state === 'open' && <button className="btn btn-active" disabled={busy} onClick={() => addFound(f)}>Добавить</button>}
                        </li>
                      );
                    })}
                  </ul>
                )}
              </>
            )}
          </div>
        )}

        <label className="field">
          <span>Имя</span>
          <input value={name} onChange={e => setName(e.target.value)} placeholder={mode === 'add' ? 'например Example-Remote' : ''} spellCheck={false} />
        </label>

        {mode === 'add' ? (
          <div className="field-row">
            <label className="field">
              <span>IP / хост</span>
              <input value={ip} onChange={e => setIp(e.target.value)} placeholder="192.168.1.5" spellCheck={false} />
            </label>
            <label className="field field-port">
              <span>Порт</span>
              <input value={port} onChange={e => setPort(e.target.value)} placeholder={defaultPort(kind)} spellCheck={false} />
            </label>
          </div>
        ) : (
          <label className="field">
            <span>{kind === 'sm' ? 'URL (SM-server)' : 'URL (LHM Web Server)'}</span>
            <input value={url} onChange={e => setUrl(e.target.value)} placeholder={`http://192.168.1.5:${defaultPort(kind)}`} spellCheck={false} />
          </label>
        )}

        {kind === 'sm' && (
          <label className="field">
            <span>{mode === 'add' ? 'Ключ (нужен, только если включён на сервере)' : 'Новый ключ (пусто — не менять)'}</span>
            <input
              ref={keyInput}
              type="password"
              value={token}
              onChange={e => setToken(e.target.value)}
              placeholder={mode === 'add' ? 'обычно не нужен' : ''}
              autoComplete="off"
              spellCheck={false}
            />
          </label>
        )}

        {mode === 'add' && ip.trim() && <div className="modal-url">Адрес подключения <code>{previewUrl(kind, ip, port)}</code></div>}

        {mode === 'edit' && <div><button className="btn remote-remove" disabled={busy} onClick={remove}>Убрать из мониторинга</button></div>}
        {status && <div role={ok === false ? 'alert' : 'status'} className={`modal-status ${ok === true ? 'st-ok' : ok === false ? 'st-bad' : ''}`}>{status}</div>}

        <div className="modal-actions">
          {onBack && addedNow.length === 0 && <button className="btn" disabled={busy} onClick={onBack}>Назад</button>}
          <span className="flex-spacer" />
          <button className="btn" disabled={busy} onClick={onClose}>{addedNow.length > 0 ? 'Закрыть' : 'Отмена'}</button>
          <button className="btn btn-active" disabled={busy || (mode === 'add' && !canSubmitAdd(ip))} onClick={submit}>
            ОК (применить)
          </button>
        </div>
      </div>
    </div>,
    document.body
  );
}

function hostOf(url: string): string {
  try { return new URL(url).hostname; } catch { return ''; }
}

function portOf(url: string, kind: RemoteKind = 'lhm'): string {
  try { return new URL(url).port || defaultPort(kind); } catch { return defaultPort(kind); }
}
