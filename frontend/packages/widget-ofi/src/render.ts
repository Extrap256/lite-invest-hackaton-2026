export interface ChartPoint { sec: number; sum: number; }

const GRID = '#232d45', ZERO = '#3a4664', TEXT = '#7d8aa5', LINE = '#9db8e8';
const nf = new Intl.NumberFormat('ru-RU');

export function drawOfiChart(ctx: CanvasRenderingContext2D, w: number, h: number,
                            points: ChartPoint[], rangeSec: number, hoverX: number | null): void {
  ctx.clearRect(0, 0, w, h);
  const padL = 52, padR = 8, padT = 8, padB = 18;
  const pw = w - padL - padR, ph = h - padT - padB;
  if (pw <= 10 || ph <= 10) return;

  const newest = points.length ? points[points.length - 1].sec : Math.floor(Date.now() / 1000);
  const x0 = newest - rangeSec;
  const x = (sec: number) => padL + ((sec - x0) / rangeSec) * pw;

  const visible = points.filter(p => p.sec >= x0);
  let maxAbs = 0;
  for (const p of visible) maxAbs = Math.max(maxAbs, Math.abs(p.sum));
  if (maxAbs < 1) maxAbs = 1;
  const y = (sum: number) => padT + (1 - (sum + maxAbs) / (2 * maxAbs)) * ph;

  // сетка: +max, 0 (пунктир), -max
  ctx.font = '10px Consolas, monospace'; ctx.textAlign = 'right';
  for (const v of [maxAbs, 0, -maxAbs]) {
    const yy = y(v);
    ctx.strokeStyle = v === 0 ? ZERO : GRID;
    ctx.setLineDash(v === 0 ? [4, 4] : []);
    ctx.lineWidth = 1;
    ctx.beginPath(); ctx.moveTo(padL, yy); ctx.lineTo(w - padR, yy); ctx.stroke();
    ctx.setLineDash([]);
    ctx.fillStyle = TEXT;
    ctx.fillText(fmtShort(v), padL - 5, yy + 3);
  }

  if (!visible.length) {
    ctx.textAlign = 'center'; ctx.fillStyle = TEXT; ctx.font = '12px "Segoe UI", sans-serif';
    ctx.fillText('нет истории', padL + pw / 2, padT + ph / 2);
    return;
  }

  // сегменты: пропущенная секунда = разрыв данных, не интерполируем
  const segments: ChartPoint[][] = [];
  let cur: ChartPoint[] = [visible[0]];
  for (let i = 1; i < visible.length; i++) {
    if (visible[i].sec - visible[i - 1].sec > 1) { segments.push(cur); cur = []; }
    cur.push(visible[i]);
  }
  segments.push(cur);

  const fill = ctx.createLinearGradient(0, padT, 0, padT + ph);
  fill.addColorStop(0, 'rgba(74,222,128,0.22)');
  fill.addColorStop(0.5, 'rgba(74,222,128,0)');
  fill.addColorStop(0.5, 'rgba(248,113,113,0)');
  fill.addColorStop(1, 'rgba(248,113,113,0.22)');

  for (const seg of segments) {
    if (seg.length < 2) {
      ctx.fillStyle = LINE;
      ctx.beginPath(); ctx.arc(x(seg[0].sec), y(seg[0].sum), 2, 0, 2 * Math.PI); ctx.fill();
      continue;
    }
    ctx.beginPath();
    ctx.moveTo(x(seg[0].sec), y(seg[0].sum));
    for (const p of seg.slice(1)) ctx.lineTo(x(p.sec), y(p.sum));
    ctx.lineTo(x(seg[seg.length - 1].sec), y(0));
    ctx.lineTo(x(seg[0].sec), y(0));
    ctx.closePath();
    ctx.fillStyle = fill; ctx.fill();

    ctx.beginPath();
    ctx.moveTo(x(seg[0].sec), y(seg[0].sum));
    for (const p of seg.slice(1)) ctx.lineTo(x(p.sec), y(p.sum));
    ctx.strokeStyle = LINE; ctx.lineWidth = 1.5; ctx.stroke();
  }

  // подписи времени
  ctx.fillStyle = TEXT; ctx.textAlign = 'center'; ctx.font = '10px Consolas, monospace';
  for (const t of [0, 0.5, 1]) {
    const sec = x0 + rangeSec * t;
    ctx.fillText(fmtTime(sec), Math.min(Math.max(x(sec), padL + 18), w - padR - 18), h - 5);
  }

  // hover: крестик + подсказка
  if (hoverX !== null && hoverX >= padL && hoverX <= w - padR) {
    const sec = x0 + ((hoverX - padL) / pw) * rangeSec;
    let best = visible[0];
    for (const p of visible) if (Math.abs(p.sec - sec) < Math.abs(best.sec - sec)) best = p;
    const bx = x(best.sec), by = y(best.sum);
    ctx.strokeStyle = '#4c6fff'; ctx.setLineDash([3, 3]); ctx.lineWidth = 1;
    ctx.beginPath(); ctx.moveTo(bx, padT); ctx.lineTo(bx, padT + ph); ctx.stroke();
    ctx.setLineDash([]);
    ctx.fillStyle = '#fff'; ctx.beginPath(); ctx.arc(bx, by, 3, 0, 2 * Math.PI); ctx.fill();

    const label = `${fmtTime(best.sec)}  ${(best.sum > 0 ? '+' : '') + nf.format(best.sum)}`;
    ctx.font = '11px Consolas, monospace';
    const tw = ctx.measureText(label).width + 12;
    const tx = Math.min(Math.max(bx - tw / 2, padL), w - padR - tw);
    const ty = Math.max(by - 26, padT);
    ctx.fillStyle = '#1b2438'; ctx.strokeStyle = '#2a3654';
    ctx.beginPath(); ctx.roundRect(tx, ty, tw, 18, 4); ctx.fill(); ctx.stroke();
    ctx.fillStyle = '#d7deeb'; ctx.textAlign = 'left';
    ctx.fillText(label, tx + 6, ty + 13);
  }
}

function fmtShort(v: number): string {
  const a = Math.abs(v);
  if (a >= 1_000_000) return `${(v / 1_000_000).toFixed(1)}M`;
  if (a >= 1_000) return `${(v / 1_000).toFixed(1)}k`;
  return String(Math.round(v));
}

function fmtTime(sec: number): string {
  return new Date(sec * 1000).toLocaleTimeString('ru-RU', { hour12: false });
}