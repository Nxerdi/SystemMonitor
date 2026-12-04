import { useEffect, useRef, useState } from 'react';
import { createPortal } from 'react-dom';
import { RemoteModal } from './RemoteModal';

export type InfrastructureKind = 'proxmox' | 'openwrt';
interface Connections {
  proxmox: { address: string | null; configured: boolean; can_manage: boolean };
  openwrt: { address: string; wan_mbps: number; public_key: string | null };
}

export function AddSourceModal({ initial, onClose }: { initial?: InfrastructureKind; onClose: () => void }) {
  const [kind, setKind] = useState<InfrastructureKind | 'computer' | null>(initial ?? null);
  const [connections, setConnections] = useState<Connections | null>(null);
  const [loaded, setLoaded] = useState(false);
  const title = useRef<HTMLHeadingElement>(null);
  useEffect(() => {
    const controller = new AbortController();
    void fetch('/api/central/integrations', { signal: controller.signal }).then(async response => {
      if (response.ok && response.headers.get('content-type')?.includes('application/json'))
        setConnections(await response.json());
    }).catch(() => {}).finally(() => { if (!controller.signal.aborted) setLoaded(true); });
    return () => controller.abort();
  }, []);
  useEffect(() => { if (kind !== 'computer') title.current?.focus(); }, [kind]);
  if (kind === 'computer') return <RemoteModal mode="add" onClose={onClose} onBack={() => setKind(null)} />;
  return createPortal(<div className="modal-overlay" onMouseDown={e => { if (e.target === e.currentTarget) onClose(); }}>
    <div className="modal source-dialog" role="dialog" aria-modal="true" aria-labelledby="source-title"
      onKeyDown={e => {
        if (e.key === 'Escape') onClose();
        if (e.key !== 'Tab') return;
        const items = [...e.currentTarget.querySelectorAll<HTMLElement>('button:not(:disabled),input:not(:disabled),summary,textarea:not(:disabled),a[href]')].filter(el => el.offsetParent !== null);
        if (e.shiftKey && (document.activeElement === items[0] || document.activeElement === title.current)) { e.preventDefault(); items[items.length - 1]?.focus(); }
        else if (!e.shiftKey && document.activeElement === items[items.length - 1]) { e.preventDefault(); items[0]?.focus(); }
      }}>
      <div className="source-dialog-head">
        <h2 id="source-title" ref={title} tabIndex={-1}>{kind === 'proxmox' ? 'Подключение Proxmox' : kind === 'openwrt' ? 'Подключение OpenWrt' : 'Добавить источник'}</h2>
        <button className="icon-btn" aria-label="Закрыть" onClick={onClose}>×</button>
      </div>
      {!kind && <div className="source-options">
        <button className="btn" onClick={() => setKind('computer')}><strong>Компьютер</strong><span>SM-server или LibreHardwareMonitor. Поиск в сети и ручной ввод.</span></button>
        <button className="btn" disabled={!connections} onClick={() => setKind('proxmox')}><strong>Proxmox</strong><span>Узел, виртуальные машины, хранилища и SMART через API.</span></button>
        <button className="btn" disabled={!connections} onClick={() => setKind('openwrt')}><strong>OpenWrt</strong><span>Нагрузка WAN и физических LAN-портов через SSH.</span></button>
        {!loaded && <p role="status">Загрузка списка интеграций…</p>}
        {loaded && !connections && <p>Подключение Proxmox и OpenWrt доступно в центральной панели.</p>}
      </div>}
      {kind && connections && <IntegrationForm key={kind} kind={kind} connections={connections} onClose={onClose} back={initial ? undefined : () => setKind(null)} />}
      {kind && !connections && <p role="status">{loaded ? 'Не удалось получить настройки интеграций.' : 'Загружаем настройки…'}</p>}
    </div>
  </div>, document.body);
}

