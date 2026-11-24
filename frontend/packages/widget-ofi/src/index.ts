import type { Api, OfiEvent, StatusEvent, Widget } from '@hack/shared';
import { drawOfiChart, type ChartPoint } from './render';

const RETENTION_SEC = 900; // храним 15 минут
const RANGES = [60, 300, 900] as const;
const nf = new Intl.NumberFormat('ru-RU');

export function createOfiWidget(api: Api): Widget {
  // состояние в замыкании — как в widget-pressure
  let securityId: string | null = null;
  const points = new Map<number, number>(); // epochSec -> windowSum (последнее событие секунды)
  let newestSec = 0;
  let last: OfiEvent | null = null;
  let windowSeconds = 60;
  let hasData = false;
  let rangeSec = 300;
  let hoverX: number | null = null;
  let chartDirty = true, sumDirty = true;
  let fetchSeq = 0; // защита от гонки при смене бумаги
  let raf = 0;
  let disposed = false;

  injectStyles();
  const root = document.createElement('div');
  root.className = 'ow-root';
  root.innerHTML = `
    <div class="ow-head">
      <div class="ow-ranges">
        ${RANGES.map(r => `<button type="button" data-range="${r}">${r / 60}м</button>`).join('')}
      </div>
      <span class="ow-window"></span>
      <span class="ow-status"></span>
    </div>
    <div class="ow-sum">
      <span class="ow-sum-value" data-sign="zero">—</span>
      <span class="ow-sum-label">ожидание данных</span>
    </div>
    <div class="ow-last"></div>
    <div class="ow-flow">
      <span class="ow-buy">BUY —</span>
      <div class="ow-bar"><div class="ow-bar-buy"></div></div>
      <span class="ow-sell">SELL —</span>
    </div>
    <canvas class="ow-chart"></canvas>`;

  const chartCanvas = root.querySelector<HTMLCanvasElement>('.ow-chart')!;
  const sumValueEl = root.querySelector<HTMLSpanElement>('.ow-sum-value')!;
  const sumLabelEl = root.querySelector<HTMLSpanElement>('.ow-sum-label')!;
  const lastEl = root.querySelector<HTMLDivElement>('.ow-last')!;
  const buyEl = root.querySelector<HTMLSpanElement>('.ow-buy')!;
  const sellEl = root.querySelector<HTMLSpanElement>('.ow-sell')!;
  const barEl = root.querySelector<HTMLDivElement>('.ow-bar-buy')!;
  const windowEl = root.querySelector<HTMLSpanElement>('.ow-window')!;
  const statusEl = root.querySelector<HTMLSpanElement>('.ow-status')!;
  const rangeButtons = [...root.querySelectorAll<HTMLButtonElement>('.ow-ranges button')];

  for (const b of rangeButtons) {
    b.addEventListener('click', () => {
      rangeSec = Number(b.dataset.range);
      updateRangeButtons();
      chartDirty = true;
    });
  }
  chartCanvas.addEventListener('mousemove', e => { hoverX = e.offsetX; chartDirty = true; });
  chartCanvas.addEventListener('mouseleave', () => { hoverX = null; chartDirty = true; });

  const ro = new ResizeObserver(() => { chartDirty = true; });

  function updateRangeButtons(): void {
    for (const b of rangeButtons) b.classList.toggle('active', Number(b.dataset.range) === rangeSec);
  }

  // --- данные ---
  function putPoint(sec: number, sum: number): void {
    points.set(sec, sum); // последнее событие секунды перезаписывает — правило контракта
    if (sec > newestSec) newestSec = sec;
    for (const k of points.keys()) if (k < newestSec - RETENTION_SEC) points.delete(k);
  }

  function sortedPoints(): ChartPoint[] {
    return [...points.entries()].map(([sec, sum]) => ({ sec, sum })).sort((a, b) => a.sec - b.sec);
  }

  async function loadHistory(id: string): Promise<void> {
    const seq = ++fetchSeq;
    try {
      const resp = await api.ofiHistory(id, RETENTION_SEC / 60);
      if (disposed || seq !== fetchSeq || securityId !== id) return;
      points.clear(); // контракт: reset/старт → заменить серию из REST, не стирать в ноль
      newestSec = 0;
      for (const p of resp.points) {
        const sec = Math.floor(Date.parse(p.timestamp) / 1000);
        if (Number.isFinite(sec)) putPoint(sec, p.windowSum);
      }
      if (resp.windowSeconds) windowSeconds = resp.windowSeconds;
      chartDirty = sumDirty = true;
    } catch { /* история недоступна — live-события наполнят график */ }
  }

  // --- отрисовка (rAF, рисуем только при изменениях) ---
  function fit(canvas: HTMLCanvasElement): void {
    const dpr = window.devicePixelRatio || 1;
    const w = Math.round(canvas.clientWidth * dpr), h = Math.round(canvas.clientHeight * dpr);
    if (canvas.width !== w || canvas.height !== h) { canvas.width = w; canvas.height = h; }
  }

  function frame(): void {
    if (disposed) return;
    if (sumDirty) {
      if (!hasData || !last) {
        sumValueEl.textContent = '—';
        sumValueEl.dataset.sign = 'zero';
        sumLabelEl.textContent = 'ожидание данных';
        lastEl.textContent = 'последний вклад: —';
        buyEl.textContent = 'BUY —';
        sellEl.textContent = 'SELL —';
        barEl.style.width = '50%';
      } else {
        const v = Math.round(last.windowSum);
        sumValueEl.textContent = (v > 0 ? '+' : '') + nf.format(v);
        sumValueEl.dataset.sign = v > 0 ? 'pos' : v < 0 ? 'neg' : 'zero';
        sumLabelEl.textContent = v > 0 ? 'давление покупателей' : v < 0 ? 'давление продавцов' : 'баланс';
        const c = Math.round(last.currentImbalance);
        lastEl.textContent = `последний вклад: ${(c > 0 ? '+' : '') + nf.format(c)}`;
        buyEl.textContent = `BUY ${nf.format(Math.round(last.buyVolume))}`;
        sellEl.textContent = `SELL ${nf.format(Math.round(last.sellVolume))}`;
        const total = last.buyVolume + last.sellVolume;
        barEl.style.width = `${(total > 0 ? (last.buyVolume / total) * 100 : 50).toFixed(1)}%`;
      }
      windowEl.textContent = `окно: ${windowSeconds} с`;
      sumDirty = false;
    }
    if (chartDirty) {
      fit(chartCanvas);
      const ctx = chartCanvas.getContext('2d');
      if (ctx) {
        const dpr = window.devicePixelRatio || 1;
        ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
        drawOfiChart(ctx, chartCanvas.clientWidth, chartCanvas.clientHeight, sortedPoints(), rangeSec, hoverX);
      }
      chartDirty = false;
    }
    raf = requestAnimationFrame(frame);
  }

  // --- интерфейс виджета ---
  return {
    mount(container) {
      container.appendChild(root);
      ro.observe(chartCanvas);
      updateRangeButtons();
      raf = requestAnimationFrame(frame);
    },
    onSecurityChanged(id) {
      securityId = id;
      points.clear();
      newestSec = 0;
      last = null;
      hasData = false;
      windowSeconds = 60;
      chartDirty = sumDirty = true;
      void loadHistory(id);
    },
    onOfi(e: OfiEvent) {
      if (securityId !== null && e.securityId.toUpperCase() !== securityId.toUpperCase()) return;
      hasData = true;
      last = e;
      if (e.windowSeconds) windowSeconds = e.windowSeconds;
      const sec = Math.floor(Date.parse(e.timestamp) / 1000);
      if (Number.isFinite(sec)) putPoint(sec, e.windowSum);
      chartDirty = sumDirty = true;
      if (e.reset && securityId) void loadHistory(securityId);
    },
    onStatus(s: StatusEvent) {
      root.classList.toggle('ow-dim', s.state !== 'live');
      statusEl.textContent = s.state === 'live' ? ''
        : s.state === 'reconnecting' ? 'reconnecting…' : (s.message ?? 'error');
      statusEl.dataset.state = s.state;
    },
    dispose() {
      disposed = true;
      cancelAnimationFrame(raf);
      ro.disconnect();
      root.remove();
    },
  };
}

