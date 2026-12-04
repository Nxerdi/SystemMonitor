import { TelegramSettings } from './TelegramSettings';
import { useEffect, useRef, useState } from 'react';
import { createPortal } from 'react-dom';
import { store } from '../store';
import '../central.css';

interface Incident { id: number; host: string; ip: string; title: string; metric: string; started_at: number; resolved_at: number | null; value: number | null; threshold: number; resolution?: string | null }
interface Port { name: string; label: string; link: boolean; speed_bps: number; rx_bps: number | null; tx_bps: number | null; rx_percent: number | null; tx_percent: number | null }
interface Settings { cpu_temperature: number; gpu_temperature: number; cpu_load: number; network_load: number; telegram_enabled: boolean; retention_days: number; wan_capacity_bps: number; vpn_host: string; vpn_port: number; vpn_enabled: boolean; duplicate_ip_enabled: boolean; vpn_repeat_seconds: number }
interface Central { enabled: boolean; session_authenticated?: boolean; settings: Settings; active: Incident[]; history: Incident[]; router: { collected_at: number | null; error: string | null; ports: Port[] }; network?: { vpn: { reachable: boolean | null; checked_at: number | null; error: string | null }; lan: { collected_at: number | null; cidr: string; hosts_checked: number; conflicts: { ip: string; macs: string[] }[]; error: string | null } }; telegram: { configured: boolean; delivery: { pending: number; last_delivered: number | null; error: string | null } } }
const time = (n: number | null) => n ? new Date(n * 1000).toLocaleString('ru-RU', { timeZone: 'Asia/Novosibirsk' }) : '—';
const duration = (seconds: number) => seconds < 60 ? `${seconds} с` : seconds < 3600 ? `${Math.floor(seconds / 60)} мин` : `${Math.floor(seconds / 3600)} ч ${Math.floor(seconds % 3600 / 60)} мин`;
const rate = (n: number | null) => n === null ? '—' : `${(n / 1e6).toFixed(1)} Мбит/с`;

