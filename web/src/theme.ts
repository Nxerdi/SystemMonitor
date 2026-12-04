export type ThemeName =
  | 'midnight' | 'light' | 'retro' | 'nord' | 'solar' | 'matrix' | 'contrast'
  | 'tokyo' | 'dracula' | 'gruvbox' | 'carbon' | 'paper' | 'liquid-glass' | 'liquid-glass-dark';

export const THEMES: { id: ThemeName; label: string; hint: string }[] = [
  { id: 'midnight', label: 'Midnight', hint: 'тёмно-синяя база' },
  { id: 'nord', label: 'Nord', hint: 'приглушённая сине-серая' },
  { id: 'tokyo', label: 'Tokyo', hint: 'ночной индиго, мягкие акценты' },
  { id: 'dracula', label: 'Dracula', hint: 'фиолетовая классика' },
  { id: 'gruvbox', label: 'Gruvbox', hint: 'тёплая землистая' },
  { id: 'carbon', label: 'Carbon', hint: 'графит, цвет только в данных' },
  { id: 'light', label: 'Light', hint: 'светлая база' },
  { id: 'liquid-glass', label: 'Liquid Glass', hint: 'стеклянная навигация, светлые карточки' },
  { id: 'liquid-glass-dark', label: 'Liquid Glass Dark', hint: 'стеклянная навигация, тёмные карточки' },
  { id: 'solar', label: 'Solar', hint: 'тёплая светлая' },
  { id: 'paper', label: 'Paper', hint: 'бумага и типографская краска' },
  { id: 'retro', label: 'Retro', hint: 'неон + сканлайны' },
  { id: 'matrix', label: 'Matrix', hint: 'чёрно-зелёный терминал' },
  { id: 'contrast', label: 'Contrast', hint: 'высококонтрастная (a11y)' }
];

const LIGHT_BASED: readonly ThemeName[] = ['light', 'liquid-glass', 'solar', 'paper'];

export function isLightBase(t: ThemeName): boolean {
  return LIGHT_BASED.includes(t);
}

const LS_THEME = 'sm.theme';
const LS_PALETTE = 'sm.palette';

export interface PaletteDef {
  id: string;
  label: string;
  /** series colors for dark bases; [0] is the accent */
  dark: string[];
  /** series colors for light bases; [0] is the accent */
  light: string[];
}

export const PALETTES: PaletteDef[] = [
  {
    id: 'cyan', label: 'Cyan',
    dark: ['#22d3ee', '#a78bfa', '#fbbf24', '#f87171', '#34d399', '#60a5fa', '#f472b6', '#4ade80', '#fb923c'],
    light: ['#0891b2', '#7c3aed', '#b45309', '#dc2626', '#059669', '#2563eb', '#db2777', '#16a34a', '#ea580c']
  },
  {
    id: 'blue', label: 'Blue',
    dark: ['#60a5fa', '#38bdf8', '#818cf8', '#22d3ee', '#a78bfa', '#34d399', '#fbbf24', '#f87171', '#f472b6'],
    light: ['#2563eb', '#0284c7', '#4f46e5', '#0891b2', '#7c3aed', '#059669', '#b45309', '#dc2626', '#db2777']
  },
  {
    id: 'violet', label: 'Violet',
    dark: ['#a78bfa', '#22d3ee', '#f472b6', '#fbbf24', '#34d399', '#60a5fa', '#fb923c', '#f87171', '#c084fc'],
    light: ['#7c3aed', '#0891b2', '#db2777', '#b45309', '#059669', '#2563eb', '#ea580c', '#dc2626', '#9333ea']
  },
  {
    id: 'green', label: 'Green',
    dark: ['#34d399', '#22d3ee', '#a78bfa', '#fbbf24', '#4ade80', '#f87171', '#60a5fa', '#2dd4bf', '#f472b6'],
    light: ['#059669', '#0891b2', '#7c3aed', '#b45309', '#16a34a', '#dc2626', '#2563eb', '#0d9488', '#db2777']
  },
  {
    id: 'amber', label: 'Amber',
    dark: ['#fbbf24', '#fb923c', '#facc15', '#f87171', '#34d399', '#60a5fa', '#a78bfa', '#f472b6', '#fde047'],
    light: ['#b45309', '#ea580c', '#ca8a04', '#dc2626', '#059669', '#2563eb', '#7c3aed', '#db2777', '#a16207']
  },
  {
    id: 'rose', label: 'Rose',
    dark: ['#f472b6', '#fb7185', '#e879f9', '#a78bfa', '#22d3ee', '#fbbf24', '#34d399', '#60a5fa', '#fb923c'],
    light: ['#db2777', '#e11d48', '#a21caf', '#7c3aed', '#0891b2', '#b45309', '#059669', '#2563eb', '#ea580c']
  },
  {
    id: 'orange', label: 'Orange',
    dark: ['#fb923c', '#fbbf24', '#f97316', '#f87171', '#facc15', '#34d399', '#22d3ee', '#a78bfa', '#f472b6'],
    light: ['#ea580c', '#b45309', '#c2410c', '#dc2626', '#a16207', '#059669', '#0891b2', '#7c3aed', '#be185d']
  },
  {
    id: 'neon', label: 'Neon',
    dark: ['#00ff9d', '#ff3864', '#ffd23f', '#7f8cff', '#00d9ff', '#ff9d00', '#c7ff00', '#ff00c8', '#7dffa8'],
    light: ['#009663', '#d81b60', '#a98600', '#5566e0', '#0092b8', '#c46a00', '#7a9900', '#cc00a0', '#00b25a']
  }
];

