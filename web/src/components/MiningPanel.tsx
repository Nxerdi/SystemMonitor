import { useCallback, useEffect, useState } from 'react';
import type { GpuSnapshot } from '../types';
import { sparkPath } from '../shellUi';
import { GpuControl } from './GpuControl';

interface Worker { miner_id: string; hashrate: number | null; average: number | null; accepted: number | null; rejected: number | null; errors: number | null }
interface Algorithm { name: string; hashrate: number | null; average: number | null; accepted: number | null; rejected: number | null; stale: number | null; workers: Worker[] }
interface Source {
  id: string; name: string; tab: string; host?: string; online: boolean; checked_at: number;
  stats: { uptime: number | null; algorithms: Algorithm[] } | null;
  gpus: GpuSnapshot[]; gpu_map: Record<string, string> | null;
}
interface MiningData {
  configured: boolean;
  error: string | null;
  sources: Source[];
  pearl_yield?: { prl_per_th_day: number; checked_at: number } | null;
}
const format = (value: number | null | undefined, unit = '') => value == null ? '—' :
  value.toLocaleString('ru-RU', { maximumFractionDigits: 1 }) + (unit ? ' ' + unit : '');
const hash = (value: number | null | undefined) => {
  if (value == null) return '—';
  const scale = [[1e12, 'TH/s'], [1e9, 'GH/s'], [1e6, 'MH/s'], [1e3, 'kH/s']] as const;
  const entry = scale.find(([unit]) => value >= unit);
  return entry ? format(value / entry[0], entry[1]) : format(value, 'H/s');
};

