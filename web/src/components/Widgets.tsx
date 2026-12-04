import { store } from '../store';
import { FpsCard } from './FpsCard';
import { CpuCard } from './CpuCard';
import { GpuCard } from './GpuCard';
import { MemoryCard } from './MemoryCard';
import { StorageSection } from './StorageSection';
import { StorageHealthWidget } from './SmartDetails';
import { NetworkSection } from './NetworkSection';
import { AlertsPanel } from './AlertsPanel';
import { FansSection } from './FansSection';
import { ChartCard, CHART_BY_TYPE } from './ChartCard';
import { SysInfo } from './SysInfo';
import { SystemTweaks } from './SystemTweaks';
import { ProxmoxTile } from './ProxmoxPanel';
import type { Widget, WidgetType } from '../layout';

/** Компьютер виджета: свой, если задан, иначе активная вкладка. */
export function tabOf(w: Widget): string {
  return w.tab ?? store.activeTab;
}

export function renderWidgetContent(w: Widget) {
  const tab = tabOf(w);
  const snap = store.snapFor(tab);

  switch (w.type) {
    case 'fps.card': return <FpsCard id={w.id} />;
    case 'chart.fps.frametime': return <FpsCard id={w.id} chart />;
    case 'cpu.card': return <CpuCard cpu={snap?.cpu} />;
    case 'gpu.card': return <GpuCard gpu={snap?.gpu} />;
    case 'mem.card': return <MemoryCard mem={snap?.memory} />;
    case 'storage.table': return <StorageSection drives={snap?.storage ?? []} />;
    case 'storage.health': return <StorageHealthWidget tab={tab} />;
    case 'net.table': return <NetworkSection nics={snap?.network ?? []} allPorts={snap?.source === 'openwrt'} />;
    case 'alerts.panel': return <AlertsPanel />;
    case 'fans.row': return <FansSection fans={snap?.fans ?? []} stalledRpm={store.cfg?.thresholds.fanStalledRpm ?? 0} />;
    case 'sys.info': return <SysInfo tab={tab} />;
    case 'proxmox.summary': return <ProxmoxTile />;
    case 'sys.tweaks': return <SystemTweaks />;
    default: {
      const def = CHART_BY_TYPE(w.type);
      return def ? <ChartCard def={def} tab={tab} /> : <div className="chart-empty">неизвестный виджет</div>;
    }
  }
}

export const CATALOG: { group: string; types: WidgetType[] }[] = [
  { group: 'Игры · локальный ПК', types: ['fps.card', 'chart.fps.frametime'] },
  { group: 'Карточки', types: ['cpu.card', 'gpu.card', 'mem.card', 'sys.info', 'sys.tweaks', 'fans.row', 'storage.table', 'storage.health', 'net.table', 'alerts.panel', 'proxmox.summary'] },
  {
    group: 'Графики',
    types: [
      'chart.cpu.temp', 'chart.cpu.load', 'chart.cpu.pe', 'chart.cpu.power',
      'chart.gpu.temp', 'chart.gpu.hotspot', 'chart.gpu.load',
      'chart.mem.load', 'chart.drive.temp', 'chart.net.throughput'
    ]
  }
];
