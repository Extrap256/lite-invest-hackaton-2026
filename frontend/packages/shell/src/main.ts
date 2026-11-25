import { createOfiWidget } from '@hack/widget-ofi';
import { createPressureWidget } from '@hack/widget-pressure';
import './style.css';
import {
  Api, MarketClient, applyTheme, getStoredTheme,
  type Widget, type SecurityDto, type ConnectionState,
  type OrderBookEvent, type OfiEvent, type PressureEvent, type StatusEvent,
} from '@hack/shared';

const baseUrl = (import.meta.env.VITE_API_URL as string | undefined) ?? 'http://localhost:5000';
const api = new Api(baseUrl);

const $ = <T extends HTMLElement>(id: string) => document.getElementById(id) as T;
const input = $<HTMLInputElement>('symbol-input');
const list = $<HTMLDivElement>('symbol-list');
const picker = $<HTMLDivElement>('picker');
const currentLabel = $<HTMLSpanElement>('current-symbol');
const pill = $<HTMLSpanElement>('status-pill');
const banner = $<HTMLDivElement>('banner');
const board = $<HTMLDivElement>('board');
const showOfi = $<HTMLInputElement>('show-ofi');
const showPressure = $<HTMLInputElement>('show-pressure');
const resetBtn = $<HTMLButtonElement>('reset-layout');
const helpBtn = $<HTMLButtonElement>('help-btn');
const themeBtn = $<HTMLButtonElement>('theme-btn');
const helpDialog = $<HTMLDialogElement>('help-dialog');
$<HTMLSpanElement>('api-url').textContent = baseUrl;

let connState: ConnectionState = 'reconnecting';
let serverStatus: StatusEvent | null = null;
let lastError: string | null = null;
const pending: { book?: OrderBookEvent; ofi?: OfiEvent; pressure?: PressureEvent } = {};

const widgets: Record<string, Widget> = {
  ofi: createOfiWidget(api),
  pressure: createPressureWidget(api),
};
widgets.ofi.mount($<HTMLDivElement>('widget-ofi'));
widgets.pressure.mount($<HTMLDivElement>('widget-pressure'));

// --- тема ---
applyTheme(getStoredTheme());
themeBtn.addEventListener('click', () => {
  const cur = document.documentElement.dataset.theme === 'light' ? 'dark' : 'light';
  applyTheme(cur as 'dark' | 'light');
});

// --- раскладка ---
type TileSpec = { l: number; t: number; w: number; h: number };
type Layout = Record<string, TileSpec & { visible: boolean }>;
const LAYOUT_KEY = 'hack.layout.v1';
const DEFAULT_LAYOUT: Layout = {
  ofi:      { l: 0.5, t: 0.5, w: 49, h: 99, visible: true },
  pressure: { l: 50.5, t: 0.5, w: 49, h: 99, visible: true },
};
function loadLayout(): Layout {
  try {
    const raw = localStorage.getItem(LAYOUT_KEY);
    if (!raw) return structuredClone(DEFAULT_LAYOUT);
    const parsed = JSON.parse(raw) as Layout;
    return { ...structuredClone(DEFAULT_LAYOUT), ...parsed };
  } catch { return structuredClone(DEFAULT_LAYOUT); }
}
function saveLayout(): void { localStorage.setItem(LAYOUT_KEY, JSON.stringify(layout)); }

const layout = loadLayout();
const tiles: Record<string, HTMLElement> = {
  ofi: $<HTMLElement>('tile-ofi'),
  pressure: $<HTMLElement>('tile-pressure'),
};

function applyLayout(): void {
  for (const [k, t] of Object.entries(tiles)) {
    const s = layout[k];
    t.style.left = `${s.l}%`; t.style.top = `${s.t}%`;
    t.style.width = `${s.w}%`; t.style.height = `${s.h}%`;
    t.classList.toggle('hidden', !s.visible);
  }
  showOfi.checked = layout.ofi.visible;
  showPressure.checked = layout.pressure.visible;
}
applyLayout();

showOfi.addEventListener('change', () => { layout.ofi.visible = showOfi.checked; applyLayout(); saveLayout(); });
showPressure.addEventListener('change', () => { layout.pressure.visible = showPressure.checked; applyLayout(); saveLayout(); });
resetBtn.addEventListener('click', () => {
  Object.assign(layout, structuredClone(DEFAULT_LAYOUT));
  applyLayout(); saveLayout();
});

// --- drag/resize ---
function makeDraggable(key: string, head: HTMLElement, tile: HTMLElement): void {
  head.addEventListener('pointerdown', (e) => {
    if ((e.target as HTMLElement).closest('[data-resize]')) return;
    e.preventDefault();
    head.setPointerCapture(e.pointerId);
    const rect = board.getBoundingClientRect();
    const startL = layout[key].l, startT = layout[key].t;
    const startX = e.clientX, startY = e.clientY;
    const pxPerPctX = rect.width / 100, pxPerPctY = rect.height / 100;
    const move = (ev: PointerEvent) => {
      const dl = (ev.clientX - startX) / pxPerPctX;
      const dt = (ev.clientY - startY) / pxPerPctY;
      layout[key].l = Math.max(0, Math.min(100 - layout[key].w, startL + dl));
      layout[key].t = Math.max(0, Math.min(100 - layout[key].h, startT + dt));
      applyLayout();
    };
    const up = (ev: PointerEvent) => {
      head.releasePointerCapture(ev.pointerId);
      head.removeEventListener('pointermove', move);
      head.removeEventListener('pointerup', up);
      saveLayout();
    };
    head.addEventListener('pointermove', move);
    head.addEventListener('pointerup', up);
  });
  head.addEventListener('dblclick', () => {
    Object.assign(layout, structuredClone(DEFAULT_LAYOUT));
    applyLayout(); saveLayout();
  });
}
const MIN_W = 20, MIN_H = 20;
type Corner = 'nw' | 'ne' | 'sw' | 'se';

