import { useEffect, useState } from 'react';
import { fmtGB, fmtRate } from '../format';
import { sparkPath } from '../shellUi';
import { store } from '../store';

interface Resource {
  id: string; type: 'node' | 'qemu' | 'lxc' | 'storage'; node: string; name: string; status: string;
  vmid: number | null; template: boolean; cpu: number | null; mem: number | null; maxmem: number | null;
  disk: number | null; maxdisk: number | null; uptime: number | null; tab: string | null;
}
interface Survey { configured: boolean; can_manage: boolean; checked_at: number | null; error: string | null; resources: Resource[] }
interface Task { upid: string; starttime: number; type: string; id: string; endtime?: number; status?: string }
type Sample = Record<string, number | null>;
const gb = (bytes: number | null | undefined) => fmtGB(bytes == null ? null : bytes / 1073741824);
const percent = (value: number | null | undefined) => value == null ? '—' : (100 * value).toFixed(1) + '%';

async function request<T>(route: string, signal?: AbortSignal, command?: object): Promise<T> {
  const response = await fetch('/api/proxmox' + route, {
    signal, ...(command ? { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(command) } : {}),
  });
  if (!response.headers.get('content-type')?.includes('application/json')) throw new Error('Proxmox доступен на центральном сервере.');
  const result = await response.json();
  if (!response.ok) throw new Error(result.error ?? 'Нет ответа Proxmox.');
  return result as T;
}

function useProxmox() {
  const [survey, setSurvey] = useState<Survey | null>(null);
  const [error, setError] = useState('');
  useEffect(() => {
    const controller = new AbortController();
    const load = () => void request<Survey>('', controller.signal).then(value => { setSurvey(value); setError(''); })
      .catch(error => { if (!controller.signal.aborted) setError(error.message); });
    load();
    const timer = setInterval(load, 15000);
    return () => { controller.abort(); clearInterval(timer); };
  }, []);
  return { survey, error };
}

export function ProxmoxTile() {
  const { survey, error } = useProxmox();
  const nodes = survey?.resources.filter(resource => resource.type === 'node') ?? [];
  const guests = survey?.resources.filter(resource => ['qemu', 'lxc'].includes(resource.type) && !resource.template) ?? [];
  const storage = survey?.resources.filter(resource => resource.type === 'storage') ?? [];
  const snap = store.snapFor('infra-proxmox');
  const formatUptime = (seconds: number | null) => seconds == null ? '—' : `${Math.floor(seconds / 86400)} д ${Math.floor(seconds / 3600) % 24} ч`;
  return <div className="central-connectivity">
    {error || survey?.error || (!survey?.configured ? 'Ожидается подключение Proxmox' : '')}
    {nodes.map(node => <div key={node.id} className="pve-summary">
      <strong>{node.name} · {node.status === 'online' ? 'В сети' : 'Недоступен'}</strong>
      <p>CPU {percent(node.cpu)} · RAM {gb(node.mem)} / {gb(node.maxmem)}</p>
      <p>Диск узла {gb(node.disk)} / {gb(node.maxdisk)} · Аптайм {formatUptime(node.uptime)}</p>
      <p>ВМ {guests.filter(g => g.node === node.node && g.type === 'qemu' && g.status === 'running').length}/{guests.filter(g => g.node === node.node && g.type === 'qemu').length}
        {' · '}LXC {guests.filter(g => g.node === node.node && g.type === 'lxc' && g.status === 'running').length}/{guests.filter(g => g.node === node.node && g.type === 'lxc').length}</p>
      {storage.filter(row => row.node === node.node).map(row => <p key={row.id}>{row.name} · {gb(row.disk)} / {gb(row.maxdisk)} · {row.status}</p>)}
      {nodes.length === 1 && snap?.network[0] && <p>Сеть ↓ {fmtRate(snap.network[0].download_bytes_sec)} ↑ {fmtRate(snap.network[0].upload_bytes_sec)}</p>}
    </div>)}
  </div>;
}