export function CentralAlerts({ fallback, onOpenSource }: { fallback?: React.ReactNode; onOpenSource: (id: string) => void }) {
  const [data, setData] = useState<Central | null>(null);
  const [open, setOpen] = useState(false);
  const [page, setPage] = useState('active');
  const [host, setHost] = useState('');
  const [error, setError] = useState('');
  const [draft, setDraft] = useState<Settings | null>(null);
  const [busy, setBusy] = useState(false);
  const [history, setHistory] = useState<Record<string, { time: number; rx: number | null; tx: number | null }[]>>({});
  const modal = useRef<HTMLDivElement>(null);
  const hasData = useRef(false);
  useEffect(() => {
    let alive = true;
    const load = async () => {
      try {
        const r = await fetch('/api/central', { signal: AbortSignal.timeout(8000) });
        if (r.status === 401 && hasData.current) { window.location.assign('/login'); return; }
        if (!r.ok || !(r.headers.get('content-type') ?? '').includes('application/json')) throw new Error('Нет ответа');
        const value = await r.json() as Central;
        if (alive && value.enabled) { hasData.current = true; setData(value); setError(''); }
      } catch { if (alive && hasData.current) setError('Нет связи с центральным монитором. Показаны последние полученные данные.'); }
    };
    void load(); const timer = setInterval(load, 5000);
    return () => { alive = false; clearInterval(timer); };
  }, []);
  useEffect(() => {
    if (!open) return;
    const previous = document.activeElement as HTMLElement | null; modal.current?.focus();
    const key = (e: KeyboardEvent) => {
      if (e.key === 'Escape') { setOpen(false); e.preventDefault(); }
      if (e.key === 'Tab') {
        const elements = [...modal.current!.querySelectorAll<HTMLElement>('button:not(:disabled),select,input:not(:disabled),textarea:not(:disabled),summary,a')].filter(x => x.offsetParent !== null);
        const first = elements[0], last = elements[elements.length - 1];
        if (e.shiftKey && (document.activeElement === first || document.activeElement === modal.current)) { last?.focus(); e.preventDefault(); }
        else if (!e.shiftKey && document.activeElement === last) { first?.focus(); e.preventDefault(); }
      }
    };
    document.addEventListener('keydown', key);
    return () => { document.removeEventListener('keydown', key); previous?.focus(); };
  }, [open]);
  useEffect(() => {
    if (!open || page !== 'network' || !data) return;
    let alive = true;
    const load = async () => {
      for (const port of data.router.ports) {
        try { const r = await fetch(`/api/central/ports/${encodeURIComponent(port.name)}`); if (r.ok) { const points = await r.json(); if (alive) setHistory(h => ({ ...h, [port.name]: points })); } } catch { }
      }
    };
    void load(); const timer = setInterval(load, 30000); return () => { alive = false; clearInterval(timer); };
  }, [open, page, data?.router.ports.length]);
  if (!data) return <>{fallback}</>;
  const rows = (page === 'history' ? data.history : data.active).filter(i => !host || i.ip === host);
  const now = Math.floor(Date.now() / 1000);
  const save = async () => {
    setBusy(true); setError('');
    try {
      const r = await fetch('/api/central/settings', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ ...(draft ?? data.settings), telegram_enabled: undefined }) });
      if (!r.ok) throw new Error((await r.json()).error ?? 'Не удалось сохранить'); setDraft(null);
      const next = await fetch('/api/central'); setData(await next.json());
    } catch (e) { setError(String(e)); } finally { setBusy(false); }
  };
  const exportCsv = async () => {
    const response = await fetch(`/api/central/history?limit=2000&host=${encodeURIComponent(host)}`);
    const all = await response.json() as Incident[];
    const quote = (v: unknown) => '"' + String(v ?? '').replace(/"/g, '""') + '"';
    const csv = '\uFEFF' + [['ID', 'Хост', 'IP', 'Проблема', 'Начало', 'Закрыта', 'Значение', 'Статус'], ...all.map(i => [i.id, i.host, i.ip, i.title, time(i.started_at), time(i.resolved_at), i.value, i.resolution === 'removed' ? 'Снят с мониторинга' : i.resolved_at ? 'Исправлено' : 'Активна'])].map(row => row.map(quote).join(';')).join('\r\n');
    const url = URL.createObjectURL(new Blob([csv], { type: 'text/csv;charset=utf-8' })); const a = document.createElement('a'); a.href = url; a.download = 'system-monitor-alerts.csv'; a.click(); URL.revokeObjectURL(url);
  };
  return <>
    <button className={`btn central-alert-button ${data.active.length ? 'central-active' : ''}`} data-no-drag onClick={() => setOpen(true)}>Алерты{data.active.length ? ` · ${data.active.length}` : ''}</button>
    {open && createPortal(<div className="modal-overlay central-overlay" onMouseDown={e => { if (e.target === e.currentTarget) setOpen(false); }}>
      <div className="modal central-modal" role="dialog" aria-modal="true" aria-labelledby="central-title" tabIndex={-1} ref={modal}>
        <header><div><small>ЦЕНТРАЛЬНЫЙ МОНИТОРИНГ · 24/7</small><h2 id="central-title">Проблемы и уведомления</h2></div><button className="icon-btn" aria-label="Закрыть алерты" onClick={() => setOpen(false)}>✕</button></header>
        <nav aria-label="Разделы мониторинга">{[['active', `Активные · ${data.active.length}`], ['history', 'История'], ['network', 'Порты роутера'], ['connectivity', 'VPN и IP'], ['settings', 'Настройки']].map(([id, title]) => <button className={`btn ${page === id ? 'btn-active' : ''}`} key={id} onClick={() => { setPage(id); setDraft(null); }}>{title}</button>)}</nav>
        <div className="central-body">
          {error && <div role="alert" className="central-warning">{error}</div>}
          {(page === 'active' || page === 'history') && <>
            <div className="central-toolbar"><label>Компьютер<select value={host} onChange={e => setHost(e.target.value)}><option value="">Все компьютеры</option>{[...new Map(data.history.map(i => [i.ip, i.host])).entries()].map(([ip, name]) => <option value={ip} key={ip}>{name} · {ip}</option>)}</select></label>
              <button className="btn" onClick={() => void exportCsv()}>Экспорт CSV</button><span>История: {data.settings.retention_days} дней</span></div>
            {rows.length === 0 ? <div className="central-empty">{page === 'active' ? 'Активных проблем нет' : 'История пока пуста'}<p>Опрос выполняется на сервере, даже когда этот дашборд закрыт.</p></div> : <div className="central-incidents">{rows.map(i => {
              const matches = i.resolution === 'removed' || i.metric === 'ip.duplicate' || i.metric === 'vpn.unavailable' ? [] :
                store.tabs.filter(tab => tab.url && URL.canParse(tab.url) && new URL(tab.url).hostname === i.ip);
              const source = matches.length === 1 ? matches[0] : undefined;
              return <article key={i.id} className={i.resolution === 'removed' ? 'retired' : i.resolved_at ? 'resolved' : 'unresolved'}>
              <div className="central-incident-top"><strong>{i.resolution === 'removed' ? 'Снят с мониторинга' : i.resolved_at ? '✓ Исправлено' : '● Проблема'} · #{i.id}</strong><span>{duration((i.resolved_at ?? now) - i.started_at)}</span></div>
              <h3>{i.resolution === 'removed' ? `Мониторинг сервера ${i.ip} остановлен` : i.metric === 'unavailable' ? `Сервер ${i.ip} ${i.resolved_at ? 'снова в сети' : 'недоступен'}` : i.metric === 'vpn.unavailable' && i.resolved_at ? `Связь с VPN ${i.host} восстановлена` : i.metric === 'ip.duplicate' && i.resolved_at ? `Дублирование IP ${i.ip} устранено` : i.title}</h3>
              <p>{i.host} · {i.ip}</p><div className="central-details"><span>Начало: {time(i.started_at)}</span><span>{i.resolution === 'removed' ? 'Снято с мониторинга' : 'Исправлено'}: {time(i.resolved_at)}</span>{/^(cpu|gpu|net\.)/.test(i.metric) && <span>Значение: {i.value ?? '—'} · порог {i.threshold}</span>}</div>
              {source && <button className="btn central-open-source" onClick={() => {
                if (source.id === 'infra-router' && i.metric.startsWith('net.')) setPage('network');
                else { setOpen(false); onOpenSource(source.id); }
              }}>{source.id === 'infra-router' && i.metric.startsWith('net.') ? 'Показать порты роутера' : 'Открыть источник'}</button>}
            </article>; })}</div>}
            <p className="central-muted">Исчезновение датчика не закрывает проблему. Температура CPU внутри ВМ может быть недоступна.</p>
          </>}
          {page === 'connectivity' && <div className="central-connectivity">
            <article><h3>Связь с VPN</h3><p>{data.settings.vpn_host}:{data.settings.vpn_port}</p>
              <strong className={data.network?.vpn.reachable ? 'central-ok' : 'central-muted'}>{!data.settings.vpn_enabled ? 'Проверка выключена' : data.network?.vpn.reachable === true ? 'Соединение доступно' : data.network?.vpn.reachable === false ? 'Нет связи с VPN' : 'Ожидается проверка'}</strong>
              <p>Последняя проверка: {time(data.network?.vpn.checked_at ?? null)}</p>
              {data.settings.vpn_enabled && data.network?.vpn.error && <div className="central-warning">{data.network.vpn.error}</div>}
              <p className="central-muted">TCP-подключение каждые 15 секунд. Проблема подтверждается 30 секунд, восстановление — 10 секунд. Пока VPN недоступен, бот напоминает каждые 5 минут. Эта проверка подтверждает доступность сервера; прохождение трафика через VPN проверяется отдельно.</p>
            </article>
            <article><h3>Дублирование IP</h3><p>Локальная сеть: {data.network?.lan.cidr ?? '192.168.2.0/24'}</p>
              <strong className={!data.network?.lan.error && !data.network?.lan.conflicts.length ? 'central-ok' : 'central-muted'}>{!data.settings.duplicate_ip_enabled ? 'Проверка выключена' : data.network?.lan.error ? 'Нет данных опроса' : data.network?.lan.conflicts.length ? `Конфликтов: ${data.network.lan.conflicts.length}` : 'Дублирующихся ответов не обнаружено'}</strong>
              <p>Ответивших IP: {data.network?.lan.hosts_checked ?? 0} · последний опрос: {time(data.network?.lan.collected_at ?? null)}</p>
              {data.settings.duplicate_ip_enabled && data.network?.lan.error && <div className="central-warning">{data.network.lan.error}</div>}
              {data.network?.lan.conflicts.map(c => <div className="central-warning" key={c.ip}><strong>{c.ip}</strong><p>Отвечающие устройства: {c.macs.join(' · ')}</p></div>)}
              <p className="central-muted">ARP-опрос каждые 30 секунд. Конфликт — разные MAC, отвечающие за один IP в одном опросе. Повторные ответы одного MAC и его смена между опросами не считаются дублированием. Молчащие устройства и другие подсети таким способом не проверяются.</p>
            </article>
          </div>}
          {page === 'network' && <>
            <p className="central-muted">Физические порты OpenWrt · RX и TX отдельно · WAN: провайдер 1 Гбит/с · обновление каждые 5 секунд</p>
            {data.router.error && <div className="central-warning">{data.router.error} Последний ответ: {time(data.router.collected_at)}</div>}
            <div className="central-port-grid">{data.router.ports.map(port => <article key={port.name}>
              <div className="central-incident-top"><h3>{port.label} <small>{port.name}</small></h3><span>{data.router.error ? 'Нет данных' : port.link ? `${port.speed_bps / 1e6} Мбит/с` : 'Линк отключён'}</span></div>
              {([['RX · приём', port.rx_bps, port.rx_percent], ['TX · передача', port.tx_bps, port.tx_percent]] as const).map(([name, speed, percent]) => <div className="central-direction" key={name}><div><span>{name}</span><strong>{rate(speed)} · {percent === null ? '—' : percent.toFixed(1) + '%'}</strong></div><progress max="100" value={percent ?? 0} /></div>)}
              <PortGraph points={history[port.name] ?? []} />
            </article>)}</div>
            <p className="central-muted">График: последние 2 часа. Счётчики — аппаратная статистика DSA. Отключённый линк и первая выборка после перезапуска не считаются нулевой нагрузкой.</p>
          </>}
          {page === 'settings' && <>
            <h3>Пороговые значения</h3><div className="central-settings">{[['cpu_temperature', 'Температура CPU, °C'], ['gpu_temperature', 'Температура GPU, °C'], ['cpu_load', 'Загрузка CPU, %'], ['network_load', 'Нагрузка линка, %']].map(([key, label]) => <label key={key}>{label}<input type="number" min={key.endsWith('temperature') ? 30 : 1} max={key.endsWith('temperature') ? 110 : 100} value={(draft ?? data.settings)[key as keyof Settings] as number} onChange={e => setDraft({ ...(draft ?? data.settings), [key]: Number(e.target.value) })} /></label>)}</div>
            <h3>Проверки сети</h3>
            <label className="central-check"><input type="checkbox" checked={(draft ?? data.settings).vpn_enabled} onChange={e => setDraft({ ...(draft ?? data.settings), vpn_enabled: e.target.checked })} /> Проверять связь с VPN и повторять алерт каждые 5 минут</label>
            <div className="central-settings"><label>VPN-сервер<input type="text" value={(draft ?? data.settings).vpn_host} onChange={e => setDraft({ ...(draft ?? data.settings), vpn_host: e.target.value })} /></label><label>TCP-порт<input type="number" min="1" max="65535" value={(draft ?? data.settings).vpn_port} onChange={e => setDraft({ ...(draft ?? data.settings), vpn_port: Number(e.target.value) })} /></label></div>
            <label className="central-check"><input type="checkbox" checked={(draft ?? data.settings).duplicate_ip_enabled} onChange={e => setDraft({ ...(draft ?? data.settings), duplicate_ip_enabled: e.target.checked })} /> Обнаруживать дублирование IP в локальной сети</label>
            <TelegramSettings />
            <p>В очереди: {data.telegram.delivery.pending} · последняя доставка: {time(data.telegram.delivery.last_delivered)}</p>
            {data.telegram.delivery.error && <div className="central-warning">{data.telegram.delivery.error}</div>}
            <p className="central-muted">Недоступность: 30 с; возврат: 10 с. Температура: 10 с; CPU: 60 с; сеть: 30 с. Исправление метрик подтверждается 30 с с гистерезисом. Уведомление отправляется при открытии и исправлении одной проблемы.</p>
            <button className="btn btn-active" disabled={busy} onClick={() => void save()}>ОК (применить)</button>
            {data.session_authenticated && <form method="post" action="/auth/logout" className="central-logout"><button className="btn" type="submit">Выйти из панели</button></form>}
          </>}
        </div>
      </div>
    </div>, document.body)}
  </>;
}

function PortGraph({ points }: { points: { time: number; rx: number | null; tx: number | null }[] }) {
  const max = Math.max(1e6, ...points.map(p => Math.max(p.rx ?? 0, p.tx ?? 0)));
  const line = (key: 'rx' | 'tx') => {
    let previous = 0;
    return points.map(p => {
      if (p[key] === null) { previous = 0; return ''; }
      const command = previous && p.time - previous <= 60 ? 'L' : 'M'; previous = p.time;
      return `${command}${(p.time - (points[0]?.time ?? p.time)) / Math.max(1, (points[points.length - 1]?.time ?? p.time) - (points[0]?.time ?? p.time)) * 400},${90 - p[key]! / max * 80}`;
    }).join(' ');
  };
  return <svg className="central-port-graph" viewBox="0 0 400 100" role="img" aria-label="История приёма и передачи порта"><line x1="0" x2="400" y1="90" y2="90" /><path d={line('rx')} className="rx" fill="none" /><path d={line('tx')} className="tx" fill="none" /><text x="4" y="12">RX / TX · {(max / 1e6).toFixed(0)} Мбит/с</text></svg>;
}
