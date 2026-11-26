export interface Palette {
  bg: string; panel: string; border: string; text: string; textDim: string;
  accent: string; grid: string; zero: string; line: string;
  green: string; red: string; amber: string;
  hover: string; tooltipBg: string; tooltipBorder: string;
}

const KEYS = [
  'bg','panel','border','text','textDim','accent','grid','zero','line',
  'green','red','amber','hover','tooltipBg','tooltipBorder',
] as const;

export function readPalette(root: HTMLElement = document.documentElement): Palette {
  const cs = getComputedStyle(root);
  const p: Record<string, string> = {};
  for (const k of KEYS) p[k] = cs.getPropertyValue(`--c-${k}`).trim() || '#888';
  return p as unknown as Palette;
}

export type Theme = 'dark' | 'light';
const THEME_KEY = 'hack.theme.v1';
export const getStoredTheme = (): Theme => (localStorage.getItem(THEME_KEY) as Theme) || 'dark';
export const applyTheme = (t: Theme): void => {
  document.documentElement.dataset.theme = t;
  localStorage.setItem(THEME_KEY, t);
};