export function ProxmoxPanel({ onOpenTab }: { onOpenTab: (tab: string) => void }) {
  const { survey, error } = useProxmox();
  const [selected, setSelected] = useState('');
  const [history, setHistory] = useState<Sample[]>([]);
  const [tasks, setTasks] = useState<Task[]>([]);
  const [message, setMessage] = useState('');
  const [busy, setBusy] = useState(false);
  const resource = survey?.resources.find(row => row.id === selected) ?? survey?.resources.find(row => row.type === 'node');
  const id = resource?.id;
  const node = survey?.resources.find(row => row.type === 'node' && row.node === resource?.node)?.id;
  useEffect(() => {
    if (!id || !node || resource?.type === 'storage') return;
    const controller = new AbortController();
    const load = () => {
      const fail = (error: Error) => { if (!controller.signal.aborted) setMessage(error.message); };
      void request<Sample[]>('/history?id=' + encodeURIComponent(id), controller.signal).then(setHistory, fail);
      void request<Task[]>('/tasks?id=' + encodeURIComponent(node), controller.signal).then(setTasks, fail);
    };
    setHistory([]); setTasks([]); load();
    const timer = setInterval(load, 15000);
    return () => { controller.abort(); clearInterval(timer); };
  }, [id, node, resource?.type]);
  const command = async (action: string, label: string) => {
    if (!resource || !confirm(`${label} «${resource.name}» (VMID ${resource.vmid})?`)) return;
    if (action === 'stop' && !confirm('Принудительная остановка равна отключению питания. Подтвердить?')) return;
    setBusy(true); setMessage('');
    try {
      await request<string>('/action', undefined, { id: resource.id, action, force_confirmed: action === 'stop' });
      setMessage('Задача принята Proxmox. Результат появится в списке задач.');
    } catch (error) { setMessage(String(error)); }
    finally { setBusy(false); }
  };
  return <div className="central-connectivity">
    {(error || survey?.error) && <p role="alert">{error || survey?.error}</p>}
    {survey && !survey.configured && <p>API Proxmox ожидает настройки на центральном сервере.</p>}
    {survey?.resources.length ? <>
      <label>Ресурс Proxmox <select value={resource?.id} onChange={e => setSelected(e.target.value)}>
        {survey.resources.map(row => <option key={row.id} value={row.id}>{row.name} · {row.type}{row.vmid ? ' ' + row.vmid : ''} · {row.status}</option>)}
      </select></label>
      {resource && <article>
        <h3>{resource.name} · {resource.status}</h3>
        {resource.type !== 'storage' && <p>CPU {percent(resource.cpu)} · RAM {gb(resource.mem)} / {gb(resource.maxmem)} · Время работы {resource.uptime == null ? '—' : Math.floor(resource.uptime / 60) + ' мин'}</p>}
        {resource.disk != null && <p>Диск {gb(resource.disk)} / {gb(resource.maxdisk)}</p>}
        {resource.type === 'node' && store.tabs.some(tab => tab.id === 'infra-proxmox') && <button className="btn" onClick={() => onOpenTab('infra-proxmox')}>Датчики узла и SMART</button>}
        {resource.tab && store.tabs.some(tab => tab.id === resource.tab) && <button className="btn" onClick={() => onOpenTab(resource.tab!)}>Датчики SM-server</button>}
        {resource.vmid && !resource.template && survey.can_manage && !survey.error &&
          <div className="gpu-actions">{(resource.status === 'stopped' ? [['start', 'Запустить']] : resource.status === 'running' ?
            [['shutdown', 'Штатно выключить'], ['reboot', 'Перезагрузить'], ['stop', 'Принудительно остановить']] : []).map(([name, label]) =>
            <button className="btn" key={name} disabled={busy} onClick={() => void command(name, label)}>{label}</button>)}</div>}
        {history.length > 0 && <div className="central-settings">{[
          ['CPU', 'cpu', percent], ['RAM', 'mem', gb], ['RX', 'netin', fmtRate], ['TX', 'netout', fmtRate], ['Чтение', 'diskread', fmtRate], ['Запись', 'diskwrite', fmtRate],
        ].map(([label, field, format]) => {
          const key = String(field), values = history.map(point => point[key] ?? null);
          if (!values.some(value => value !== null)) return null;
          return <div key={key}><p>{String(label)} · {(format as (value: number | null) => string)(values[values.length - 1])}</p>
            <svg viewBox="0 0 320 44" className="central-port-graph" role="img" aria-label={String(label) + ' за час'}>
              <path className="rx" fill="none" d={sparkPath(values, 320, 44, Math.max(.001, ...values.map(value => value ?? 0)))} />
            </svg></div>;
        })}</div>}
      </article>}
      {message && <p role="status">{message}</p>}
      {tasks.length > 0 && <article><h3>Задачи узла {resource?.node}</h3><ul>{tasks.map(task =>
        <li key={task.upid}>{new Date(task.starttime * 1000).toLocaleString('ru-RU')} · {task.type} {task.id} · {task.status ?? (task.endtime ? 'Завершена' : 'Выполняется')}</li>)}</ul></article>}
    </> : null}
  </div>;
}
