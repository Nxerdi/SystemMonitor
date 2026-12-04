import { Fragment } from 'react';
import { store } from '../store';

export function SysInfo({ tab }: { tab?: string }) {
  const tabId = tab ?? store.activeTab;
  const cfg = store.cfg;
  const snap = store.snapFor(tabId);
  const rows: [string, string][] = [
    // источник берём из снапшота вкладки: у remote он свой, а cfg описывает эту машину
    ['Источник', snap?.source || cfg?.collector.source || '—'],
    ['Интервал', cfg ? `${cfg.collector.refresh_interval_ms} мс` : '—'],
    ['Права', snap?.elevated || cfg?.elevated ? 'администратор' : 'пользователь'],
    ['WS', store.statusFor(tabId)],
    ['Компьютер', store.tabName(tabId)],
    ['Дисков', String(snap?.storage.length ?? 0)],
    ['GPU', String(snap?.gpus.length ?? 0)],
    ['Версия', cfg?.version ?? '—'],
    // версия LibreHardwareMonitorLib — только если библиотека реально загружена (режим pawn обходится без неё)
    ...(cfg?.lib_version ? [['LHM', cfg.lib_version] as [string, string]] : [])
  ];
  return (
    <div className="sysinfo">
      {rows.map(([k, v]) => (
        <Fragment key={k}>
          <span className="k">{k}</span>
          <span className="v">{v}</span>
        </Fragment>
      ))}
    </div>
  );
}
