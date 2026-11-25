import { type Api, type PressureEvent, type PressurePoint, type StatusEvent, type Widget, readPalette } from '@hack/shared';
import { drawGauge, drawHistory, type ChartPoint } from './render';

const RETENTION_SEC = 3600;
const RANGES = [60, 300, 900, 1800, 3600, 21600, 43200, 86400] as const;
const nf = new Intl.NumberFormat('ru-RU');

function rangeLabel(r: number): string {
  if (r < 3600) return `${r / 60}м`;
  if (r < 86400) return `${r / 3600}ч`;
  return `${r / 86400}д`;
}

export function createPressureWidget(api: Api): Widget {
  let securityId: string | null = null;
  const points = new Map<number, number>();
  let target = 0.5, shown = 0.5;
  let bidVolume = 0, askVolume = 0;
  let hasData = false;
  let rangeSec = 300;
  let hoverX: number | null = null;
  let gaugeDirty = true, chartDirty = true;
  let fetchSeq = 0;
  let raf = 0;
  let disposed = false;

  injectStyles();
  const root = document.createElement('div');
  root.className = 'pw-root';
  root.innerHTML = `
    <div class="pw-head">
      <div class="pw-ranges">
        ${RANGES.map(r => `<button type="button" data-range="${r}">${rangeLabel(r)}</button>`).join('')}
      </div>
      <span class="pw-status"></span>
    </div>
    <canvas class="pw-gauge"></canvas>
    <div class="pw-vols">
      <span class="pw-bid">BID —</span>
      <div class="pw-bar"><div class="pw-bar-bid"></div></div>
      <span class="pw-ask">ASK —</span>
    </div>
    <canvas class="pw-chart"></canvas>`;

  const gaugeCanvas = root.querySelector<HTMLCanvasElement>('.pw-gauge')!;
  const chartCanvas = root.querySelector<HTMLCanvasElement>('.pw-chart')!;
  const bidEl = root.querySelector<HTMLSpanElement>('.pw-bid')!;
  const askEl = root.querySelector<HTMLSpanElement>('.pw-ask')!;
  const barEl = root.querySelector<HTMLDivElement>('.pw-bar-bid')!;
  const statusEl = root.querySelector<HTMLSpanElement>('.pw-status')!;
  const rangeButtons = [...root.querySelectorAll<HTMLButtonElement>('.pw-ranges button')];

  for (const b of rangeButtons) b.addEventListener('click', () => {
    rangeSec = Number(b.dataset.range); updateRangeButtons(); chartDirty = true;
  });
  chartCanvas.addEventListener('mousemove', e => { hoverX = e.offsetX; chartDirty = true; });
  chartCanvas.addEventListener('mouseleave', () => { hoverX = null; chartDirty = true; });

  const ro = new ResizeObserver(() => { gaugeDirty = chartDirty = true; });
  const themeObs = new MutationObserver(() => { gaugeDirty = chartDirty = true; });

  function updateRangeButtons(): void {
    for (const b of rangeButtons) b.classList.toggle('active', Number(b.dataset.range) === rangeSec);
  }

  function merge(list: PressurePoint[]): void {
    for (const p of list) {
      const sec = Math.floor(Date.parse(p.timestamp) / 1000);
      if (Number.isFinite(sec)) points.set(sec, p.ratio);
    }
    let newest = 0;
    for (const sec of points.keys()) if (sec > newest) newest = sec;
    for (const sec of points.keys()) if (sec < newest - RETENTION_SEC) points.delete(sec);
  }
  function sortedPoints(): ChartPoint[] {
    return [...points.entries()].map(([sec, ratio]) => ({ sec, ratio })).sort((a, b) => a.sec - b.sec);
  }
  async function loadHistory(id: string): Promise<void> {
    const seq = ++fetchSeq;
    try {
      const resp = await api.pressureHistory(id, 60); // 6ч/1д дособираются live
      if (disposed || seq !== fetchSeq || securityId !== id) return;
      points.clear(); merge(resp.points); chartDirty = true;
    } catch { /* история недоступна */ }
  }

  function fit(canvas: HTMLCanvasElement): void {
    const dpr = window.devicePixelRatio || 1;
    const w = Math.round(canvas.clientWidth * dpr), h = Math.round(canvas.clientHeight * dpr);
    if (canvas.width !== w || canvas.height !== h) { canvas.width = w; canvas.height = h; }
  }

  function frame(): void {
    if (disposed) return;
    const diff = target - shown;
    if (Math.abs(diff) > 0.0005) { shown += diff * 0.15; gaugeDirty = true; }
    else if (shown !== target) { shown = target; gaugeDirty = true; }

    const dpr = window.devicePixelRatio || 1;
    const p = readPalette();
    if (gaugeDirty) {
      fit(gaugeCanvas);
      const ctx = gaugeCanvas.getContext('2d');
      if (ctx) {
        ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
        drawGauge(ctx, gaugeCanvas.clientWidth, gaugeCanvas.clientHeight,
          shown, hasData, hasData && bidVolume + askVolume === 0, p);
      }
      bidEl.textContent = `BID ${nf.format(Math.round(bidVolume))}`;
      askEl.textContent = `ASK ${nf.format(Math.round(askVolume))}`;
      barEl.style.width = `${(shown * 100).toFixed(1)}%`;
      gaugeDirty = false;
    }
    if (chartDirty) {
      fit(chartCanvas);
      const ctx = chartCanvas.getContext('2d');
      if (ctx) {
        ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
        drawHistory(ctx, chartCanvas.clientWidth, chartCanvas.clientHeight, sortedPoints(), rangeSec, hoverX, p);
      }
      chartDirty = false;
    }
    raf = requestAnimationFrame(frame);
  }

  return {
    mount(container) {
      container.appendChild(root);
      ro.observe(gaugeCanvas); ro.observe(chartCanvas);
      themeObs.observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme'] });
      updateRangeButtons();
      raf = requestAnimationFrame(frame);
    },
    onSecurityChanged(id) {
      securityId = id; points.clear(); hasData = false; bidVolume = askVolume = 0;
      target = shown = 0.5; gaugeDirty = chartDirty = true; void loadHistory(id);
    },
    onPressure(e: PressureEvent) {
      if (securityId !== null && e.securityId.toUpperCase() !== securityId.toUpperCase()) return;
      hasData = true; target = e.ratio;
      bidVolume = e.bidVolume; askVolume = e.askVolume;
      merge(e.history); chartDirty = true;
      if (e.reset && securityId) void loadHistory(securityId);
    },
    onStatus(s: StatusEvent) {
  // мульти-инструмент: чужой Status игнорируем;
  // securityId: null = глобальный статус бека — применяем ко всем
  if (s.securityId && securityId &&
      s.securityId.toUpperCase() !== securityId.toUpperCase()) return;
  root.classList.toggle('pw-dim', s.state !== 'live');
  statusEl.textContent = s.state === 'live' ? ''
    : s.state === 'reconnecting' ? 'reconnecting…' : (s.message ?? 'error');
  statusEl.dataset.state = s.state;
},
    dispose() {
      disposed = true; cancelAnimationFrame(raf);
      ro.disconnect(); themeObs.disconnect(); root.remove();
    },
  };
}

