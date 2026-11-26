import { type Api, type OfiEvent, type StatusEvent, type Widget, readPalette } from '@hack/shared';
import { drawOfiChart, type ChartPoint } from './render';

const RETENTION_SEC = 3600;
const RANGES = [60, 300, 900, 1800, 3600, 21600, 43200, 86400] as const;
const nf = new Intl.NumberFormat('ru-RU');

function rangeLabel(r: number): string {
  if (r < 3600) return `${r / 60}м`;
  if (r < 86400) return `${r / 3600}ч`;
  return `${r / 86400}д`;
}

export function createOfiWidget(api: Api): Widget {
  let securityId: string | null = null;
  const points = new Map<number, number>();
  let newestSec = 0;
  let last: OfiEvent | null = null;
  let windowSeconds = 60;
  let hasData = false;
  let rangeSec = 300;
  let hoverX: number | null = null;
  let chartDirty = true, sumDirty = true;
  let fetchSeq = 0;
  let raf = 0;
  let disposed = false;

  injectStyles();
  const root = document.createElement('div');
  root.className = 'ow-root';
  root.innerHTML = `
    <div class="ow-head">
      <div class="ow-ranges">
        ${RANGES.map(r => `<button type="button" data-range="${r}">${rangeLabel(r)}</button>`).join('')}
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

  for (const b of rangeButtons) b.addEventListener('click', () => {
    rangeSec = Number(b.dataset.range); updateRangeButtons(); chartDirty = true;
  });
  chartCanvas.addEventListener('mousemove', e => { hoverX = e.offsetX; chartDirty = true; });
  chartCanvas.addEventListener('mouseleave', () => { hoverX = null; chartDirty = true; });

  const ro = new ResizeObserver(() => { chartDirty = true; });

  // перерисовка при смене темы: палитра читается из CSS-переменных каждый кадр
  const themeObs = new MutationObserver(() => { chartDirty = sumDirty = true; });

  function updateRangeButtons(): void {
    for (const b of rangeButtons) b.classList.toggle('active', Number(b.dataset.range) === rangeSec);
  }

  function putPoint(sec: number, sum: number): void {
    points.set(sec, sum);
    if (sec > newestSec) newestSec = sec;
    for (const k of points.keys()) if (k < newestSec - RETENTION_SEC) points.delete(k);
  }
  function sortedPoints(): ChartPoint[] {
    return [...points.entries()].map(([sec, sum]) => ({ sec, sum })).sort((a, b) => a.sec - b.sec);
  }
  async function loadHistory(id: string): Promise<void> {
    const seq = ++fetchSeq;
    try {
      const resp = await api.ofiHistory(id, 60);      // контракт: minutes 1..60
      if (disposed || seq !== fetchSeq || securityId !== id) return;
      points.clear(); newestSec = 0;
      for (const pt of resp.points) {
        const sec = Math.floor(Date.parse(pt.timestamp) / 1000);
        if (Number.isFinite(sec)) putPoint(sec, pt.windowSum);
      }
      if (resp.windowSeconds) windowSeconds = resp.windowSeconds;
      chartDirty = sumDirty = true;
    } catch { /* история недоступна */ }
  }

  function fit(canvas: HTMLCanvasElement): void {
    const dpr = window.devicePixelRatio || 1;
    const w = Math.round(canvas.clientWidth * dpr), h = Math.round(canvas.clientHeight * dpr);
    if (canvas.width !== w || canvas.height !== h) { canvas.width = w; canvas.height = h; }
  }

  function frame(): void {
    if (disposed) return;
    if (sumDirty) {
      if (!hasData || !last) {
        sumValueEl.textContent = '—'; sumValueEl.dataset.sign = 'zero';
        sumLabelEl.textContent = 'ожидание данных';
        lastEl.textContent = 'последний вклад: —';
        buyEl.textContent = 'BUY —'; sellEl.textContent = 'SELL —';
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
        drawOfiChart(ctx, chartCanvas.clientWidth, chartCanvas.clientHeight,
                     sortedPoints(), rangeSec, hoverX, readPalette());
      }
      chartDirty = false;
    }
    raf = requestAnimationFrame(frame);
  }

  return {
    mount(container) {
      container.appendChild(root);
      ro.observe(chartCanvas);
      themeObs.observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme'] });
      updateRangeButtons();
      raf = requestAnimationFrame(frame);
    },
    onSecurityChanged(id) {
      securityId = id; points.clear(); newestSec = 0; last = null; hasData = false; windowSeconds = 60;
      chartDirty = sumDirty = true; void loadHistory(id);
    },
    onOfi(e: OfiEvent) {
      if (securityId !== null && e.securityId.toUpperCase() !== securityId.toUpperCase()) return;
      hasData = true; last = e;
      if (e.windowSeconds) windowSeconds = e.windowSeconds;
      const sec = Math.floor(Date.parse(e.timestamp) / 1000);
      if (Number.isFinite(sec)) putPoint(sec, e.windowSum);
      chartDirty = sumDirty = true;
      if (e.reset && securityId) void loadHistory(securityId);
    },
    onStatus(s: StatusEvent) {
  // мульти-инструмент: чужой Status игнорируем;
  // securityId: null = глобальный статус бека — применяем ко всем
  if (s.securityId && securityId &&
      s.securityId.toUpperCase() !== securityId.toUpperCase()) return;
  root.classList.toggle('ow-dim', s.state !== 'live');
  statusEl.textContent = s.state === 'live' ? ''
    : s.state === 'reconnecting' ? 'reconnecting…' : (s.message ?? 'error');
  statusEl.dataset.state = s.state;
},
    dispose() {
      disposed = true; cancelAnimationFrame(raf); ro.disconnect(); themeObs.disconnect(); root.remove();
    },
  };
}

function injectStyles(): void {
  if (document.getElementById('ow-styles')) return;
  const style = document.createElement('style');
  style.id = 'ow-styles';
  style.textContent = `
    .ow-root { display: flex; flex-direction: column; height: 100%; gap: 8px; }
    .ow-head { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; }
    .ow-ranges { display: flex; gap: 4px; flex-wrap: wrap; }
    .ow-ranges button { border: 1px solid var(--c-border); background: none; color: var(--c-textDim);
      border-radius: 5px; padding: 2px 8px; font-size: 11px; cursor: pointer; }
    .ow-ranges button.active { background: var(--c-accent); color: var(--c-text); border-color: var(--c-accent); }
    .ow-window { font-size: 11px; color: var(--c-textDim); font-family: Consolas, monospace; }
    .ow-status { margin-left: auto; font-size: 11px; color: var(--c-amber); }
    .ow-status[data-state="error"] { color: var(--c-red); }
    .ow-sum { display: flex; align-items: baseline; gap: 10px; }
    .ow-sum-value { font: 600 30px Consolas, monospace; color: var(--c-textDim); }
    .ow-sum-value[data-sign="pos"] { color: var(--c-green); }
    .ow-sum-value[data-sign="neg"] { color: var(--c-red); }
    .ow-sum-label { font-size: 12px; color: var(--c-textDim); }
    .ow-last { font-size: 11px; color: var(--c-textDim); font-family: Consolas, monospace; }
    .ow-flow { display: flex; align-items: center; gap: 8px; font-family: Consolas, monospace; font-size: 12px; }
    .ow-buy { color: var(--c-green); white-space: nowrap; }
    .ow-sell { color: var(--c-red); white-space: nowrap; }
    .ow-bar { flex: 1; height: 6px; border-radius: 3px; background: color-mix(in srgb, var(--c-red) 35%, transparent); overflow: hidden; }
    .ow-bar-buy { height: 100%; background: color-mix(in srgb, var(--c-green) 80%, transparent); width: 50%; }
    .ow-chart { display: block; width: 100%; flex: 1; min-height: 120px; }
    .ow-dim .ow-chart, .ow-dim .ow-sum, .ow-dim .ow-flow { opacity: .55; }
  `;
  document.head.appendChild(style);
}