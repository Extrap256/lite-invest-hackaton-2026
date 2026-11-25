import type { Palette } from '@hack/shared';
export interface ChartPoint { sec: number; ratio: number; }
const nf = new Intl.NumberFormat('ru-RU');

export function drawGauge(ctx: CanvasRenderingContext2D, w: number, h: number,
                          ratio: number, hasData: boolean, emptyBook: boolean, p: Palette): void {
  ctx.clearRect(0, 0, w, h);
  const cx = w / 2, cy = h - 12;
 const r = Math.min(w / 2 - 24, h - 64); // сверху остаётся полоса ~40px под значение и вердикт
  if (r <= 10) return;
  const grad = ctx.createLinearGradient(cx - r, 0, cx + r, 0);
  grad.addColorStop(0, withAlpha(p.red, 0.7)); // та же прозрачность, что у красной дорожки бара
  grad.addColorStop(0.5, withAlpha(p.amber, 0.7));
  grad.addColorStop(1, withAlpha(p.green, 0.7));
  ctx.lineWidth = 12; ctx.lineCap = 'round';
  ctx.strokeStyle = grad; ctx.globalAlpha = hasData ? 0.9 : 0.25;
  ctx.beginPath(); ctx.arc(cx, cy, r, Math.PI, 2 * Math.PI); ctx.stroke();
  ctx.globalAlpha = 1;
  ctx.fillStyle = p.textDim; ctx.font = '10px Consolas, monospace'; ctx.textAlign = 'center';
  for (const t of [0, 0.25, 0.5, 0.75, 1]) {
    const a = Math.PI + t * Math.PI;
    ctx.strokeStyle = p.grid; ctx.lineWidth = 1;
    ctx.beginPath();
    ctx.moveTo(cx + Math.cos(a) * (r - 12), cy + Math.sin(a) * (r - 12));
    ctx.lineTo(cx + Math.cos(a) * (r - 20), cy + Math.sin(a) * (r - 20));
    ctx.stroke();
    ctx.fillText(String(t * 100), cx + Math.cos(a) * (r - 32), cy + Math.sin(a) * (r - 32) + 3);
  }
  const a = Math.PI + ratio * Math.PI;
  const color = !hasData ? p.textDim : ratio > 0.55 ? p.green : ratio < 0.45 ? p.red : p.amber;
  ctx.globalAlpha = hasData ? 0.7 : 0.25;   // стрелка тускнеет вместе со шкалой
  ctx.strokeStyle = color; ctx.lineWidth = 3;
  ctx.beginPath(); ctx.moveTo(cx, cy);
  ctx.lineTo(cx + Math.cos(a) * (r - 22), cy + Math.sin(a) * (r - 22)); ctx.stroke();
  ctx.fillStyle = color; ctx.beginPath(); ctx.arc(cx, cy, 5, 0, 2 * Math.PI); ctx.fill();
  ctx.globalAlpha = 1;
   const label = !hasData ? 'ожидание данных'
    : emptyBook ? 'пустой стакан'
    : ratio > 0.55 ? 'перевес BID' : ratio < 0.45 ? 'перевес ASK' : 'баланс';
  ctx.textAlign = 'center';
  ctx.fillStyle = p.text; ctx.font = '600 22px "Segoe UI", sans-serif';
  ctx.fillText(hasData ? `${(ratio * 100).toFixed(1)}%` : '—', cx, 22);
  ctx.fillStyle = p.textDim; ctx.font = '11px "Segoe UI", sans-serif';
  ctx.fillText(label, cx, 38);
}

