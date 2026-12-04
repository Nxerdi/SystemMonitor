export interface RangeCfg {
  warning: number;
  critical: number;
}

export interface Thresholds {
  temperature: RangeCfg;
  load: RangeCfg;
  fanStalledRpm: number;
}

export interface AppConfigDto {
  thresholds: Thresholds;
  dashboard: { title: string; default_window_minutes: number; tab_sort?: string };
  server: { port: number };
  collector: { refresh_interval_ms: number; source: string };
  tabs?: { id: string; name: string; kind: string; online: boolean }[];
  elevated: boolean;
  game_mode?: GameModeDto;
  overlay?: OverlayDto;
  version?: string;
  lib_version?: string;
  /** ОС, на которой работает backend: интерфейс прячет разделы, которых на ней нет. Нет поля — старый backend (Windows). */
  platform?: Platform;
  debug: boolean;
}

export type Platform = 'windows' | 'linux';

export interface PerCoreInfo {
  name: string;
  core_type: 'p' | 'e' | 'generic';
  load?: number | null;
  clock?: number | null;
}

export interface CpuSnapshot {
  name?: string;
  load?: number | null;
  temperature?: number | null;
  power?: number | null;
  voltage?: number | null;
  clock?: number | null;
  clock_max?: number | null;
  p_core_load?: number | null;
  e_core_load?: number | null;
  p_count?: number | null;
  e_count?: number | null;
  threads?: number;
  per_core?: PerCoreInfo[];
}

export interface GpuSnapshot {
  index: number;
  id: string;
  name: string;
  vendor: string;
  discrete: boolean;
  temperature?: number | null;
  hotspot?: number | null;
  load?: number | null;
  core_clock?: number | null;
  memory_clock?: number | null;
  memory_load?: number | null;
  memory_used_gb?: number | null;
  memory_total_gb?: number | null;
  power?: number | null;
  fan_rpm?: number | null;
}

export interface MemorySnapshot {
  load?: number | null;
  used_gb?: number | null;
  available_gb?: number | null;
  total_gb?: number | null;
}

export interface StorageSnapshot {
  id: string;
  model: string;
  media: string;
  temperature?: number | null;
  health_pct?: number | null;
  activity_pct?: number | null;
  read_activity_pct?: number | null;
  write_activity_pct?: number | null;
  read_rate_bytes_sec?: number | null;
  write_rate_bytes_sec?: number | null;
}

export interface FanSnapshot {
  id: string;
  name: string;
  context: string;
  rpm?: number | null;
}

export interface SystemSnapshot {
  timestamp: number;
  source: string;
  elevated: boolean;
  /** false — источник вкладки недоступен (remote не отвечает) */
  online?: boolean;
  cpu?: CpuSnapshot | null;
  gpus: GpuSnapshot[];
  gpu?: GpuSnapshot | null;
  memory?: MemorySnapshot | null;
  storage: StorageSnapshot[];
  network: NetworkSnapshot[];
  fans: FanSnapshot[];
}

export interface HistorySeriesDto {
  key: string;
  unit: string;
  points: [number, number | null][];
}

export type HelloMsg = {
  type: 'hello';
  config: AppConfigDto;
  snapshot: SystemSnapshot;
  history: HistorySeriesDto[];
};

export type TickMsg = { type: 'tick'; snapshot: SystemSnapshot };

export interface DebugSensorRow {
  hardware: string;
  hardware_type: string;
  subhardware: string;
  name: string;
  type: string;
  value: number | null;
  unit: string;
  identifier: string;
}

export interface SmartAttributeDto {
  id: number;
  name: string;
  value: number;
  worst: number;
  threshold?: number | null;
  raw: number;
  raw_text: string;
  critical: boolean;
  ok?: boolean | null;
}

export interface SmartSensorDto {
  name: string;
  type: string;
  value?: number | null;
  unit: string;
}

export interface SmartReportDto {
  disk_id: string;
  model: string;
  media: string;
  serial?: string | null;
  drive_index?: number | null;
  /** 'wmi-ata' — полная таблица атрибутов, 'sensors' — только сенсоры, 'none' — нет данных */
  source: string;
  full_smart_available: boolean;
  predict_failure?: boolean | null;
  temperature?: number | null;
  health_pct?: number | null;
  power_on_hours?: number | null;
  note?: string | null;
  collected_at: number;
  attributes: SmartAttributeDto[];
  sensors: SmartSensorDto[];
}

export interface OsTweaksDto {
  supported: boolean;
  sys_main_status?: string | null;
  sys_main_start_type?: string | null;
  memory_compression_enabled?: boolean | null;
  pagefile_automatic?: boolean | null;
  pagefile_size_mb?: number | null;
  large_system_cache?: boolean | null;
  hibernation_enabled?: boolean | null;
  collected_at: number;
}

