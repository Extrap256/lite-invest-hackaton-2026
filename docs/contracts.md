# Контракты Backend ↔️ Frontend
Версия 0.3 · 25.11.2026 · Менять только через PR с ревью всех троих.
Этот файл — источник правды.

Общее: цены — decimal рубли (decimals учтён беком); объёмы — лоты (фьючерс — контракты);
время — UTC ISO 8601; поля camelCase; дискриминатор — имя события SignalR, поля type нет.

## 1. SignalR /hubs/market

### Клиент → сервер
```ts
Subscribe(securityId: string): void
Unsubscribe(securityId: string): void
```
После onreconnected повторить Subscribe — сервер не помнит подписки упавшего соединения.
Ошибки подписки приходят событием Status.

Subscribe(securityId) — добавляет бумагу к подпискам соединения (можно несколько).
Unsubscribe(securityId) — снимает конкретную бумагу, остальные остаются.
- Subscribe НЕ сбрасывает другие бумаги; повторный Subscribe той же — идемпотентен (пришлёт Status).
- После onreconnected повторить Subscribe для ВСЕХ бумаг соединения.
- События разных бумаг идут в одно соединение — роутинг по securityId.
- Одновременно до 5 инструментов на весь бек (лимит 10 upstream-соединений, 2 на бумагу);
  при превышении — Status { state:"error", message:"Достигнут лимит..." }.

### Сервер → клиент
```ts
interface EventBase { securityId: string; timestamp: string; reset: boolean; }

interface OrderBook extends EventBase {
  isSnapshot: boolean;
  bids: { price: number; volume: number }[];      // по убыванию цены
  asks: { price: number; volume: number }[];      // по возрастанию
  bestBid: number | null; bestAsk: number | null; // null + [] — пустая сторона
}
// Полное состояние (~10 Гц), не дельты — заменять локальную копию целиком.

interface Ofi extends EventBase {
  currentImbalance: number; // OFI-вклад последнего изменения стакана, лоты, может быть < 0
  windowSum: number;        // Σ OFI-вкладов за скользящие windowSeconds
  windowSeconds: number;    // сейчас 60; подпись в UI брать отсюда
  buyVolume: number;        // агрессивные покупки (tick) за то же окно, лоты
  sellVolume: number;       // агрессивные продажи за то же окно, лоты
}
// Окно временнóе, реконнект его не обнуляет — вклады истекают по времени.
// Кадр-снимок OFI-вклада не даёт (нет предыдущего состояния).

interface Pressure extends EventBase {
  bidVolume: number; askVolume: number; // суммарные объёмы стакана, лоты
  ratio: number;                        // bid/(bid+ask) ∈ [0..1]; пустой стакан → 0.5
  history: { timestamp: string; ratio: number }[]; // последние 60 с, 1 точка/сек
}

interface Status {
  securityId: string | null; // null — статус бека/upstream в целом
  state: "live" | "reconnecting" | "error";
  message: string | null;
}
```

## 2. REST
```ts
GET /api/health → { status: "ok" }

GET /api/securities?query=SBER → SecurityDto[]   // ничего не найдено → 200 []
interface SecurityDto { id: string; name: string; board: 0 | 1 | 2; decimals: number }

GET /api/history/pressure?securityId=&minutes=30 →
  { securityId, points: { timestamp, ratio }[] }

GET /api/history/ofi?securityId=&minutes=30 →
  { securityId, windowSeconds, points: { timestamp, value, windowSum }[] }
```
- 1 точка в секунду; minutes 1..1440 (default 30), до 86400 точек.
- value = Σ OFI-вкладов за секунду; windowSum = скользящее окно на конец секунды.
- Пропущенная секунда = разрыв данных (обрыв upstream): рисовать дырку, не интерполировать.
- История переживает реконнекты upstream. Нет данных → 200 с points: [].
- securityId кодировать через encodeURIComponent (@ → %40).
- Ошибки: { error: string, message: string }; 400 — неизвестный id / minutes вне диапазона;
  503 — Cassandra недоступна.

## 3. Правила фронта
1. График windowSum: из live брать последнее событие каждой секунды — ряд совпадает с history 1:1.
2. reset: true — НЕ стирать график: перезапросить /api/history/* и заменить серию;
   между точками до и после разрыва — дырка.
3. reconnecting — лоадер поверх последних данных; error — плашка с message; белого экрана нет.
4. Рендер через rAF: события в буфер, отрисовка раз в кадр.
5. Dev-порт строго 5173 (vite server.strictPort: true) — под него настроен CORS бека.

## Changelog 0.2 → 0.3
- Лимит истории: до 86400 точек (24 часа).

## Changelog 0.1 → 0.2
- Добавлены OrderBook, /api/history/ofi, /api/health, Status.securityId (nullable).
- type удалён у всех событий.
- Окно OFI: скользящие 60 с; windowSeconds в Ofi и в history.
- reset: вместо «очистить историю» — «перезапросить history»; окно и история переживают реконнект.
- state replay убран (replay-режима не будет).
- Лимит истории: до 3600 точек (60 мин).
