import { useEffect, useState } from 'react';
import { store } from '../store';
import { fmtGB, fmtInt, fmtRate, statusOf, STATUS_COLOR } from '../format';
import { fleetRow, sparkPath } from '../shellUi';
import type { Thresholds } from '../types';
import { ProxmoxPanel } from './ProxmoxPanel';
import { MiningPanel } from './MiningPanel';

const SPARK_W = 96;
const SPARK_H = 22;

function InfrastructureStatus() {
  const [status, setStatus] = useState<{ guests: number; runningGuests: number; miners: number; activeMiners: number; incidents: number } | null>(null);
  useEffect(() => {
    const controller = new AbortController();
    const load = async () => {
      const read = (route: string) => fetch(route, { signal: controller.signal }).then(response =>
        response.ok && response.headers.get('content-type')?.includes('application/json') ? response.json() : null);
      try {
        const [proxmox, mining, central] = await Promise.all([read('/api/proxmox'), read('/api/mining'), read('/api/central')]);
        if (!central) return;
        const guests: { type: string; status: string; template: boolean }[] =
          (proxmox?.resources ?? []).filter((resource: { type: string; template: boolean }) => ['qemu', 'lxc'].includes(resource.type) && !resource.template);
        const miners: { online: boolean }[] = mining?.sources ?? [];
        setStatus({ guests: guests.length, runningGuests: guests.filter(guest => guest.status === 'running').length,
          miners: miners.length, activeMiners: miners.filter(miner => miner.online).length, incidents: central.active.length });
      } catch { /* Existing computer rows remain available while the summary is unreachable. */ }
    };
    void load();
    const timer = setInterval(load, 15000);
    return () => { controller.abort(); clearInterval(timer); };
  }, []);
  if (!status) return null;
  return <p className="central-muted">
    Компьютеры в сети {store.tabs.filter(tab => tab.online).length}/{store.tabs.length}
    {!!status.guests && <> · VM/LXC работают {status.runningGuests}/{status.guests}</>}
    {!!status.miners && <> · API майнеров отвечают {status.activeMiners}/{status.miners}</>}
    {' · '}Активные проблемы {status.incidents}
  </p>;
}

function Value({ v, unit, kind, th }: { v: number | null; unit: string; kind: 'temperature' | 'load'; th: Thresholds | null }) {
  if (v === null) return <span className="fleet-na">—</span>;
  return <b style={{ color: STATUS_COLOR[statusOf(v, kind, th)] }}>{fmtInt(v)}<small>{unit}</small></b>;
}

function Spark({ tabId, keyName }: { tabId: string; keyName: string }) {
  const series = store.getSeriesFor(tabId, [keyName])[0];
  const d = sparkPath(series?.v ?? [], SPARK_W, SPARK_H);
  return (
    <svg className="fleet-spark" width={SPARK_W} height={SPARK_H} viewBox={`0 0 ${SPARK_W} ${SPARK_H}`} aria-hidden="true">
      <line x1="0" y1={SPARK_H - 0.5} x2={SPARK_W} y2={SPARK_H - 0.5} className="fleet-spark-base" />
      {d && <path d={d} className="fleet-spark-line" />}
    </svg>
  );
}

/**
 * Обзор парка: одна строка на компьютер, одинаковые колонки у всех. Читается лучше свободной сетки, когда машин несколько,
 * и не требует ничего расставлять: новая машина появляется строкой сама. Щелчок по строке выбирает компьютер.
 */
export function FleetView({ onOpen }: { onOpen: (tabId: string) => void }) {
  const [, force] = useState(0);
  const [panel, setPanel] = useState<'proxmox' | 'mining' | null>(null);
  useEffect(() => store.subscribe(() => force(x => x + 1)), []);
  const th = store.cfg?.thresholds ?? null;

  return <>
    <InfrastructureStatus />
    <div className="gpu-actions infrastructure-nav" aria-label="Инфраструктура">
      <button className="btn" aria-pressed={panel === null} onClick={() => setPanel(null)}>Компьютеры</button>
      <button className="btn" aria-pressed={panel === 'proxmox'} onClick={() => setPanel('proxmox')}>Proxmox</button>
      <button className="btn" aria-pressed={panel === 'mining'} onClick={() => setPanel('mining')}>Майнинг</button>
    </div>
    {panel === 'proxmox' ? <ProxmoxPanel onOpenTab={onOpen} /> : panel === 'mining' ? <MiningPanel /> :
    <div className="fleet" role="table" aria-label="Обзор парка">
      <div className="fleet-head" role="row">
        <span>Компьютер</span><span>CPU</span><span>GPU</span><span>Нагрузка GPU</span><span>RAM</span><span>Сеть</span>
      </div>
      {store.tabs.map(t => {
        const row = fleetRow(store.snapFor(t.id));
        const off = !row.online;
        return (
          <button key={t.id} className={`fleet-row ${off ? 'fleet-row-off' : ''} ${store.activeTab === t.id ? 'fleet-row-active' : ''}`}
            onClick={() => onOpen(t.id)} title={`${t.name}${t.url ? `\n${t.url}` : ''}\nщелчок — выбрать этот компьютер`} role="row">
            <span className="fleet-name"><span className={`tab-dot ${off ? 'off' : 'on'}`} />{t.name}
              {off && <small>{row.hasData ? 'нет связи' : 'ожидание данных'}</small>}
            </span>
            <span className="fleet-cell">
              <Value v={row.cpuLoad} unit="%" kind="load" th={th} />
              <Value v={row.cpuTemp} unit="°" kind="temperature" th={th} />
            </span>
            <span className="fleet-cell" title={row.gpuName ?? ''}>
              <Value v={row.gpuTemp} unit="°" kind="temperature" th={th} />
              {row.gpuPower !== null && <span className="fleet-dim">{fmtInt(row.gpuPower)} Вт</span>}
            </span>
            <span className="fleet-cell">
              <Value v={row.gpuLoad} unit="%" kind="load" th={th} />
              <Spark tabId={t.id} keyName="gpu0.load" />
            </span>
            <span className="fleet-cell">
              <Value v={row.ramLoad} unit="%" kind="load" th={th} />
              {row.ramUsedGb !== null && <span className="fleet-dim">{fmtGB(row.ramUsedGb)}</span>}
            </span>
            <span className="fleet-cell fleet-net">
              <span title="приём">↓ {row.netDown === null ? '—' : fmtRate(row.netDown)}</span>
              <span title="отдача" className="fleet-dim">↑ {row.netUp === null ? '—' : fmtRate(row.netUp)}</span>
            </span>
          </button>
        );
      })}
      {store.tabs.length < 2 && (
        <div className="fleet-hint">Здесь будут все ваши компьютеры, по строке на каждый. Добавьте удалённый кнопкой «+» рядом со списком компьютеров вверху.</div>
      )}
    </div>}
  </>;
}
