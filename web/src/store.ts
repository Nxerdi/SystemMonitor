import type { AlertEventDto, AlertRuleDto, AlertsDto, AppConfigDto, AutostartDto, GameModeDto, OverlayDto, ScanResponse, SensorsDto, SystemSnapshot } from './types';
import { parseScanResponse } from './remoteUi';
import { parsePresets, type Preset } from './presets';
import type { Widget } from './layout';
import { normalizeTabSort, type TabSort } from './tabsUi';
import { TabStream, maxCap, trimKey, valueOfKey, type KeySeries, type StreamStatus } from './tabStream';
import { addAlertEvent, isDuplicateAlert } from './alertEvents';

export { valueOfKey };
export type { KeySeries };

type Listener = () => void;

export type RemoteKind = 'sm' | 'lhm';

export interface TabInfo {
  id: string;
  name: string;
  kind: string;
  url?: string | null;
  /** 'sm' — SM-server (ключ по желанию), 'lhm' — сторонний LibreHardwareMonitor Web Server; у локальной вкладки нет */
  remote_kind?: 'sm' | 'lhm' | null;
  online: boolean;
}

/**
 * Оркестратор: конфигурация, вкладки, тревоги — и по потоку данных на каждый
 * компьютер, который сейчас показан. Несколько потоков одновременно нужны для
 * виджетов, привязанных к конкретной машине: раньше жил один, и переключение
 * вкладки стирало и снапшот, и историю.
 */
class MonitorStore {
  cfg: AppConfigDto | null = null;
  windowMin = 15;
  tabs: TabInfo[] = [{ id: 'local', name: 'Local', kind: 'local', online: true }];
  activeTab = 'local';
  alerts: AlertsDto | null = null;
  gameMode: GameModeDto | null = null;
  overlay: OverlayDto | null = null;
  autostart: AutostartDto | null = null;
  /** Пресеты панели (раскладки плиток); null — ещё не загружены. */
  presets: Preset[] | null = null;
  sensors: SensorsDto | null = null;

  private readonly streams = new Map<string, TabStream>();
  private listeners = new Set<Listener>();
  private version = 0;

  subscribe = (l: Listener): (() => void) => {
    this.listeners.add(l);
    return () => this.listeners.delete(l);
  };

  getVersion = (): number => this.version;

  private bump() {
    this.version++;
    this.listeners.forEach(l => l());
  }

  // ---------- потоки вкладок ----------

  private stream(tabId: string): TabStream {
    let s = this.streams.get(tabId);
    if (!s) {
      s = new TabStream(tabId, {
        onChange: () => this.bump(),
        onConfig: cfg => this.applyConfig(cfg),
        onGlobalMessage: msg => this.onGlobalMessage(msg),
        onSnapshot: (id, snap) => this.markTabOnline(id, snap),
        windowMin: () => this.windowMin
      });
      this.streams.set(tabId, s);
      s.connect();
    }
    return s;
  }

  /**
   * Держим соединения ровно с теми компьютерами, что сейчас нужны экрану:
   * активная вкладка + все, к которым привязаны виджеты. Лишние закрываем,
   * чтобы не тянуть данные впустую.
   */
  useTabs(ids: Iterable<string>) {
    const needed = new Set<string>([this.activeTab, ...ids]);
    let changed = false;

    for (const id of needed) {
      if (!this.streams.has(id)) { this.stream(id); changed = true; }
    }
    for (const [id, s] of [...this.streams]) {
      if (needed.has(id)) continue;
      s.close();
      this.streams.delete(id);
      changed = true;
    }
    if (changed) this.bump();
  }

  /** Снапшот конкретного компьютера; null — поток ещё не поднят или данных нет. */
  snapFor(tabId: string): SystemSnapshot | null {
    return this.streams.get(tabId)?.snap ?? null;
  }

  statusFor(tabId: string): StreamStatus {
    return this.streams.get(tabId)?.status ?? 'connecting';
  }

  getSeriesFor(tabId: string, keys: string[]): KeySeries[] {
    return this.streams.get(tabId)?.getSeries(keys) ?? [];
  }

  hasDataFor(tabId: string): boolean {
    return this.streams.get(tabId)?.hasData() ?? false;
  }

  /** true — источник этого компьютера сейчас молчит. */
  isTabOfflineFor(tabId: string): boolean {
    return this.snapFor(tabId)?.online === false;
  }

  tabName(tabId: string): string {
    return this.tabs.find(t => t.id === tabId)?.name ?? tabId;
  }

