export interface ChartPoint { sec: number; ratio: number; }

const GREEN = '#4ade80', RED = '#f87171', AMBER = '#facc15';
const GRID = '#232d45', TEXT = '#7d8aa5', LINE = '#9db8e8';

export function drawGauge(ctx: CanvasRenderingContext2D, w: number, h: number,
                          ratio: number, hasData: boolean, emptyBook: boolean): void {
  ctx.clearRect(0, 0, w, h);
  const cx = w / 2, cy = h - 12;
  const r = Math.min(w / 2 - 24, h - 34);
  if (r <= 10) return;

  // шкала: полудуга слева (0%, ASK) направо (100%, BID)
  const grad = ctx.createLinearGradient(cx - r, 0, cx + r, 0);
  grad.addColorStop(0, RED); grad.addColorStop(0.5, AMBER); grad.addColorStop(1, GREEN);
  ctx.lineWidth = 12; ctx.lineCap = 'round';
  ctx.strokeStyle = grad; ctx.globalAlpha = hasData ? 0.9 : 0.25;
  ctx.beginPath(); ctx.arc(cx, cy, r, Math.PI, 2 * Math.PI); ctx.stroke();
  ctx.globalAlpha = 1;

  // деления 0/25/50/75/100
  ctx.fillStyle = TEXT; ctx.font = '10px Consolas, monospace'; ctx.textAlign = 'center';
  for (const t of [0, 0.25, 0.5, 0.75, 1]) {
    const a = Math.PI + t * Math.PI;
    ctx.strokeStyle = GRID; ctx.lineWidth = 1;
    ctx.beginPath();
    ctx.moveTo(cx + Math.cos(a) * (r - 12), cy + Math.sin(a) * (r - 12));
    ctx.lineTo(cx + Math.cos(a) * (r - 20), cy + Math.sin(a) * (r - 20));
    ctx.stroke();
    ctx.fillText(String(t * 100), cx + Math.cos(a) * (r - 32), cy + Math.sin(a) * (r - 32) + 3);
  }

  // стрелка
  const a = Math.PI + ratio * Math.PI;
  const color = !hasData ? TEXT : ratio > 0.55 ? GREEN : ratio < 0.45 ? RED : AMBER;
  ctx.strokeStyle = color; ctx.lineWidth = 3;
  ctx.beginPath(); ctx.moveTo(cx, cy);
  ctx.lineTo(cx + Math.cos(a) * (r - 22), cy + Math.sin(a) * (r - 22)); ctx.stroke();
  ctx.fillStyle = color; ctx.beginPath(); ctx.arc(cx, cy, 5, 0, 2 * Math.PI); ctx.fill();

  // значение и подпись
  ctx.fillStyle = '#d7deeb'; ctx.font = '600 22px "Segoe UI", sans-serif';
  ctx.fillText(hasData ? `${(ratio * 100).toFixed(1)}%` : '—', cx, cy - r * 0.42);
  ctx.fillStyle = TEXT; ctx.font = '11px "Segoe UI", sans-serif';
  const label = !hasData ? 'ожидание данных'
    : emptyBook ? 'пустой стакан'
    : ratio > 0.55 ? 'перевес BID' : ratio < 0.45 ? 'перевес ASK' : 'баланс';
  ctx.fillText(label, cx, cy - r * 0.42 + 16);
}

export function drawHistory(ctx: CanvasRenderingContext2D, w: number, h: number,
                            points: ChartPoint[], rangeSec: number, hoverX: number | null): void {
  ctx.clearRect(0, 0, w, h);
  const padL = 36, padR = 8, padT = 8, padB = 18;
  const pw = w - padL - padR, ph = h - padT - padB;
  if (pw <= 10 || ph <= 10) return;

  const newest = points.length ? points[points.length - 1].sec : Math.floor(Date.now() / 1000);
  const x0 = newest - rangeSec;
  const x = (sec: number) => padL + ((sec - x0) / rangeSec) * pw;
  const y = (ratio: number) => padT + (1 - ratio) * ph;

  // сетка и ось Y
  ctx.font = '10px Consolas, monospace'; ctx.textAlign = 'right'; ctx.fillStyle = TEXT;
  for (const t of [0, 0.5, 1]) {
    const yy = y(t);
    ctx.strokeStyle = GRID; ctx.lineWidth = 1;
    ctx.setLineDash(t === 0.5 ? [4, 4] : []);
    ctx.beginPath(); ctx.moveTo(padL, yy); ctx.lineTo(w - padR, yy); ctx.stroke();
    ctx.fillText(`${t * 100}%`, padL - 5, yy + 3);
  }
  ctx.setLineDash([]);

  const visible = points.filter(p => p.sec >= x0);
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
      ctx.beginPath(); ctx.arc(x(seg[0].sec), y(seg[0].ratio), 2, 0, 2 * Math.PI); ctx.fill();
      continue;
    }
    ctx.beginPath();
    ctx.moveTo(x(seg[0].sec), y(seg[0].ratio));
    for (const p of seg.slice(1)) ctx.lineTo(x(p.sec), y(p.ratio));
    ctx.lineTo(x(seg[seg.length - 1].sec), padT + ph);
    ctx.lineTo(x(seg[0].sec), padT + ph);
    ctx.closePath();
    ctx.fillStyle = fill; ctx.fill();

    ctx.beginPath();
    ctx.moveTo(x(seg[0].sec), y(seg[0].ratio));
    for (const p of seg.slice(1)) ctx.lineTo(x(p.sec), y(p.ratio));
    ctx.strokeStyle = LINE; ctx.lineWidth = 1.5; ctx.stroke();
  }

  // подписи времени
  ctx.fillStyle = TEXT; ctx.textAlign = 'center';
  for (const t of [0, 0.5, 1]) {
    const sec = x0 + rangeSec * t;
    ctx.fillText(fmtTime(sec), Math.min(Math.max(x(sec), padL + 18), w - padR - 18), h - 5);
  }

  // hover: крестик + подсказка
  if (hoverX !== null && hoverX >= padL && hoverX <= w - padR) {
    const sec = x0 + ((hoverX - padL) / pw) * rangeSec;
    let best = visible[0];
    for (const p of visible) if (Math.abs(p.sec - sec) < Math.abs(best.sec - sec)) best = p;
    const bx = x(best.sec), by = y(best.ratio);
    ctx.strokeStyle = '#4c6fff'; ctx.setLineDash([3, 3]); ctx.lineWidth = 1;
    ctx.beginPath(); ctx.moveTo(bx, padT); ctx.lineTo(bx, padT + ph); ctx.stroke();
    ctx.setLineDash([]);
    ctx.fillStyle = '#fff'; ctx.beginPath(); ctx.arc(bx, by, 3, 0, 2 * Math.PI); ctx.fill();

    const label = `${fmtTime(best.sec)}  ${(best.ratio * 100).toFixed(1)}%`;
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

function fmtTime(sec: number): string {
  return new Date(sec * 1000).toLocaleTimeString('ru-RU', { hour12: false });
}