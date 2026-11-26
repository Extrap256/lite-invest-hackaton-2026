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
const chips = $<HTMLDivElement>('chips');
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

// --- сессии: до 4 инструментов, у каждого своя пара виджетов ---
const MAX_SECURITIES = 4;
type WidgetType = 'ofi' | 'pressure';
const TYPES: WidgetType[] = ['ofi', 'pressure'];
const TITLES: Record<WidgetType, string> = {
  ofi: 'Order Flow Imbalance',
  pressure: 'Order Book Pressure',
};

interface Session {
  id: string;
  widgets: Record<WidgetType, Widget>;
  tiles: Record<WidgetType, HTMLElement>;
  pending: { book?: OrderBookEvent; ofi?: OfiEvent; pressure?: PressureEvent };
  status: StatusEvent | null;
}
const sessions = new Map<string, Session>();
let order: string[] = [];
let started = false;

let connState: ConnectionState = 'reconnecting';
let globalStatus: StatusEvent | null = null;
let lastError: string | null = null;
let flashMsg: string | null = null;
let flashTimer = 0;

// --- тема ---
applyTheme(getStoredTheme());
themeBtn.addEventListener('click', () => {
  applyTheme(document.documentElement.dataset.theme === 'light' ? 'dark' : 'light');
});

// --- раскладка (проценты, localStorage) ---
type TileSpec = { l: number; t: number; w: number; h: number; visible: boolean };
type Layout = Record<string, TileSpec>;
const LAYOUT_KEY = 'hack.layout.v2';
const SEC_KEY = 'hack.securities.v1';
const TYPES_KEY = 'hack.types.v1';
const tileKey = (id: string, t: WidgetType) => `${id}|${t}`;

let typeVisible: Record<WidgetType, boolean> = { ofi: true, pressure: true };
try {
  const raw = localStorage.getItem(TYPES_KEY);
  if (raw) typeVisible = { ...typeVisible, ...(JSON.parse(raw) as Partial<Record<WidgetType, boolean>>) };
} catch { /* повреждённое хранилище — дефолт */ }

let layout: Layout = {};
try {
  const raw = localStorage.getItem(LAYOUT_KEY);
  if (raw) layout = JSON.parse(raw) as Layout;
} catch { layout = {}; }

function defaultLayout(): Layout {
  const L: Layout = {};
  const n = Math.max(1, order.length);
  const h = 100 / n;
  order.forEach((id, i) => {
    for (const t of TYPES) {
      L[tileKey(id, t)] = {
        l: t === 'ofi' ? 0.5 : 50.5,
        t: i * h + 0.5,
        w: 49,
        h: h - 1,
        visible: typeVisible[t],
      };
    }
  });
  return L;
}
function saveLayout(): void { localStorage.setItem(LAYOUT_KEY, JSON.stringify(layout)); }
function saveTypes(): void { localStorage.setItem(TYPES_KEY, JSON.stringify(typeVisible)); }
function saveOrder(): void { localStorage.setItem(SEC_KEY, JSON.stringify(order)); }
function fillMissingLayout(): void {
  const def = defaultLayout();
  for (const k of Object.keys(def)) if (!layout[k]) layout[k] = def[k];
}
function recomputeLayout(): void { layout = defaultLayout(); applyLayout(); saveLayout(); }

let zTop = 10;
function applyLayout(): void {
  for (const s of sessions.values()) {
    for (const t of TYPES) {
      const spec = layout[tileKey(s.id, t)];
      if (!spec) continue;
      const tile = s.tiles[t];
      tile.style.left = `${spec.l}%`;
      tile.style.top = `${spec.t}%`;
      tile.style.width = `${spec.w}%`;
      tile.style.height = `${spec.h}%`;
      tile.classList.toggle('hidden', !spec.visible);
    }
  }
  showOfi.checked = typeVisible.ofi;
  showPressure.checked = typeVisible.pressure;
}