export function MiningPanel() {
  const [data, setData] = useState<MiningData | null>(null);
  const [error, setError] = useState('');
  const [tuning, setTuning] = useState<string | null>(null);
  const closeTuning = useCallback(() => setTuning(null), []);
  useEffect(() => {
    const controller = new AbortController();
    const load = async () => {
      try {
        const response = await fetch('/api/mining', { signal: controller.signal });
        if (!response.ok || !response.headers.get('content-type')?.includes('application/json')) throw new Error('Мониторинг майнинга доступен на центральном сервере.');
        setData(await response.json()); setError('');
      } catch (error) { if (!controller.signal.aborted) setError(String(error)); }
    };
    void load();
    const timer = setInterval(load, 15000);
    return () => { controller.abort(); clearInterval(timer); };
  }, []);
  const live = data?.sources.filter(source => source.online) ?? [];
  const totals = new Map<string, number>();
  const activeGpus = new Set<string>();
  const measuredGpus = new Map<string, number>();
  for (const source of live) for (const algorithm of source.stats?.algorithms ?? []) {
    if (algorithm.hashrate != null) totals.set(algorithm.name, (totals.get(algorithm.name) ?? 0) + algorithm.hashrate);
    for (const worker of algorithm.workers) if ((worker.hashrate ?? 0) > 0) {
      const gpu = source.gpus.find(gpu => gpu.id === source.gpu_map?.[worker.miner_id]);
      const key = source.tab + ':' + (gpu?.id ?? worker.miner_id);
      activeGpus.add(key);
      if (gpu?.power != null) measuredGpus.set(key, gpu.power);
    }
  }
  const watts = [...measuredGpus.values()].reduce((sum, value) => sum + value, 0);
  const pearlPrl = (rate: number | null | undefined) => rate != null && data?.pearl_yield
    ? (rate / 1e12 * data.pearl_yield.prl_per_th_day).toLocaleString('ru-RU', { maximumFractionDigits: 3 }) + ' PRL/сутки'
    : '—';
  return <div className="central-connectivity">
    {error && <p role="alert">{error}</p>}
    {!data && !error && <p>Получаем данные майнеров…</p>}
    {data && !data.configured && <p>{data.error ?? 'Добавьте адреса API майнеров в конфигурацию центрального сервера.'}</p>}
    {!!data?.configured && <article><h3>Майнинг</h3>
      <p>Майнеры {live.length} / {data.sources.length} · Активные GPU {activeGpus.size} · GPU с измеренной мощностью {measuredGpus.size} / {activeGpus.size} · {measuredGpus.size ? format(watts, 'Вт') : '—'}</p>
      {[...totals].map(([name, rate]) => <p key={name}><strong>{name}</strong> · {hash(rate)}</p>)}
      {totals.has('pearlhash') && <p>Оценка дохода · <strong>{pearlPrl(totals.get('pearlhash'))}</strong></p>}
      {totals.has('pearlhash') && <p className="central-muted">Прогноз Kryptex при текущем хешрейте, до расходов на электричество.</p>}
    </article>}
    {data?.sources.map(source => <article key={source.id}>
      <h3>{source.name}{source.host && <> · {source.host}</>} · {source.online ? 'API отвечает' : 'Нет ответа API'}</h3>
      {!source.online && <p>Хешрейт и оценка дохода появятся, когда ответит майнер.</p>}
      {source.online && <p>Время работы {format(source.stats?.uptime == null ? null : Math.floor(source.stats.uptime / 60), 'мин')}</p>}
      <button className="btn" onClick={() => setTuning(source.tab)}>Профили GPU</button>
      {source.stats?.algorithms.map(algorithm => <section key={algorithm.name}>
        <h4>{algorithm.name} · {hash(algorithm.hashrate)} · Средний за 15 мин {hash(algorithm.average)}</h4>
        {algorithm.name === 'pearlhash' && <p>Оценка дохода · <strong>{pearlPrl(algorithm.hashrate)}</strong></p>}
        <p>Принято {format(algorithm.accepted)} · Отклонено {format(algorithm.rejected)} · Устарело {format(algorithm.stale)}</p>
        <MiningHistory id={source.id} algorithm={algorithm.name} checkedAt={source.checked_at} />
        {algorithm.workers.map(worker => {
          const gpu = source.gpus.find(gpu => gpu.id === source.gpu_map?.[worker.miner_id]);
          const efficiency = gpu?.power && worker.hashrate != null ? worker.hashrate / gpu.power : null;
          return <p key={worker.miner_id}><strong>{gpu?.name ?? worker.miner_id}</strong> · {hash(worker.hashrate)} · Средний {hash(worker.average)} · {format(efficiency, 'H/W')} · Принято {format(worker.accepted)} · Отклонено {format(worker.rejected)} · Ошибок {format(worker.errors)}</p>;
        })}
      </section>)}
      {!!source.gpus.length && <ul>{source.gpus.map(gpu => <li key={gpu.id}>{gpu.name} · {format(gpu.temperature, '°C')} · GPU {format(gpu.load, '%')} · {format(gpu.power, 'Вт')} · VRAM {format(gpu.memory_used_gb, 'ГБ')} / {format(gpu.memory_total_gb, 'ГБ')} · Ядро {format(gpu.core_clock, 'МГц')} · Память {format(gpu.memory_clock, 'МГц')} · Вентилятор {format(gpu.fan_rpm, 'об/мин')}</li>)}</ul>}
    </article>)}
    {tuning && <GpuControl initialTab={tuning} onClose={closeTuning} />}
  </div>;
}

function MiningHistory({ id, algorithm, checkedAt }: { id: string; algorithm: string; checkedAt: number }) {
  const [values, setValues] = useState<(number | null)[]>([]);
  useEffect(() => {
    const controller = new AbortController();
    void fetch('/api/mining/history?' + new URLSearchParams({ id, algorithm }), { signal: controller.signal })
      .then(response => response.ok ? response.json() : []).then((points: { value: number | null }[]) => setValues(points.map(point => point.value)))
      .catch(() => {});
    return () => controller.abort();
  }, [id, algorithm, checkedAt]);
  return values.length > 1 ? <svg viewBox="0 0 320 44" className="central-port-graph" role="img" aria-label="История хешрейта">
    <path className="rx" fill="none" d={sparkPath(values, 320, 44, Math.max(1, ...values.map(value => value ?? 0)))} />
  </svg> : null;
}
