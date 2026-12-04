import { useCallback, useEffect, useState } from 'react';
import type { OsTweaksDto } from '../types';
import { Badge } from './ui';

function useOsTweaks() {
  const [data, setData] = useState<OsTweaksDto | null>(null);
  const [loading, setLoading] = useState(false);

  const load = useCallback(async (refresh = false) => {
    setLoading(true);
    try {
      const r = await fetch(`/api/os-tweaks${refresh ? '?refresh=true' : ''}`);
      setData(r.ok ? await r.json() : null);
    } catch {
      setData(null);
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => { void load(false); }, [load]);

  return { data, loading, reload: () => load(true) };
}

function StateBadge({ value, goodWhen, unknown }: { value: boolean | null | undefined; goodWhen: boolean; unknown: string }) {
  if (value == null) return <Badge tone="neutral" title="нет данных — возможно, нужны права администратора">{unknown}</Badge>;
  const good = value === goodWhen;
  return <Badge tone={good ? 'good' : 'warn'}>{value ? 'включено' : 'выключено'}</Badge>;
}

/**
 * Статус ручных твиков памяти/питания (см. optimize-memory.ps1 у пользователя) —
 * ТОЛЬКО ЧТЕНИЕ, ничего не меняет. Описывает машину, на которой физически работает
 * бэкенд, а не выбранную вкладку дашборда — поэтому без HostPicker в заголовке
 * (см. GridCanvas.tsx) и без параметра tab.
 */
export function SystemTweaks() {
  const { data, loading, reload } = useOsTweaks();

  if (!data) return <div className="chart-empty">{loading ? 'опрос…' : 'нет данных'}</div>;
  if (!data.supported) return <div className="chart-empty">доступно только на Windows</div>;

  const pagefile = data.pagefile_automatic == null
    ? null
    : data.pagefile_automatic
      ? 'авто'
      : data.pagefile_size_mb != null ? `фикс. ${data.pagefile_size_mb} МБ` : 'фиксированный';

  return (
    <div className="sysinfo tweaks">
      <span className="k">SysMain (Superfetch)</span>
      <span className="v">
        {data.sys_main_start_type
          ? <Badge tone={data.sys_main_start_type === 'Disabled' ? 'good' : 'warn'}>{data.sys_main_start_type}</Badge>
          : <Badge tone="neutral">нет данных</Badge>}
      </span>

      <span className="k">Memory Compression</span>
      <span className="v"><StateBadge value={data.memory_compression_enabled} goodWhen={false} unknown="нужны права администратора" /></span>

      <span className="k">Файл подкачки</span>
      <span className="v">{pagefile ? <Badge tone={data.pagefile_automatic ? 'warn' : 'good'}>{pagefile}</Badge> : <Badge tone="neutral">нет данных</Badge>}</span>

      <span className="k">LargeSystemCache</span>
      <span className="v"><StateBadge value={data.large_system_cache} goodWhen={false} unknown="нет данных" /></span>

      <span className="k">Гибернация</span>
      <span className="v"><StateBadge value={data.hibernation_enabled} goodWhen={false} unknown="нет данных" /></span>

      <button className="btn btn-sm tweaks-reload" onClick={reload} disabled={loading} title="перечитать (кэш 30 с)">
        {loading ? '…' : '⟳ обновить'}
      </button>
    </div>
  );
}