export interface NetworkSnapshot {
  id: string;
  name: string;
  /** 'Ethernet' | 'Wi-Fi' | 'WWAN' | ... — пусто, если источник не сообщил */
  kind: string;
  /** null — состояние линка неизвестно (удалённая вкладка) */
  up?: boolean | null;
  upload_bytes_sec?: number | null;
  download_bytes_sec?: number | null;
  uploaded_gb?: number | null;
  downloaded_gb?: number | null;
  utilization_pct?: number | null;
  link_speed_bps?: number | null;
}

export interface AlertRuleDto {
  id: string;
  enabled: boolean;
  name: string;
  /** 'local' | id удалённой вкладки | '*' — любая */
  tab: string;
  metric: string;
  condition: 'above' | 'below';
  threshold: number;
  for_seconds: number;
  hysteresis: number;
  sound: boolean;
  sound_file: string;
  notify: boolean;
  repeat_seconds: number;
  /** тревога по этому правилу горит прямо сейчас */
  active: boolean;
}

export interface AlertEventDto {
  id?: number;
  rule_id: string;
  name: string;
  tab: string;
  tab_name: string;
  metric: string;
  metric_label: string;
  unit: string;
  condition: 'above' | 'below';
  threshold: number;
  value?: number | null;
  state: 'fired' | 'repeat' | 'cleared';
  timestamp: number;
  notify: boolean;
  text: string;
}

/** метрика, доступная для правила на этой вкладке */
export interface MetricInfoDto {
  key: string;
  label: string;
  unit: string;
  value?: number | null;
}

export interface AlertsDto {
  enabled: boolean;
  sound: boolean;
  sound_supported: boolean;
  tab: string;
  rules: AlertRuleDto[];
  active: AlertEventDto[];
  events: AlertEventDto[];
  metrics: MetricInfoDto[];
}

export interface GameModeDto {
  /** следить за списком процессов автоматически */
  enabled: boolean;
  /** 'driver' — выгрузить источник с драйвером, 'pause' — остановить сбор, 'off' — ничего */
  action: 'driver' | 'pause' | 'off';
  poll_seconds: number;
  processes: string[];
  /** режим включён прямо сейчас */
  active: boolean;
  /** что его включило: имя процесса или 'manual' */
  trigger?: string | null;
  manual: boolean;
  driver_suspended: boolean;
  paused: boolean;
  /** какой источник работает сейчас */
  source: string;
}

export interface AutostartDto {
  supported: boolean;
  enabled: boolean;
  /** 'task' | 'registry' (Windows), 'desktop' (Linux), 'none' */
  mode: string;
  path?: string | null;
  exe_path: string;
  /** false — автозапуск включён, но указывает на другое место, чем текущий exe */
  path_matches?: boolean;
}

export interface OverlayMonitorDto {
  id: string;
  name: string;
  width: number;
  height: number;
  primary: boolean;
}

export interface OverlayDto {
  /** Модификаторы через "+" и одна клавиша; F1–F24 допустимы без модификаторов. */
  hotkey: string;
  hotkey_registered?: boolean | null;
  hotkey_error?: number;
  /** 'always' — всегда, 'game-only' — только пока активен игровой режим, 'off' — выключено */
  display_mode: 'always' | 'game-only' | 'off';
  /** видно ли окно прямо сейчас по факту текущего режима (не то же самое, что режим редактирования) */
  visible_now: boolean;
  monitor: string;
  monitors: OverlayMonitorDto[];
}

export interface SensorsModuleDto {
  id: string;
  title: string;
  /** idle — источник pawn сейчас не запущен, остальное — состояние модуля в запущенном источнике */
  status: 'active' | 'not_applicable' | 'disabled' | 'failed' | 'pending' | 'idle';
  detail: string;
  sensors: number;
  /** false — пользователь отключил модуль в настройках */
  enabled: boolean;
}

export interface SensorsDto {
  /** выбранный в конфиге источник */
  source: string;
  /** источник, который реально работает сейчас (например "native+pawn") */
  running_kind: string;
  /** идёт пересоздание источника после смены настроек */
  reloading: boolean;
  driver_suspended: boolean;
  sources: { id: string; title: string; hint: string }[];
  modules: SensorsModuleDto[];
  pawnio_driver: boolean;
  elevated: boolean;
  refresh_interval_ms: number;
  min_interval_ms: number;
  max_interval_ms: number;
  config_path: string;
  version?: string;
}

/** Найденный при поиске в сети SM-server (ответ POST /api/remotes/scan). */
export interface FoundRemote {
  url: string;
  host: string;
  port: number;
  machine: string;
  server: string;
  version: string;
  /** на сервере включён ключ (токен): без него данные не отдаются */
  auth_required: boolean;
  /** вкладка с таким адресом уже есть */
  added: boolean;
}

export interface ScanResponse {
  ok: boolean;
  /** сколько адресов опрошено */
  scanned: number;
  /** просмотренные сети, например "192.168.2.0/24" */
  ranges: string[];
  found: FoundRemote[];
  /** поиск оборван по времени: список может быть неполным */
  timed_out?: boolean;
  error: string | null;
}
