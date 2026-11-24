import './style.css';
import {
  Api, MarketClient,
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
$<HTMLSpanElement>('api-url').textContent = baseUrl;

// --- состояние ---
let ofi: OfiEvent | null = null;
let pressure: PressureEvent | null = null;
let connState: ConnectionState = 'reconnecting';
let serverStatus: StatusEvent | null = null;
let lastError: string | null = null;

// события копятся здесь, отдаются виджетам раз в кадр (правило rAF из контракта)
const pending: { book?: OrderBookEvent; ofi?: OfiEvent; pressure?: PressureEvent } = {};

// --- ВРЕМЕННЫЕ заглушки: показывают живые числа, заменяются на widget-ofi / widget-pressure ---
function placeholder(render: () => string): Widget {
  let el: HTMLPreElement | null = null;
  return {
    mount(container) {
      el = document.createElement('pre');
      el.className = 'placeholder';
      el.textContent = 'ожидание данных…';
      container.appendChild(el);
    },
    onOfi() { if (el) el.textContent = render(); },
    onPressure() { if (el) el.textContent = render(); },
    onSecurityChanged() { if (el) el.textContent = 'ожидание данных…'; },
  };
}

const widgets: Widget[] = [
  placeholder(() => ofi
    ? `окно:      ${ofi.windowSeconds} с\nwindowSum: ${ofi.windowSum.toFixed(0)}\nпоследний: ${ofi.currentImbalance.toFixed(0)}\nbuy:       ${ofi.buyVolume.toFixed(0)}\nsell:      ${ofi.sellVolume.toFixed(0)}`
    : 'ожидание данных…'),
  placeholder(() => pressure
    ? `ratio: ${(pressure.ratio * 100).toFixed(1)} %\nbid:   ${pressure.bidVolume.toFixed(0)}\nask:   ${pressure.askVolume.toFixed(0)}\nточек истории: ${pressure.history.length}`
    : 'ожидание данных…'),
];

widgets[0].mount($<HTMLDivElement>('widget-ofi'));
widgets[1].mount($<HTMLDivElement>('widget-pressure'));

// --- статус ---
function renderStatus(): void {
  const state = connState !== 'live' ? connState : (serverStatus?.state ?? 'reconnecting');
  pill.textContent = state.toUpperCase();
  pill.dataset.state = state;
  const message = lastError ?? (state === 'error' ? serverStatus?.message : null);
  banner.textContent = message ?? '';
  banner.hidden = !message;
}

// --- данные ---
const client = new MarketClient(baseUrl, {
  onOrderBook: e => { pending.book = e; },
  onOfi: e => { pending.ofi = e; },
  onPressure: e => { pending.pressure = e; },
  onStatus: e => { serverStatus = e; if (e.state === 'live') lastError = null; renderStatus(); for (const w of widgets) w.onStatus?.(e); },
  onConnection: s => { connState = s; if (s === 'live') lastError = null; renderStatus(); },
});

function frame(): void {
  const { book, ofi: o, pressure: p } = pending;
  if (book || o || p) {
    pending.book = pending.ofi = pending.pressure = undefined;
    if (o) ofi = o;
    if (p) pressure = p;
    for (const w of widgets) {
      if (book) w.onOrderBook?.(book);
      if (o) w.onOfi?.(o);
      if (p) w.onPressure?.(p);
    }
  }
  requestAnimationFrame(frame);
}
requestAnimationFrame(frame);

// --- выбор бумаги ---
async function setSymbol(id: string): Promise<void> {
  currentLabel.textContent = id;
  input.value = '';
  list.hidden = true;
  ofi = pressure = null;
  serverStatus = null;
  pending.book = pending.ofi = pending.pressure = undefined;
  for (const w of widgets) w.onSecurityChanged?.(id);
  try { await client.subscribe(id); }
  catch (e) { lastError = String(e); renderStatus(); }
}

function renderList(items: SecurityDto[]): void {
  list.replaceChildren(...items.map(s => {
    const b = document.createElement('button');
    b.type = 'button';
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

// --- старт ---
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