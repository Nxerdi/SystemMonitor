import { useEffect, useState } from 'react';
import { store } from '../store';
import type { DebugSensorRow } from '../types';
import { SmartDetails } from './SmartDetails';
import { fmt } from '../format';

export function DebugPanel({ open, onClose }: { open: boolean; onClose: () => void }) {
  const [rows, setRows] = useState<DebugSensorRow[]>([]);
  const [filter, setFilter] = useState('');
  const [smartDisk, setSmartDisk] = useState<string | null>(null);
  const tab = store.activeTab;

  useEffect(() => {
    if (!open) return;
    let alive = true;
    const load = async () => {
      try {
        const r = await fetch(`/api/debug/sensors?tab=${encodeURIComponent(tab)}`);
        if (r.ok && alive) setRows(await r.json());
      } catch { /* ignore */ }
    };
    load();
    const t = setInterval(load, 2000);
    return () => { alive = false; clearInterval(t); };
  }, [open, tab]);

  // вкладку сменили — открытые SMART-детали чужого диска больше не актуальны
  useEffect(() => setSmartDisk(null), [tab]);

  if (!open) return null;

  const f = filter.trim().toLowerCase();
  const visible = f
    ? rows.filter(r => `${r.hardware} ${r.subhardware} ${r.name} ${r.type}`.toLowerCase().includes(f))
    : rows;
  const drives = store.snap?.storage ?? [];

  return (
    <div className="debug-panel">
      <div className="debug-head">
        <h3>SENSOR TREE <small>({rows.length} sensors · {tab})</small></h3>
        <input
          placeholder="фильтр: hardware / name / type…"
          value={filter}
          onChange={e => setFilter(e.target.value)}
          spellCheck={false}
        />
        <button className="btn" onClick={onClose}>✕</button>
      </div>

      {drives.length > 0 && (
        <div className="debug-disks">
          <div className="debug-disks-head">ДИСКИ <small>— клик по строке: SMART-детали</small></div>
          <table className="debug-disk-table">
            <tbody>
              {drives.map(d => (
                <tr
                  key={d.id}
                  className={smartDisk === d.id ? 'sel' : ''}
                  onClick={() => setSmartDisk(id => (id === d.id ? null : d.id))}
                  title="показать SMART-атрибуты"
                >
                  <td>{smartDisk === d.id ? '▾' : '▸'}</td>
                  <td>{d.model}</td>
                  <td>{d.media || '—'}</td>
                  <td>{d.temperature != null ? `${fmt(d.temperature, 0)}°C` : 'N/A'}</td>
                  <td>{d.health_pct != null ? `health ${fmt(d.health_pct, 0)}%` : 'health N/A'}</td>
                  <td><code>{d.id}</code></td>
                </tr>
              ))}
            </tbody>
          </table>
          {smartDisk && (
            <div className="debug-smart">
              <SmartDetails diskId={smartDisk} compact />
            </div>
          )}
        </div>
      )}

      <div className="debug-scroll">
        <table>
          <thead>
            <tr>
              <th>Hardware</th>
              <th>SubHardware</th>
              <th>Sensor</th>
              <th>Type</th>
              <th>Value</th>
            </tr>
          </thead>
          <tbody>
            {visible.map((r, i) => (
              <tr key={r.identifier + i}>
                <td title={r.hardware_type}>{r.hardware}</td>
                <td>{r.subhardware || '—'}</td>
                <td>{r.name}</td>
                <td><code>{r.type}</code></td>
                <td>{r.value == null ? 'N/A' : r.value.toFixed(2)} {r.unit}</td>
              </tr>
            ))}
            {visible.length === 0 && (
              <tr><td colSpan={5} className="chart-empty">нет совпадений</td></tr>
            )}
          </tbody>
        </table>
      </div>
    </div>
  );
}