function injectStyles(): void {
  if (document.getElementById('pw-styles')) return;
  const style = document.createElement('style');
  style.id = 'pw-styles';
  style.textContent = `
    .pw-root { display: flex; flex-direction: column; height: 100%; gap: 6px; }
    .pw-head { display: flex; align-items: center; justify-content: space-between; flex-wrap: wrap; gap: 6px; }
    .pw-ranges { display: flex; gap: 4px; flex-wrap: wrap; }
    .pw-ranges button { border: 1px solid var(--c-border); background: none; color: var(--c-textDim);
      border-radius: 5px; padding: 2px 8px; font-size: 11px; cursor: pointer; }
    .pw-ranges button.active { background: var(--c-accent); color: var(--c-text); border-color: var(--c-accent); }
    .pw-status { font-size: 11px; color: var(--c-amber); }
    .pw-status[data-state="error"] { color: var(--c-red); }
    .pw-gauge { display: block; width: 100%; height: 170px; flex: none; }
    .pw-vols { display: flex; align-items: center; gap: 8px; font-family: Consolas, monospace; font-size: 12px; }
    .pw-bid { color: var(--c-green); white-space: nowrap; }
    .pw-ask { color: var(--c-red); white-space: nowrap; }
    .pw-bar { flex: 1; height: 6px; border-radius: 3px; background: color-mix(in srgb, var(--c-red) 35%, transparent); overflow: hidden; }
    .pw-bar-bid { height: 100%; background: color-mix(in srgb, var(--c-green) 80%, transparent); width: 50%; }
    .pw-chart { display: block; width: 100%; flex: 1; min-height: 120px; }
    .pw-dim .pw-gauge, .pw-dim .pw-chart { opacity: .55; }
  `;
  document.head.appendChild(style);
}