function injectStyles(): void {
  if (document.getElementById('ow-styles')) return;
  const style = document.createElement('style');
  style.id = 'ow-styles';
  style.textContent = `
    .ow-root { display: flex; flex-direction: column; height: 100%; gap: 8px; }
    .ow-head { display: flex; align-items: center; gap: 8px; }
    .ow-ranges { display: flex; gap: 4px; }
    .ow-ranges button { border: 1px solid #2a3654; background: none; color: #7d8aa5;
      border-radius: 5px; padding: 2px 8px; font-size: 11px; cursor: pointer; }
    .ow-ranges button.active { background: #223052; color: #d7deeb; border-color: #4c6fff; }
    .ow-window { font-size: 11px; color: #7d8aa5; font-family: Consolas, monospace; }
    .ow-status { margin-left: auto; font-size: 11px; color: #facc15; }
    .ow-status[data-state="error"] { color: #f87171; }
    .ow-sum { display: flex; align-items: baseline; gap: 10px; }
    .ow-sum-value { font: 600 30px Consolas, monospace; color: #7d8aa5; }
    .ow-sum-value[data-sign="pos"] { color: #4ade80; }
    .ow-sum-value[data-sign="neg"] { color: #f87171; }
    .ow-sum-label { font-size: 12px; color: #7d8aa5; }
    .ow-last { font-size: 11px; color: #5b6880; font-family: Consolas, monospace; }
    .ow-flow { display: flex; align-items: center; gap: 8px; font-family: Consolas, monospace; font-size: 12px; }
    .ow-buy { color: #4ade80; white-space: nowrap; }
    .ow-sell { color: #f87171; white-space: nowrap; }
    .ow-bar { flex: 1; height: 6px; border-radius: 3px; background: rgba(248,113,113,.35); overflow: hidden; }
    .ow-bar-buy { height: 100%; background: rgba(74,222,128,.8); width: 50%; }
    .ow-chart { display: block; width: 100%; flex: 1; min-height: 120px; }
    .ow-dim .ow-chart, .ow-dim .ow-sum, .ow-dim .ow-flow { opacity: .55; }
  `;
  document.head.appendChild(style);
}