export function drawHistory(ctx: CanvasRenderingContext2D, w: number, h: number,
                            points: ChartPoint[], rangeSec: number, hoverX: number | null, p: Palette): void {
  ctx.clearRect(0, 0, w, h);
  const padL = 36, padR = 8, padT = 8, padB = 18;
  const pw = w - padL - padR, ph = h - padT - padB;
  if (pw <= 10 || ph <= 10) return;
  const newest = points.length ? points[points.length - 1].sec : Math.floor(Date.now() / 1000);
  const x0 = newest - rangeSec;
  const x = (sec: number) => padL + ((sec - x0) / rangeSec) * pw;
  const y = (ratio: number) => padT + (1 - ratio) * ph;

  ctx.font = '10px Consolas, monospace'; ctx.textAlign = 'right'; ctx.fillStyle = p.textDim;
  for (const t of [0, 0.5, 1]) {
    const yy = y(t);
    ctx.strokeStyle = p.grid; ctx.lineWidth = 1;
    ctx.setLineDash(t === 0.5 ? [4, 4] : []);
    ctx.beginPath(); ctx.moveTo(padL, yy); ctx.lineTo(w - padR, yy); ctx.stroke();
    ctx.fillText(`${t * 100}%`, padL - 5, yy + 3);
  }
  ctx.setLineDash([]);

  const visible = points.filter(pt => pt.sec >= x0);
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

   // Градиент по видимому диапазону значений, а не по всей шкале 0..1:
  // иначе при ratio около 0.5 заливка попадает в прозрачную зону и не видна.
  let visMin = Infinity, visMax = -Infinity;
  for (const pt of visible) {
    if (pt.ratio < visMin) visMin = pt.ratio;
    if (pt.ratio > visMax) visMax = pt.ratio;
  }
  let lo = Math.min(visMin, 0.5), hi = Math.max(visMax, 0.5);
  if (hi - lo < 1e-9) { hi += 0.01; lo -= 0.01; } // плоская линия на 0.5 — не рисуем заливку-артефакт
  const yParity = y(0.5);
  const tParity = (hi - 0.5) / (hi - lo); // прозрачная точка градиента ровно на паритете
  const fill = ctx.createLinearGradient(0, y(hi), 0, y(lo));
  fill.addColorStop(0, withAlpha(p.green, 0.25));
  fill.addColorStop(tParity, withAlpha(p.green, 0));
  fill.addColorStop(tParity, withAlpha(p.red, 0));
  fill.addColorStop(1, withAlpha(p.red, 0.25));

  for (const seg of segments) {
    if (seg.length < 2) {
      ctx.fillStyle = p.line;
      ctx.beginPath(); ctx.arc(x(seg[0].sec), y(seg[0].ratio), 2, 0, 2 * Math.PI); ctx.fill();
      continue;
    }
    ctx.beginPath();
    ctx.moveTo(x(seg[0].sec), y(seg[0].ratio));
    for (const pt of seg.slice(1)) ctx.lineTo(x(pt.sec), y(pt.ratio));
    ctx.lineTo(x(seg[seg.length - 1].sec), yParity); // заливка до линии паритета, не до низа
    ctx.lineTo(x(seg[0].sec), yParity);
    ctx.closePath();
    ctx.fillStyle = fill; ctx.fill();

    ctx.beginPath();
    ctx.moveTo(x(seg[0].sec), y(seg[0].ratio));
    for (const pt of seg.slice(1)) ctx.lineTo(x(pt.sec), y(pt.ratio));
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

  ctx.fillStyle = p.textDim; ctx.textAlign = 'center';
  for (const t of [0, 0.5, 1]) {
    const sec = x0 + rangeSec * t;
    ctx.fillText(fmtAxis(sec, rangeSec), Math.min(Math.max(x(sec), padL + 18), w - padR - 18), h - 5);
  }

  if (hoverX !== null && hoverX >= padL && hoverX <= w - padR) {
    const sec = x0 + ((hoverX - padL) / pw) * rangeSec;
    let best = visible[0];
    for (const pt of visible) if (Math.abs(pt.sec - sec) < Math.abs(best.sec - sec)) best = pt;
    const bx = x(best.sec), by = y(best.ratio);
    ctx.strokeStyle = p.accent; ctx.setLineDash([3, 3]); ctx.lineWidth = 1;
    ctx.beginPath(); ctx.moveTo(bx, padT); ctx.lineTo(bx, padT + ph); ctx.stroke();
    ctx.setLineDash([]);
    ctx.fillStyle = p.hover; ctx.beginPath(); ctx.arc(bx, by, 3, 0, 2 * Math.PI); ctx.fill();

    const label = `${fmtTime(best.sec)}  ${(best.ratio * 100).toFixed(1)}%`;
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


function fmtTime(sec: number): string {
  return new Date(sec * 1000).toLocaleTimeString('ru-RU', { hour12: false });
}