  // ---------- то же самое для активной вкладки (совместимость) ----------

  get snap(): SystemSnapshot | null { return this.snapFor(this.activeTab); }
  get status(): StreamStatus { return this.statusFor(this.activeTab); }

  getSeries(keys: string[]): KeySeries[] { return this.getSeriesFor(this.activeTab, keys); }
  hasData(): boolean { return this.hasDataFor(this.activeTab); }
  isTabOffline(): boolean { return this.isTabOfflineFor(this.activeTab); }

  storageKeys(tabId: string = this.activeTab): string[] {
    return (this.snapFor(tabId)?.storage ?? []).map(st => `storage.${st.id}.temperature`);
  }

  storageLabels(tabId: string = this.activeTab): string[] {
    return (this.snapFor(tabId)?.storage ?? []).map(st => shortDriveLabel(st.model));
  }

  // ---------- жизненный цикл ----------

  async bootstrap() {
    try {
      const r = await fetch('/api/config');
      if (r.ok) this.applyConfig(await r.json());
    } catch { /* hello по WebSocket всё равно принесёт конфигурацию */ }
    this.stream(this.activeTab);
    this.bump();
    void this.loadPresets();
  }

  private applyConfig(cfg: AppConfigDto) {
    this.cfg = cfg;
    this.windowMin = cfg.dashboard?.default_window_minutes ?? this.windowMin;
    if (cfg.tabs?.length) this.tabs = cfg.tabs;
    if (cfg.game_mode) this.gameMode = cfg.game_mode;
    if (cfg.overlay) this.overlay = cfg.overlay;
  }

  private onGlobalMessage(msg: { type: string; [k: string]: unknown }) {
    if (msg.type === 'hello') {
      const alerts = msg.alerts as AlertsDto | null | undefined;
      if (alerts) this.alerts = alerts;
    } else if (msg.type === 'alert') {
      this.onAlert(msg.event as AlertEventDto);
    } else if (msg.type === 'gamemode') {
      this.gameMode = msg.state as GameModeDto;
      this.bump();
    }
  }

  setActiveTab(id: string) {
    if (id === this.activeTab) return;
    this.activeTab = id;
    this.stream(id);       // данные прежних вкладок остаются жить, если на них смотрят виджеты
    this.bump();
  }

  disconnect() {
    for (const s of this.streams.values()) s.close();
    this.streams.clear();
  }

  setWindow(min: number) {
    this.windowMin = min;
    for (const s of this.streams.values()) s.retrim(min);
    this.bump();
  }

  /** тик несёт состояние источника вкладки — точка в таб-баре гаснет без перезагрузки */
  private markTabOnline(tabId: string, snap: SystemSnapshot) {
    if (snap.online === undefined) return;
    const i = this.tabs.findIndex(t => t.id === tabId);
    if (i >= 0 && this.tabs[i].online !== snap.online) {
      this.tabs = this.tabs.map((t, k) => (k === i ? { ...t, online: snap.online! } : t));
    }
  }

  // ---------- удалённые компьютеры ----------

  async refreshConfig() {
    try {
      const r = await fetch('/api/config');
      if (r.ok) {
        this.applyConfig(await r.json());
        this.dropUnknownStreams();
        this.bump();
      }
    } catch { /* keep old state */ }
  }

  /** Вкладку могли удалить снаружи — незачем держать её соединение. */
  private dropUnknownStreams() {
    for (const [id, s] of [...this.streams]) {
      if (id === 'local' || this.tabs.some(t => t.id === id)) continue;
      s.close();
      this.streams.delete(id);
    }
    if (this.activeTab !== 'local' && !this.tabs.some(t => t.id === this.activeTab)) {
      this.activeTab = 'local';
      this.stream('local');
    }
  }

