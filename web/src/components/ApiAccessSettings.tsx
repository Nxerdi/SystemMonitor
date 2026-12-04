import { useState } from 'react';

export function ApiAccessSettings() {
  const [key, setKey] = useState('');
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const [kind, setKind] = useState('чтения');
  const reveal = async (control = false) => {
    setBusy(true); setError('');
    try {
      const response = await fetch(`/api/central/api-access/${control ? 'control' : 'read'}-key`, { method: 'POST' });
      if (!response.ok) throw new Error('Не удалось получить API-ключ');
      setKey((await response.json()).key);
      setKind(control ? 'управления' : 'чтения');
    } catch (error) { setError(String(error)); } finally { setBusy(false); }
  };
  return <div className="telegram-settings"><h3>API приложения</h3>
    <p>API v1: <code>{location.origin}/api/v1</code>. Доступ к сводке, компьютерам, датчикам, проблемам, сети, майнингу и Proxmox по заголовку <code>Authorization: Bearer &lt;ключ&gt;</code>. Этот ключ разрешает только чтение.</p>
    <p>Спецификация: <code>/api/v1/openapi.json</code> (нужен ключ). Бот использует отдельный служебный ключ; данные и уведомления получает через API.</p>
    {error && <p role="alert">{error}</p>}
    <p>CLI <code>smctl</code> использует отдельный ключ управления для настроек, GPU и Proxmox. Telegram этот ключ не получает.</p>
    {key ? <label className="telegram-template">API-ключ {kind}<input aria-label={`API-ключ ${kind}`} readOnly value={key} onFocus={e => e.target.select()} /><button className="btn" onClick={() => setKey('')}>Скрыть ключ</button></label> :
      <div className="central-toolbar"><button className="btn" disabled={busy} onClick={() => void reveal()}>Показать API-ключ чтения</button><button className="btn" disabled={busy} onClick={() => void reveal(true)}>Показать API-ключ управления</button></div>}
  </div>;
}