/** fallback palette when sm.palette is not set, per theme */
export const DEFAULT_PALETTE: Record<ThemeName, string> = {
  midnight: 'cyan',
  nord: 'blue',
  tokyo: 'blue',
  dracula: 'violet',
  gruvbox: 'amber',
  carbon: 'cyan',
  light: 'cyan',
  'liquid-glass': 'blue',
  'liquid-glass-dark': 'blue',
  solar: 'amber',
  paper: 'orange',
  retro: 'neon',
  matrix: 'green',
  contrast: 'amber'
};

/**
 * Пара цветов для плитки в пикере тем: фон и характерный цвет.
 * Живёт рядом с самими темами, а не в шапке: добавляя тему, всё правишь в одном
 * месте, и тип Record не даст забыть про плитку.
 */
export const THEME_PREVIEW: Record<ThemeName, [string, string]> = {
  midnight: ['#0b0e14', '#22d3ee'],
  nord: ['#2e3440', '#88c0d0'],
  tokyo: ['#1a1b26', '#7aa2f7'],
  dracula: ['#282a36', '#bd93f9'],
  gruvbox: ['#282828', '#fabd2f'],
  carbon: ['#151517', '#9aa0a6'],
  light: ['#ffffff', '#0891b2'],
  'liquid-glass': ['#d9e6fb', '#2563eb'],
  'liquid-glass-dark': ['#151e32', '#60a5fa'],
  solar: ['#fdf6e3', '#b58900'],
  paper: ['#f4f1ea', '#a15c07'],
  retro: ['#14102b', '#00ff9d'],
  matrix: ['#04140a', '#00ff41'],
  contrast: ['#000000', '#ffd400']
};

let activePaletteOverride: string | null = null;

function resolvePalette(theme: ThemeName, override: string | null): PaletteDef {
  const wanted = override ?? DEFAULT_PALETTE[theme] ?? 'cyan';
  return PALETTES.find(p => p.id === wanted) ?? PALETTES[0];
}

/** applies --accent for the current theme+palette combo (inline style wins over CSS) */
function applyAccent(theme: ThemeName) {
  const p = resolvePalette(theme, activePaletteOverride);
  const colors = isLightBase(theme) ? p.light : p.dark;
  document.documentElement.style.setProperty('--accent', colors[0]);
}

function emit() {
  window.dispatchEvent(new Event('sm-theme'));
}

