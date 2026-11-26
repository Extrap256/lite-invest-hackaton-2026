import type { Palette } from '@hack/shared';
export interface ChartPoint { sec: number; sum: number; }
const nf = new Intl.NumberFormat('ru-RU');

export function drawOfiChart(ctx: CanvasRenderingContext2D, w: number, h: number,
                             points: ChartPoint[], rangeSec: number, hoverX: number | null,
                             p: Palette): void {
  ctx.clearRect(0, 0, w, h);
  const padL = 52, padR = 8, padT = 8, padB = 18;
  const pw = w - padL - padR, ph = h - padT - padB;
  if (pw <= 10 || ph <= 10) return;

  const newest = points.length ? points[points.length - 1].sec : Math.floor(Date.now() / 1000);
  const x0 = newest - rangeSec;
  const x = (sec: number) => padL + ((sec - x0) / rangeSec) * pw;

  const visible = points.filter(pt => pt.sec >= x0);
  let maxAbs = 0;
  for (const pt of visible) maxAbs = Math.max(maxAbs, Math.abs(pt.sum));
  if (maxAbs < 1) maxAbs = 1;
  const y = (sum: number) => padT + (1 - (sum + maxAbs) / (2 * maxAbs)) * ph;

  ctx.font = '10px Consolas, monospace'; ctx.textAlign = 'right';
  for (const v of [maxAbs, 0, -maxAbs]) {
    const yy = y(v);
    ctx.strokeStyle = v === 0 ? p.zero : p.grid;
    ctx.setLineDash(v === 0 ? [4, 4] : []);
    ctx.lineWidth = 1;
    ctx.beginPath(); ctx.moveTo(padL, yy); ctx.lineTo(w - padR, yy); ctx.stroke();
    ctx.setLineDash([]);
    ctx.fillStyle = p.textDim;
    ctx.fillText(fmtShort(v), padL - 5, yy + 3);
  }

  if (!visible.length) {
    ctx.textAlign = 'center'; ctx.fillStyle = p.textDim; ctx.font = '12px "Segoe UI", sans-serif';
    ctx.fillText('нет истории', padL + pw / 2, padT + ph / 2);
    return;
  }

  const segments: ChartPoint[][] = [];
  let cur: ChartPoint[] = [visible[0]];
  for (let i = 1; i < visible.length; i++) {
    if (visible[i].sec - visible[i - 1].sec > 1) { segments.push(cur); cur = []; }
    cur.push(visible[i]);
  }
  segments.push(cur);

//градиент по видимому диапазону значений с нулём внутри,
  // как в widget-pressure: отклонения от нуля быстро набирают цвет,
  // даже если на экране был большой выброс противоположного знака
  let visMin = 0, visMax = 0;
  for (const pt of visible) {
    if (pt.sum < visMin) visMin = pt.sum;
    if (pt.sum > visMax) visMax = pt.sum;
  }
  let lo = visMin, hi = visMax;
  if (hi - lo < 1e-9) { hi += 1; lo -= 1; } // плоский ряд — не рисуем артефакт
  const tParity = hi / (hi - lo);           // прозрачная точка градиента ровно на нуле
  const fill = ctx.createLinearGradient(0, y(hi), 0, y(lo));
  fill.addColorStop(0, withAlpha(p.green, 0.25));
  fill.addColorStop(tParity, withAlpha(p.green, 0));
  fill.addColorStop(tParity, withAlpha(p.red, 0));
  fill.addColorStop(1, withAlpha(p.red, 0.25));

  for (const seg of segments) {
    if (seg.length < 2) {
      ctx.fillStyle = p.line;
      ctx.beginPath(); ctx.arc(x(seg[0].sec), y(seg[0].sum), 2, 0, 2 * Math.PI); ctx.fill();
      continue;
    }
    ctx.beginPath();
    ctx.moveTo(x(seg[0].sec), y(seg[0].sum));
    for (const pt of seg.slice(1)) ctx.lineTo(x(pt.sec), y(pt.sum));
    ctx.lineTo(x(seg[seg.length - 1].sec), y(0));
    ctx.lineTo(x(seg[0].sec), y(0));
    ctx.closePath();
    ctx.fillStyle = fill; ctx.fill();

    ctx.beginPath();
    ctx.moveTo(x(seg[0].sec), y(seg[0].sum));
    for (const pt of seg.slice(1)) ctx.lineTo(x(pt.sec), y(pt.sum));
    ctx.strokeStyle = p.line; ctx.lineWidth = 1.5; ctx.stroke();
  }

   function fmtAxis(sec: number, rangeSec: number): string {
  const d = new Date(sec * 1000);
  if (rangeSec >= 86400) {
    return d.toLocaleDateString('ru-RU', { day: '2-digit', month: '2-digit' }) + ' ' +
           d.toLocaleTimeString('ru-RU', { hour: '2-digit', minute: '2-digit', hour12: false });
  }
  if (rangeSec >= 21600) return d.toLocaleTimeString('ru-RU', { hour: '2-digit', minute: '2-digit', hour12: false });
  return fmtTime(sec);
}

  ctx.fillStyle = p.textDim; ctx.textAlign = 'center'; ctx.font = '10px Consolas, monospace';
  for (const t of [0, 0.5, 1]) {
    const sec = x0 + rangeSec * t;
    ctx.fillText(fmtAxis(sec, rangeSec), Math.min(Math.max(x(sec), padL + 18), w - padR - 18), h - 5);
  }

  if (hoverX !== null && hoverX >= padL && hoverX <= w - padR) {
    const sec = x0 + ((hoverX - padL) / pw) * rangeSec;
    let best = visible[0];
    for (const pt of visible) if (Math.abs(pt.sec - sec) < Math.abs(best.sec - sec)) best = pt;
    const bx = x(best.sec), by = y(best.sum);
    ctx.strokeStyle = p.accent; ctx.setLineDash([3, 3]); ctx.lineWidth = 1;
    ctx.beginPath(); ctx.moveTo(bx, padT); ctx.lineTo(bx, padT + ph); ctx.stroke();
    ctx.setLineDash([]);
    ctx.fillStyle = p.hover; ctx.beginPath(); ctx.arc(bx, by, 3, 0, 2 * Math.PI); ctx.fill();

    const label = `${fmtTime(best.sec)}  ${(best.sum > 0 ? '+' : '') + nf.format(best.sum)}`;
    ctx.font = '11px Consolas, monospace';
    const tw = ctx.measureText(label).width + 12;
    const tx = Math.min(Math.max(bx - tw / 2, padL), w - padR - tw);
    const ty = Math.max(by - 26, padT);
    ctx.fillStyle = p.tooltipBg; ctx.strokeStyle = p.tooltipBorder;
    ctx.beginPath(); ctx.roundRect(tx, ty, tw, 18, 4); ctx.fill(); ctx.stroke();
    ctx.fillStyle = p.text; ctx.textAlign = 'left';
    ctx.fillText(label, tx + 6, ty + 13);
  }
}

function withAlpha(hex: string, a: number): string {
  const h = hex.replace('#','');
  const r = parseInt(h.substring(0,2),16), g = parseInt(h.substring(2,4),16), b = parseInt(h.substring(4,6),16);
  return `rgba(${r},${g},${b},${a})`;
}
function fmtShort(v: number): string {
  const a = Math.abs(v);
  if (a >= 1_000_000) return `${(v/1e6).toFixed(1)}M`;
  if (a >= 1_000) return `${(v/1e3).toFixed(1)}k`;
  return String(Math.round(v));
}
function fmtTime(sec: number): string {
  return new Date(sec * 1000).toLocaleTimeString('ru-RU', { hour12: false });
}