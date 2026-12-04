import { useEffect, useState } from 'react';
import { ApiAccessSettings } from './ApiAccessSettings';

interface TelegramConfig {
  enabled: boolean; configured: boolean; chat_id: number;
  problem_template: string; recovery_template: string; reminder_template: string;
}

export function TelegramSettings() {
  const [saved, setSaved] = useState<TelegramConfig | null>(null);
  const [draft, setDraft] = useState<TelegramConfig | null>(null);
  const [token, setToken] = useState('');
  const [chat, setChat] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');
  useEffect(() => {
    const controller = new AbortController();
    void fetch('/api/central/telegram', { signal: controller.signal }).then(async r => {
      if (r.status === 404) return;
      if (!r.ok) throw new Error('Не удалось загрузить настройки Telegram');
      const config: TelegramConfig = await r.json();
      setSaved(config); setDraft(config); setChat(String(config.chat_id));
    }).catch(e => { if (!controller.signal.aborted) setError(String(e)); });
    return () => controller.abort();
  }, []);
  const save = async () => {
    if (!draft) return;
    const chatId = Number(chat);
    if (!/^-?\d+$/.test(chat) || !Number.isSafeInteger(chatId) || chatId === 0) { setError('Укажите числовой Chat ID получателя'); return; }
    setBusy(true); setError(''); setNotice('');
    try {
      const r = await fetch('/api/central/telegram', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ ...draft, chat_id: chatId, token: token || undefined }) });
      const result = await r.json(); if (!r.ok) throw new Error(result.error ?? 'Не удалось сохранить Telegram');
      setSaved(result); setDraft(result); setToken(''); setChat(String(result.chat_id)); setNotice('Настройки Telegram сохранены');
    } catch (e) { setError(String(e)); } finally { setBusy(false); }
  };
  if (!draft) return error ? <p role="alert">{error}</p> : null;
  const example: Record<string, string> = { message: '❗ Проблема: Температура GPU выше 80 °C\nХост: Сервер (192.168.2.8)\nЗначение: 83 °C\nID проблемы: 42', host: 'Сервер', ip: '192.168.2.8', title: 'Температура GPU выше 80 °C', id: '42', status: 'Проблема' };
  return <div className="telegram-settings">
    <h3>Telegram-бот</h3>
    <p>{saved?.configured ? 'Сохранённый токен подключён' : 'Токен пока не задан'}. Настройки действуют на центральном сервере для всех алертов.</p>
    {error && <div role="alert" className="central-warning">{error}</div>}
    {notice && <p role="status">{notice}</p>}
    <label className="central-check"><input type="checkbox" checked={draft.enabled} disabled={busy} onChange={e => setDraft({ ...draft, enabled: e.target.checked })} /> Отправлять уведомления в Telegram</label>
    <div className="central-settings">
      <label>Токен бота<input type="password" autoComplete="new-password" value={token} disabled={busy} placeholder={saved?.configured ? 'Оставьте пустым, чтобы сохранить токен' : 'Токен от BotFather'} onChange={e => setToken(e.target.value)} /></label>
      <label>Chat ID получателя<input type="text" inputMode="numeric" value={chat} disabled={busy} onChange={e => setChat(e.target.value)} /></label>
    </div>
    <p>Подстановки: <code>{'{message}, {host}, {ip}, {title}, {id}, {status}'}</code>. <code>{'{message}'}</code> сохраняет полный стандартный текст с временем, значением и длительностью. Сообщения отправляются обычным текстом.</p>
    {([['problem_template', 'Проблема'], ['recovery_template', 'Восстановление'], ['reminder_template', 'Напоминание']] as const).map(([key, label]) => <label className="telegram-template" key={key}>{label}<textarea rows={4} maxLength={2000} value={draft[key]} disabled={busy} onChange={e => setDraft({ ...draft, [key]: e.target.value })} /></label>)}
    <details><summary>Предпросмотр проблемы</summary><pre className="telegram-preview">{draft.problem_template.replace(/\{(message|host|ip|title|id|status)\}/g, (_, key: string) => example[key])}</pre></details>
    <div className="central-toolbar"><button className="btn btn-active" disabled={busy} onClick={() => void save()}>ОК (применить)</button></div>
    <ApiAccessSettings />
  </div>;
}