function IntegrationForm({ kind, connections, onClose, back }: {
  kind: InfrastructureKind; connections: Connections; onClose: () => void; back?: () => void;
}) {
  const pve = kind === 'proxmox';
  const connected = pve && connections.proxmox.configured;
  const [address, setAddress] = useState(pve ? connections.proxmox.address ?? '' : connections.openwrt.address);
  const [wan, setWan] = useState(String(connections.openwrt.wan_mbps));
  const [readToken, setReadToken] = useState('');
  const [controlToken, setControlToken] = useState('');
  const [trust, setTrust] = useState('');
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState<{ error: boolean; text: string } | null>(null);
  const [saved, setSaved] = useState(false);
  const wanMbps = Number(wan);
  const valid = !!address.trim() && (pve ? connected || !!readToken.trim() : Number.isInteger(wanMbps) && wanMbps >= 1 && wanMbps <= 100000);
  const run = async () => {
    setBusy(true); setMessage(null);
    try {
      const body = pve ? { address, read_token: readToken, control_token: controlToken, fingerprint: trust, save: true }
        : { address, wan_mbps: wanMbps, host_key: trust, save: true };
      const response = await fetch('/api/central/integrations/' + kind, {
        method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body),
      });
      const result = await response.json().catch(() => null);
      if (!result) throw new Error('Панель не ответила. Повтори попытку.');
      if (!response.ok) throw new Error(result.error || 'Сервер отклонил настройки.');
      setMessage({ error: false, text: result.message });
      setSaved(true);
    } catch (error) {
      setMessage({ error: true, text: error instanceof Error ? error.message : 'Не удалось выполнить запрос.' });
    } finally { setBusy(false); }
  };
  return <form onSubmit={e => { e.preventDefault(); if (valid && !busy && !saved) void run(); }}>
    <fieldset disabled={busy || saved} className="source-fields" onChange={() => setMessage(null)}>
      <label className="field"><span>{pve ? 'Адрес API Proxmox' : 'IP-адрес OpenWrt'}</span>
        <input required value={address} readOnly={connected} placeholder={pve ? 'https://192.168.2.100:8006' : '192.168.2.1'} onChange={e => setAddress(e.target.value)} />
      </label>
      {pve ? <>
        <label className="field"><span>Токен чтения</span><input type="password" autoComplete="off" value={readToken}
          placeholder={connected ? 'Оставь пустым, чтобы сохранить текущий' : 'monitor@pve!read=…'} onChange={e => setReadToken(e.target.value)} /></label>
        <details className="source-help">
          <summary>TLS и управление</summary>
          <label className="field"><span>Отпечаток SHA-256 сертификата</span><input value={trust} onChange={e => setTrust(e.target.value)} /></label>
          <p>Для самоподписанного сертификата укажи отпечаток, проверенный на узле Proxmox. Пустое поле сохраняет текущий отпечаток или использует доверенный сертификат.</p>
          <label className="field"><span>Отдельный токен управления (необязательно)</span><input type="password" autoComplete="off" value={controlToken}
            placeholder={connections.proxmox.can_manage ? 'Уже сохранён' : ''} onChange={e => setControlToken(e.target.value)} /></label>
          <p>Проверка связи использует токен чтения. Для управления задай отдельный токен с правом VM.PowerMgmt на нужных гостях.</p>
        </details>
      </> : <>
        <label className="field"><span>Скорость WAN по тарифу, Мбит/с</span><input type="number" min="1" max="100000" step="1" required value={wan} onChange={e => setWan(e.target.value)} /></label>
        <details className="source-help" open={address.trim() !== connections.openwrt.address || undefined}>
          <summary>Подготовка нового роутера и SSH</summary>
          <p><a href="/api/central/integrations/openwrt/script" download>Скачать скрипт для четырёх портов</a>. Установи его как исполняемый файл /usr/libexec/sm-port-stats и добавь строку ключа панели в Dropbear.</p>
          {connections.openwrt.public_key && <label className="field"><span>Публичный ключ панели с ограничениями</span>
            <textarea rows={3} readOnly value={'command="/usr/libexec/sm-port-stats",no-port-forwarding,no-agent-forwarding,no-X11-forwarding,no-pty ' + connections.openwrt.public_key} /></label>}
          {!connections.openwrt.public_key && <p>На центральном сервере нужен выделенный ключ SSH для OpenWrt. После его установки здесь появится публичная часть.</p>}
          <label className="field"><span>Публичный SSH-ключ хоста OpenWrt</span><input value={trust} placeholder="ssh-ed25519 AAAA…" onChange={e => setTrust(e.target.value)} /></label>
          <p>Для текущего адреса можно использовать сохранённый ключ хоста. Для нового адреса скопируй ключ хоста с самого роутера.</p>
        </details>
      </>}
    </fieldset>
    {message && <p role={message.error ? 'alert' : 'status'} className={message.error ? 'central-warning' : 'source-success'}>{message.text}</p>}
    {busy && <p role="status">Проверяем подключение…</p>}
    <div className="source-dialog-actions">
      {back && !saved && <button type="button" className="btn" onClick={back} disabled={busy}>Назад</button>}
      {saved ? <button type="button" className="btn btn-active" onClick={onClose}>Готово</button> : <>
        <button type="submit" className="btn btn-active" disabled={!valid || busy}>ОК (применить)</button>
      </>}
    </div>
  </form>;
}
