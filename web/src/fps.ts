export interface FrameTimeSample { timestamp_ms: number; duration_ms: number; }
export interface FpsProcess {
  pid: number; process_name: string; fps: number; frametime_ms: number;
  low1_pct_fps: number | null; low01_pct_fps: number | null; sample_count: number;
  frame_times?: FrameTimeSample[];
}
export interface FpsStatus {
  supported: boolean; error: string | null; processes: FpsProcess[];
  collected_at: number; game_process_id?: number | null;
}
export interface FpsState {
  status: FpsStatus | null; error: string | null;
  history: Record<number, FrameTimeSample[]>;
}

export function selectFpsProcess(status: FpsStatus | null, selection: string): FpsProcess | undefined {
  return selection === 'auto'
    ? status?.processes.find(p => p.pid === status.game_process_id)
    : status?.processes.find(p => p.process_name === selection);
}

export function mergeFrameTimes(previous: FrameTimeSample[], incoming: FrameTimeSample[]): FrameTimeSample[] {
  const valid = incoming.filter(p => Number.isFinite(p.timestamp_ms) && Number.isFinite(p.duration_ms) && p.duration_ms > 0);
  if (!valid.length) return previous;
  const end = valid[valid.length - 1].timestamp_ms;
  const last = previous[previous.length - 1]?.timestamp_ms ?? -Infinity;
  const base = end < last ? [] : previous;
  const after = base[base.length - 1]?.timestamp_ms ?? -Infinity;
  return [...base, ...valid.filter(p => p.timestamp_ms > after)]
    .filter(p => p.timestamp_ms >= end - 10_000).slice(-6000);
}

// All FPS tiles share one request, only while at least one tile is mounted.
export class FpsStore {
  private state: FpsState = { status: null, error: null, history: {} };
  private listeners = new Set<() => void>();
  private controller: AbortController | null = null;
  private timer: ReturnType<typeof setTimeout> | null = null;
  getSnapshot = () => this.state;
  subscribe = (listener: () => void) => {
    this.listeners.add(listener);
    if (this.listeners.size === 1) void this.poll();
    return () => {
      this.listeners.delete(listener);
      if (!this.listeners.size) {
        this.controller?.abort();
        if (this.timer !== null) clearTimeout(this.timer);
        this.timer = null;
        this.state = { status: null, error: null, history: {} };
      }
    };
  };
  private async poll() {
    const controller = new AbortController();
    this.controller = controller;
    const timeout = setTimeout(() => controller.abort(), 4000);
    try {
      const response = await fetch('/api/fps', { signal: controller.signal });
      if (!response.ok) throw new Error(`HTTP ${response.status}`);
      const status = await response.json() as FpsStatus;
      if (controller !== this.controller || !this.listeners.size) return;
      const history: FpsState['history'] = {};
      for (const p of status.processes) history[p.pid] = mergeFrameTimes(this.state.history[p.pid] ?? [], p.frame_times ?? []);
      this.state = { status, history, error: null };
    } catch {
      if (controller !== this.controller || !this.listeners.size) return;
      this.state = { status: null, history: {}, error: 'Нет связи со сборщиком FPS' };
    } finally {
      clearTimeout(timeout);
      if (controller === this.controller && this.listeners.size) {
        this.listeners.forEach(l => l());
        this.timer = setTimeout(() => void this.poll(), 1000);
      }
    }
  }
}
export const fpsStore = new FpsStore();