// --- drag / resize за любой угол ---
function makeDraggable(k: string, head: HTMLElement, tile: HTMLElement): void {
  head.addEventListener('pointerdown', (e) => {
    if ((e.target as HTMLElement).closest('.tile-resize')) return;
    e.preventDefault();
    head.setPointerCapture(e.pointerId);
    tile.style.zIndex = String(++zTop);
    const rect = board.getBoundingClientRect();
    const startL = layout[k].l, startT = layout[k].t;
    const startX = e.clientX, startY = e.clientY;
    const pxPerPctX = rect.width / 100, pxPerPctY = rect.height / 100;
    const move = (ev: PointerEvent) => {
      const dl = (ev.clientX - startX) / pxPerPctX;
      const dt = (ev.clientY - startY) / pxPerPctY;
      layout[k].l = Math.max(0, Math.min(100 - layout[k].w, startL + dl));
      layout[k].t = Math.max(0, Math.min(100 - layout[k].h, startT + dt));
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
  head.addEventListener('dblclick', recomputeLayout);
}

const MIN_W = 20, MIN_H = 20;
type Corner = 'nw' | 'ne' | 'sw' | 'se';
function makeResizable(k: string, handle: HTMLElement, tile: HTMLElement, corner: Corner): void {
  handle.addEventListener('pointerdown', (e) => {
    e.preventDefault(); e.stopPropagation();
    handle.setPointerCapture(e.pointerId);
    tile.style.zIndex = String(++zTop);
    const rect = board.getBoundingClientRect();
    const pxX = rect.width / 100, pxY = rect.height / 100;
    const s = { ...layout[k] };
    const startX = e.clientX, startY = e.clientY;
    const left = corner === 'nw' || corner === 'sw';
    const top = corner === 'nw' || corner === 'ne';
    const move = (ev: PointerEvent) => {
      const dx = (ev.clientX - startX) / pxX;
      const dy = (ev.clientY - startY) / pxY;
      let l: number, t: number, w: number, h: number;
      if (left) { w = Math.max(MIN_W, Math.min(s.l + s.w, s.w - dx)); l = s.l + s.w - w; }
      else { w = Math.max(MIN_W, Math.min(100 - s.l, s.w + dx)); l = s.l; }
      if (top) { h = Math.max(MIN_H, Math.min(s.t + s.h, s.h - dy)); t = s.t + s.h - h; }
      else { h = Math.max(MIN_H, Math.min(100 - s.t, s.h + dy)); t = s.t; }
      layout[k] = { ...layout[k], l, t, w, h };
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

function makeTile(id: string, t: WidgetType): HTMLElement {
  const tile = document.createElement('section');
  tile.className = 'tile';
  tile.dataset.widget = t;
  const head = document.createElement('div');
  head.className = 'tile-head';
  head.dataset.drag = '';
  const title = document.createElement('span');
  title.textContent = TITLES[t];
  const sec = document.createElement('span');
  sec.className = 'tile-sec';
  sec.textContent = id;
  const hint = document.createElement('span');
  hint.className = 'tile-hint';
  hint.textContent = 'drag · dblclick = reset';
  head.append(title, sec, hint);
  const body = document.createElement('div');
  body.className = 'tile-body';
  const slot = document.createElement('div');
  slot.className = 'slot';
  body.appendChild(slot);
  tile.append(head, body);
  board.appendChild(tile);
  const k = tileKey(id, t);
  makeDraggable(k, head, tile);
  for (const corner of ['nw', 'ne', 'sw', 'se'] as Corner[]) {
    const h = document.createElement('div');
    h.className = 'tile-resize';
    h.dataset.corner = corner;
    h.title = 'Потяни, чтобы изменить размер';
    tile.appendChild(h);
    makeResizable(k, h, tile, corner);
  }
  return tile;
}

// --- добавление / удаление инструмента ---
function addSecurity(id: string, resetLayout = true): void {
  if (sessions.has(id)) { flash(`Инструмент ${id} уже на доске`); return; }
  if (order.length >= MAX_SECURITIES) { flash(`Лимит: ${MAX_SECURITIES} инструмента одновременно`); return; }
  const tiles = { ofi: makeTile(id, 'ofi'), pressure: makeTile(id, 'pressure') } as Record<WidgetType, HTMLElement>;
  const widgets = { ofi: createOfiWidget(api), pressure: createPressureWidget(api) } as Record<WidgetType, Widget>;
  for (const t of TYPES) {
    widgets[t].mount(tiles[t].querySelector<HTMLElement>('.slot')!);
    widgets[t].onSecurityChanged?.(id);
  }
  sessions.set(id, { id, widgets, tiles, pending: {}, status: null });
  order.push(id);
  if (resetLayout) recomputeLayout();
  saveOrder(); renderChips();
  if (started) client.subscribe(id).catch(e => { lastError = String(e); renderStatus(); });
}

function removeSecurity(id: string): void {
  const s = sessions.get(id);
  if (!s) return;
  sessions.delete(id);
  order = order.filter(x => x !== id);
  for (const t of TYPES) {
    s.widgets[t].dispose?.();
    s.tiles[t].remove();
    delete layout[tileKey(id, t)];
  }
  if (started) client.unsubscribe(id).catch(() => { /* соединение уже мертво */ });
  recomputeLayout();
  saveOrder(); renderChips(); renderStatus();
}

function renderChips(): void {
  chips.replaceChildren(...order.map(id => {
    const chip = document.createElement('span');
    chip.className = 'chip';
    const label = document.createElement('b');
    label.textContent = id;
    const x = document.createElement('button');
    x.type = 'button';
    x.title = `Убрать ${id}`;
    x.textContent = '✕';
    x.addEventListener('click', () => removeSecurity(id));
    chip.append(label, x);
    return chip;
  }));
}

function flash(msg: string): void {
  flashMsg = msg;
  window.clearTimeout(flashTimer);
  flashTimer = window.setTimeout(() => { flashMsg = null; renderStatus(); }, 2600);
  renderStatus();
}

// --- статус: худшее состояние среди соединения и всех бумаг ---
const RANK: Record<ConnectionState, number> = { live: 0, reconnecting: 1, error: 2 };
function renderStatus(): void {
  let state: ConnectionState = connState;
  const candidates: (StatusEvent | null)[] = [globalStatus, ...[...sessions.values()].map(s => s.status)];
  for (const c of candidates) if (c && RANK[c.state] > RANK[state]) state = c.state;
  pill.textContent = state.toUpperCase();
  pill.dataset.state = state;
  let message = flashMsg ?? lastError;
  if (!message && state === 'error') {
    message = globalStatus?.message
      ?? [...sessions.values()].find(s => s.status?.state === 'error')?.status?.message
      ?? 'Соединение потеряно';
  }
  banner.textContent = message ?? '';
  banner.hidden = !message;
  banner.dataset.kind = flashMsg ? 'notice' : 'error';
}

function sessionFor(id: string): Session | undefined {
  return sessions.get(id) ?? [...sessions.values()].find(s => s.id.toUpperCase() === id.toUpperCase());
}

// --- данные: одно соединение, подписки на все бумаги доски ---
const client = new MarketClient(baseUrl, {
  onOrderBook: e => { const s = sessionFor(e.securityId); if (s) s.pending.book = e; },
  onOfi: e => { const s = sessionFor(e.securityId); if (s) s.pending.ofi = e; },
  onPressure: e => { const s = sessionFor(e.securityId); if (s) s.pending.pressure = e; },
  onStatus: e => {
    if (e.securityId === null) {
      globalStatus = e;
      for (const s of sessions.values()) for (const t of TYPES) s.widgets[t].onStatus?.(e);
    } else {
      const s = sessionFor(e.securityId);
      if (s) {
        s.status = e;
        for (const t of TYPES) s.widgets[t].onStatus?.(e);
      }
    }
    if (e.state === 'live') lastError = null;
    renderStatus();
  },
  onConnection: st => { connState = st; if (st === 'live') lastError = null; renderStatus(); },
});

// события копятся в буфере сессии и раздаются её виджетам раз в кадр (правило rAF)
function frame(): void {
  for (const s of sessions.values()) {
    const { book, ofi, pressure } = s.pending;
    if (book || ofi || pressure) {
      s.pending.book = s.pending.ofi = s.pending.pressure = undefined;
      for (const t of TYPES) {
        const w = s.widgets[t];
        if (book) w.onOrderBook?.(book);
        if (ofi) w.onOfi?.(ofi);
        if (pressure) w.onPressure?.(pressure);
      }
    }
  }
  requestAnimationFrame(frame);
}
requestAnimationFrame(frame);

// --- панель: поиск-добавление, чекбоксы типов, сброс, справка ---
function renderList(items: SecurityDto[]): void {
  list.replaceChildren(...items.map(s => {
    const b = document.createElement('button'); b.type = 'button';
    const id = document.createElement('b'); id.textContent = s.id;
    const name = document.createElement('span'); name.textContent = s.name;
    b.append(id, name);
    b.addEventListener('click', () => {
      input.value = ''; list.hidden = true;
      addSecurity(s.id);
    });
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

function setTypeVisible(t: WidgetType, v: boolean): void {
  typeVisible[t] = v;
  for (const id of order) {
    const k = tileKey(id, t);
    if (layout[k]) layout[k].visible = v;
  }
  applyLayout(); saveLayout(); saveTypes();
}
showOfi.addEventListener('change', () => setTypeVisible('ofi', showOfi.checked));
showPressure.addEventListener('change', () => setTypeVisible('pressure', showPressure.checked));
resetBtn.addEventListener('click', recomputeLayout);
helpBtn.addEventListener('click', () => helpDialog.showModal());

// --- старт: восстанавливаем набор бумаг, затем соединение и подписки ---
async function main(): Promise<void> {
  let restored: string[] = [];
  try {
    const raw = localStorage.getItem(SEC_KEY);
    if (raw) restored = (JSON.parse(raw) as unknown[]).filter((x): x is string => typeof x === 'string');
  } catch { restored = []; }
  restored = [...new Set(restored)].slice(0, MAX_SECURITIES);
  if (!restored.length) restored = ['SBER@TQBR'];
  for (const id of restored) addSecurity(id, false);
  fillMissingLayout(); applyLayout(); saveLayout();
  try {
    await client.start();
    started = true;
    connState = 'live';
    for (const id of order) {
      try { await client.subscribe(id); } catch (e) { lastError = String(e); }
    }
  } catch (e) {
    connState = 'error';
    lastError = `Бек недоступен: ${String(e)}`;
  }
  renderStatus();
}
void main();