  /** id — при правке существующей вкладки: пустой токен backend заменит сохранённым, но только для того же сервера. */
  async testRemote(url: string, kind: RemoteKind = 'lhm', token = '', id?: string): Promise<{ ok: boolean; detail: string }> {
    try {
      const r = await fetch('/api/remotes/test', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ name: '', url, kind, token, id })
      });
      return await r.json();
    } catch (e) {
      return { ok: false, detail: String(e) };
    }
  }

  // ---------- порядок вкладок ----------

  get tabSort(): TabSort {
    return normalizeTabSort(this.cfg?.dashboard?.tab_sort);
  }

  /** Порядок вкладок компьютеров: manual | name | status | address (хранится в config.json). */
  async setTabSort(mode: TabSort): Promise<{ ok: boolean; error?: string }> {
    const prev = this.cfg?.dashboard?.tab_sort;
    if (this.cfg?.dashboard) this.cfg.dashboard.tab_sort = mode;
    this.bump();
    try {
      const r = await fetch('/api/tabs/sort', {
        method: 'PUT',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ mode })
      });
      if (r.ok) return { ok: true };
      if (this.cfg?.dashboard) this.cfg.dashboard.tab_sort = prev;
      this.bump();
      const j = await r.json().catch(() => null) as { error?: string } | null;
      return { ok: false, error: j?.error ?? `HTTP ${r.status}` };
    } catch (e) {
      if (this.cfg?.dashboard) this.cfg.dashboard.tab_sort = prev;
      this.bump();
      return { ok: false, error: String(e) };
    }
  }

  // ---------- пресеты панели ----------

  async loadPresets(): Promise<Preset[]> {
    try {
      const r = await fetch('/api/presets');
      if (r.ok) this.presets = parsePresets(await r.json());
    } catch { /* список останется прежним */ }
    this.presets ??= [];
    this.bump();
    return this.presets;
  }

  private async presetCall(url: string, init: RequestInit): Promise<{ ok: boolean; error?: string }> {
    try {
      const r = await fetch(url, init);
      const j: unknown = await r.json().catch(() => null);
      if (!r.ok) {
        const msg = j && typeof j === 'object' && typeof (j as { error?: unknown }).error === 'string' ? (j as { error: string }).error : '';
        return { ok: false, error: msg || `HTTP ${r.status}` };
      }
      this.presets = parsePresets(j);
      this.bump();
      return { ok: true };
    } catch (e) {
      return { ok: false, error: String(e) };
    }
  }

  /** Сохраняет текущую раскладку под этим именем; одноимённый пресет заменяется. */
  savePreset(name: string, widgets: Widget[]) {
    return this.presetCall('/api/presets', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ name, widgets })
    });
  }

  deletePreset(name: string) {
    return this.presetCall(`/api/presets?name=${encodeURIComponent(name)}`, { method: 'DELETE' });
  }

  renamePreset(from: string, to: string) {
    return this.presetCall('/api/presets/rename', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ from, to })
    });
  }

  /**
   * Поиск SM-server в локальной сети. Без range backend просматривает подсети этого компьютера; port по умолчанию 8086.
   * Не бросает исключений: сбой сети и ошибки backend приходят как ok:false с текстом.
   */
  async scanRemotes(opts: { port?: number; range?: string } = {}): Promise<ScanResponse> {
    const fail = (error: string): ScanResponse => ({ ok: false, scanned: 0, ranges: [], found: [], error });
    try {
      const r = await fetch('/api/remotes/scan', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ port: opts.port, range: opts.range?.trim() || undefined })
      });
      const j: unknown = await r.json().catch(() => null);
      if (!r.ok) {
        const msg = j && typeof j === 'object' && typeof (j as { error?: unknown }).error === 'string' ? (j as { error: string }).error : '';
        return fail(msg || `HTTP ${r.status}`);
      }
      return parseScanResponse(j);
    } catch (e) {
      return fail(String(e));
    }
  }

  async addRemote(name: string, url: string, kind: RemoteKind = 'lhm', token = ''): Promise<{ ok: boolean; error?: string }> {
    try {
      const r = await fetch('/api/remotes', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ name, url, kind, token })
      });
      if (!r.ok) {
        const j = await r.json().catch(() => ({ error: `HTTP ${r.status}` }));
        return { ok: false, error: j.error ?? `HTTP ${r.status}` };
      }
      const j = await r.json() as { id: string };
      await this.refreshConfig();
      if (j.id) this.setActiveTab(j.id);
      return { ok: true };
    } catch (e) {
      return { ok: false, error: String(e) };
    }
  }

  async removeRemote(id: string): Promise<{ ok: boolean; error?: string }> {
    try {
      const response = await fetch(`/api/remotes/${encodeURIComponent(id)}`, { method: 'DELETE' });
      if (response.ok || response.status === 404) {
        await this.refreshConfig();
        return { ok: true };
      }
    } catch { /* the user can retry */ }
    return { ok: false, error: 'Не удалось убрать компьютер из мониторинга. Повтори попытку.' };
  }

  async renameRemote(id: string, name: string) {
    try {
      await fetch(`/api/remotes/${encodeURIComponent(id)}`, {
        method: 'PATCH',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ name, url: '' })
      });
      await this.refreshConfig();
    } catch { /* ignore */ }
  }

  /** Адрес и (если указан) токен меняются одним запросом: новый адрес проверяется новым токеном, а не сохранённым. */
  async updateRemoteUrl(id: string, url: string, token?: string): Promise<{ ok: boolean; error?: string }> {
    try {
      const r = await fetch(`/api/remotes/${encodeURIComponent(id)}`, {
        method: 'PATCH',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ name: '', url, token: token ?? '' })
      });
      if (!r.ok) {
        const j = await r.json().catch(() => ({ error: `HTTP ${r.status}` }));
        return { ok: false, error: j.error ?? `HTTP ${r.status}` };
      }
      await this.refreshConfig();
      this.streams.get(id)?.connect();   // адрес сменился — переподключаемся
      return { ok: true };
    } catch (e) {
      return { ok: false, error: String(e) };
    }
  }

  /** Новый токен проверяется сервером до сохранения; вкладка переподключается с ним. */
  async updateRemoteToken(id: string, token: string): Promise<{ ok: boolean; error?: string }> {
    try {
      const r = await fetch(`/api/remotes/${encodeURIComponent(id)}`, {
        method: 'PATCH',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ name: '', url: '', token })
      });
      if (!r.ok) {
        const j = await r.json().catch(() => ({ error: `HTTP ${r.status}` }));
        return { ok: false, error: j.error ?? `HTTP ${r.status}` };
      }
      await this.refreshConfig();
      this.streams.get(id)?.connect();
      return { ok: true };
    } catch (e) {
      return { ok: false, error: String(e) };
    }
  }

  async reorderTabs(remoteIds: string[]) {
    const local = this.tabs.find(t => t.kind === 'local');
    const rest = remoteIds
      .map(id => this.tabs.find(t => t.id === id))
      .filter((t): t is TabInfo => !!t);
    this.tabs = [...(local ? [local] : []), ...rest];
    this.bump();
    try {
      await fetch('/api/remotes/order', {
        method: 'PUT',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ ids: remoteIds })
      });
    } catch { /* ignore */ }
    await this.refreshConfig();
  }

  // ---------- тревоги ----------

  /** событие тревоги приходит по WebSocket с любой вкладки — держим список активных в актуальном виде */
  private onAlert(ev: AlertEventDto) {
    if (!this.alerts) return;
    // то же событие приходит по каждому из открытых соединений — в журнал и в состояние берём один раз
    if (isDuplicateAlert(this.alerts.events, ev)) return;
    const same = (a: AlertEventDto) => a.rule_id === ev.rule_id && a.tab === ev.tab;
    const active = ev.state === 'cleared'
      ? this.alerts.active.filter(a => !same(a))
      : [...this.alerts.active.filter(a => !same(a)), ev];
    const rules = this.alerts.rules.map(r =>
      r.id === ev.rule_id ? { ...r, active: ev.state !== 'cleared' } : r);
    this.alerts = {
      ...this.alerts,
      active,
      rules,
      events: addAlertEvent(this.alerts.events, ev)
    };
    this.bump();
  }

  async loadAlerts(): Promise<AlertsDto | null> {
    try {
      const r = await fetch(`/api/alerts?tab=${encodeURIComponent(this.activeTab)}`);
      if (r.ok) {
        this.alerts = await r.json();
        this.bump();
      }
    } catch { /* оставляем прежнее состояние */ }
    return this.alerts;
  }

  async saveAlertRule(rule: Partial<AlertRuleDto>): Promise<{ ok: boolean; error?: string }> {
    try {
      const r = await fetch('/api/alerts/rules', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(rule)
      });
      if (!r.ok) {
        const j = await r.json().catch(() => ({ error: `HTTP ${r.status}` }));
        return { ok: false, error: j.error ?? `HTTP ${r.status}` };
      }
      await this.loadAlerts();
      return { ok: true };
    } catch (e) {
      return { ok: false, error: String(e) };
    }
  }

  async deleteAlertRule(id: string) {
    try { await fetch(`/api/alerts/rules/${encodeURIComponent(id)}`, { method: 'DELETE' }); }
    catch { /* ignore */ }
    await this.loadAlerts();
  }

  async setAlertSettings(patch: { enabled?: boolean; sound?: boolean }) {
    try {
      const r = await fetch('/api/alerts/settings', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(patch)
      });
      if (r.ok) {
        this.alerts = await r.json();
        this.bump();
      }
    } catch { /* ignore */ }
  }

  async testAlertSound(soundFile?: string) {
    try {
      await fetch('/api/alerts/test', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ sound_file: soundFile ?? '' })
      });
    } catch { /* ignore */ }
  }

  activeAlerts(): AlertEventDto[] {
    return this.alerts?.active ?? [];
  }

  // ---------- игровой режим ----------

  async loadGameMode(): Promise<GameModeDto | null> {
    try {
      const r = await fetch('/api/gamemode');
      if (r.ok) {
        this.gameMode = await r.json();
        this.bump();
      }
    } catch { /* оставляем прежнее состояние */ }
    return this.gameMode;
  }

  async setGameMode(patch: Partial<GameModeDto> & { manual?: boolean }) {
    try {
      const r = await fetch('/api/gamemode', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(patch)
      });
      if (r.ok) {
        this.gameMode = await r.json();
        this.bump();
      }
    } catch { /* ignore */ }
  }

  // ---------- оверлей поверх игры ----------

  async loadOverlay(): Promise<OverlayDto | null> {
    try {
      const r = await fetch('/api/overlay');
      if (r.ok) {
        this.overlay = await r.json();
        this.bump();
      }
    } catch { /* оставляем прежнее состояние */ }
    return this.overlay;
  }

  /** В отличие от setGameMode возвращает результат — хоткей может не разобраться, это нужно показать в форме. */
  async setOverlay(patch: Partial<Pick<OverlayDto, 'hotkey' | 'display_mode' | 'monitor'>>): Promise<{ ok: boolean; error?: string }> {
    try {
      const r = await fetch('/api/overlay', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(patch)
      });
      const data = await r.json().catch(() => null);
      if (r.ok) {
        this.overlay = data as OverlayDto;
        this.bump();
        return { ok: true };
      }
      return { ok: false, error: (data as { error?: string } | null)?.error ?? 'не удалось сохранить' };
    } catch {
      return { ok: false, error: 'сеть недоступна' };
    }
  }
  /** Linux: у приложения нет трея, остановить его можно из настроек. Запрос принимается только с этой машины. */
  async stopApp(): Promise<boolean> {
    try {
      const r = await fetch('/api/shutdown', { method: 'POST' });
      return r.ok;
    } catch {
      return false;
    }
  }

  // ---------- автозапуск ----------

  async loadAutostart(): Promise<AutostartDto | null> {
    try {
      const r = await fetch('/api/autostart');
      if (r.ok) {
        this.autostart = await r.json();
        this.bump();
      }
    } catch { /* оставляем прежнее состояние */ }
    return this.autostart;
  }

  async setAutostart(enabled: boolean): Promise<{ ok: boolean; error?: string }> {
    try {
      const r = await fetch('/api/autostart', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ enabled })
      });
      const data = await r.json().catch(() => null);
      if (r.ok) {
        this.autostart = data as AutostartDto;
        this.bump();
        return { ok: true };
      }
      return { ok: false, error: (data as { error?: string } | null)?.error ?? 'не удалось изменить автозапуск' };
    } catch {
      return { ok: false, error: 'сеть недоступна' };
    }
  }

  // ---------- датчики: источник, модули, интервал ----------

  async loadSensors(): Promise<SensorsDto | null> {
    try {
      const r = await fetch('/api/sensors');
      if (r.ok) {
        this.sensors = await r.json();
        this.bump();
      }
    } catch { /* оставляем прежнее состояние */ }
    return this.sensors;
  }

  /** Возвращает результат: сервер может отвергнуть значения, и форма должна показать почему. */
  async setSensors(patch: { source?: string; disabled_modules?: string[]; refresh_interval_ms?: number }): Promise<{ ok: boolean; error?: string }> {
    try {
      const r = await fetch('/api/sensors', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(patch)
      });
      const data = await r.json().catch(() => null);
      if (r.ok) {
        this.sensors = data as SensorsDto;
        this.bump();
        return { ok: true };
      }
      return { ok: false, error: (data as { error?: string } | null)?.error ?? 'не удалось сохранить' };
    } catch {
      return { ok: false, error: 'сеть недоступна' };
    }
  }

}

function shortDriveLabel(model: string): string {
  const cleaned = model.replace(/\s+/g, ' ').trim();
  return cleaned.length > 28 ? cleaned.slice(0, 28) + '…' : cleaned;
}

export { maxCap, trimKey };
export const store = new MonitorStore();