/** Значение из localStorage может быть устаревшим или чужим: неизвестная тема роняла бы интерфейс (UPLOT_THEMES[…] = undefined). */
export function normalizeTheme(raw: string | null | undefined): ThemeName {
  if (raw != null && THEMES.some(t => t.id === raw)) return raw as ThemeName;
  return 'midnight';
}

export function initTheme(): ThemeName {
  // localStorage может бросать исключения (приватный режим, заблокированное хранилище)
  let raw: string | null = null;
  try { raw = localStorage.getItem(LS_THEME); } catch { /* тема по умолчанию */ }
  const saved = normalizeTheme(raw);
  document.documentElement.dataset.theme = saved;
  try { activePaletteOverride = localStorage.getItem(LS_PALETTE); } catch { activePaletteOverride = null; }
  applyAccent(saved);
  return saved;
}

export function currentTheme(): ThemeName {
  return (document.documentElement.dataset.theme as ThemeName) || 'midnight';
}

export function setTheme(t: ThemeName) {
  document.documentElement.dataset.theme = t;
  try { localStorage.setItem(LS_THEME, t); } catch { /* не сохранится — не страшно */ }
  applyAccent(t);
  emit();
}

/** null resets to the theme's default palette */
export function setPalette(id: string | null) {
  activePaletteOverride = id;
  try {
    if (id == null) localStorage.removeItem(LS_PALETTE);
    else localStorage.setItem(LS_PALETTE, id);
  } catch { /* не сохранится — не страшно */ }
  applyAccent(currentTheme());
  emit();
}

export function activePaletteId(): string {
  return resolvePalette(currentTheme(), activePaletteOverride).id;
}

export function paletteColors(): string[] {
  const p = resolvePalette(currentTheme(), activePaletteOverride);
  return isLightBase(currentTheme()) ? p.light : p.dark;
}

/** legacy alias used by ChartCard */
export const palette = paletteColors;

export function onThemeChange(cb: () => void): () => void {
  window.addEventListener('sm-theme', cb);
  return () => window.removeEventListener('sm-theme', cb);
}

export const UPLOT_THEMES: Record<ThemeName, { axis: string; grid: string; tick: string }> = {
  midnight: { axis: '#3b4559', grid: 'rgba(148,163,184,.08)', tick: 'rgba(148,163,184,.15)' },
  nord: { axis: '#4c566a', grid: 'rgba(216,222,233,.07)', tick: 'rgba(216,222,233,.14)' },
  tokyo: { axis: '#414868', grid: 'rgba(122,162,247,.08)', tick: 'rgba(192,202,245,.15)' },
  dracula: { axis: '#6272a4', grid: 'rgba(189,147,249,.09)', tick: 'rgba(248,248,242,.14)' },
  gruvbox: { axis: '#7c6f64', grid: 'rgba(235,219,178,.07)', tick: 'rgba(235,219,178,.15)' },
  carbon: { axis: '#4a4a52', grid: 'rgba(230,230,232,.06)', tick: 'rgba(230,230,232,.13)' },
  paper: { axis: '#a89f8b', grid: 'rgba(47,44,38,.08)', tick: 'rgba(47,44,38,.15)' },
  light: { axis: '#94a3b8', grid: 'rgba(15,23,42,.07)', tick: 'rgba(15,23,42,.12)' },
  'liquid-glass': { axis: '#495b73', grid: 'rgba(47,70,105,.13)', tick: 'rgba(47,70,105,.23)' },
  'liquid-glass-dark': { axis: '#abbdd6', grid: 'rgba(171,189,214,.14)', tick: 'rgba(171,189,214,.25)' },
  solar: { axis: '#93a1a1', grid: 'rgba(88,110,117,.10)', tick: 'rgba(88,110,117,.18)' },
  retro: { axis: '#4b3da0', grid: 'rgba(0,255,157,.07)', tick: 'rgba(0,255,157,.18)' },
  matrix: { axis: '#12874a', grid: 'rgba(0,255,65,.06)', tick: 'rgba(0,255,65,.16)' },
  contrast: { axis: '#ffffff', grid: 'rgba(255,255,255,.22)', tick: 'rgba(255,255,255,.35)' }
};