function makeResizable(key: string, handle: HTMLElement, corner: Corner): void {
  handle.addEventListener('pointerdown', (e) => {
    e.preventDefault(); e.stopPropagation();
    handle.setPointerCapture(e.pointerId);
    const rect = board.getBoundingClientRect();
    const pxX = rect.width / 100, pxY = rect.height / 100;
    const s = { ...layout[key] };
    const startX = e.clientX, startY = e.clientY;
    const left = corner === 'nw' || corner === 'sw';
    const top = corner === 'nw' || corner === 'ne';
    const move = (ev: PointerEvent) => {
      const dx = (ev.clientX - startX) / pxX;
      const dy = (ev.clientY - startY) / pxY;
      let l: number, t: number, w: number, h: number;
      if (left) { w = Math.max(MIN_W, Math.min(s.l + s.w, s.w - dx)); l = s.l + s.w - w; }
      else      { w = Math.max(MIN_W, Math.min(100 - s.l, s.w + dx)); l = s.l; }
      if (top)  { h = Math.max(MIN_H, Math.min(s.t + s.h, s.h - dy)); t = s.t + s.h - h; }
      else      { h = Math.max(MIN_H, Math.min(100 - s.t, s.h + dy)); t = s.t; }
      layout[key] = { ...layout[key], l, t, w, h };
      applyLayout();
    };
    const up = (ev: PointerEvent) => {
      handle.releasePointerCapture(ev.pointerId);
      handle.removeEventListener('pointermove', move);
      handle.removeEventListener('pointerup', up);
      saveLayout();
    };
    handle.addEventListener('pointermove', move);
    handle.addEventListener('pointerup', up);
  });
}

for (const [k, tile] of Object.entries(tiles)) {
  makeDraggable(k, tile.querySelector<HTMLElement>('[data-drag]')!, tile);
  for (const corner of ['nw', 'ne', 'sw', 'se'] as Corner[]) {
    const h = document.createElement('div');
    h.className = 'tile-resize';
    h.dataset.corner = corner;
    h.title = 'Потяни, чтобы изменить размер';
    tile.appendChild(h);
    makeResizable(k, h, corner);
  }
}
// --- справка ---
helpBtn.addEventListener('click', () => helpDialog.showModal());

// --- статус ---
function renderStatus(): void {
  const state = connState !== 'live' ? connState : (serverStatus?.state ?? 'reconnecting');
  pill.textContent = state.toUpperCase(); pill.dataset.state = state;
  const message = lastError ?? (state === 'error' ? serverStatus?.message : null);
  banner.textContent = message ?? ''; banner.hidden = !message;
}

const client = new MarketClient(baseUrl, {
  onOrderBook: e => { pending.book = e; },
  onOfi: e => { pending.ofi = e; },
  onPressure: e => { pending.pressure = e; },
  onStatus: e => {
    serverStatus = e; if (e.state === 'live') lastError = null;
    renderStatus();
    for (const w of Object.values(widgets)) w.onStatus?.(e);
  },
  onConnection: s => { connState = s; if (s === 'live') lastError = null; renderStatus(); },
});

function frame(): void {
  const { book, ofi: o, pressure: p } = pending;
  if (book || o || p) {
    pending.book = pending.ofi = pending.pressure = undefined;
    for (const w of Object.values(widgets)) {
      if (book) w.onOrderBook?.(book);
      if (o) w.onOfi?.(o);
      if (p) w.onPressure?.(p);
    }
  }
  requestAnimationFrame(frame);
}
requestAnimationFrame(frame);

async function setSymbol(id: string): Promise<void> {
  currentLabel.textContent = id; input.value = ''; list.hidden = true;
  serverStatus = null;
  pending.book = pending.ofi = pending.pressure = undefined;
  for (const w of Object.values(widgets)) w.onSecurityChanged?.(id);
  try { await client.subscribe(id); }
  catch (e) { lastError = String(e); renderStatus(); }
}
function renderList(items: SecurityDto[]): void {
  list.replaceChildren(...items.map(s => {
    const b = document.createElement('button'); b.type = 'button';
    const id = document.createElement('b'); id.textContent = s.id;
    const name = document.createElement('span'); name.textContent = s.name;
    b.append(id, name);
    b.addEventListener('click', () => void setSymbol(s.id));
    return b;
  }));
  list.hidden = items.length === 0;
}
let searchTimer = 0;
input.addEventListener('input', () => {
  window.clearTimeout(searchTimer);
  searchTimer = window.setTimeout(async () => {
    try { renderList(await api.securities(input.value.trim())); }
    catch (e) { lastError = String(e); renderStatus(); }
  }, 250);
});
document.addEventListener('click', e => { if (!picker.contains(e.target as Node)) list.hidden = true; });

async function main(): Promise<void> {
  try {
    await client.start();
    connState = 'live';
    const items = await api.securities('SBER');
    const first = items.find(s => s.id === 'SBER@TQBR') ?? items[0];
    if (first) await setSymbol(first.id);
    else { lastError = 'Справочник инструментов пуст'; }
  } catch (e) {
    connState = 'error';
    lastError = `Бек недоступен: ${String(e)}`;
  }
  renderStatus();
}
void main();