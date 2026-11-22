# Контракты взаимодействия: Backend ↔ Frontend

Версия: 0.1
Правило: любое изменение этого файла требует согласования всех участников команды в PR.

## 1. SignalR Hub: `/hubs/market`

Бекенд выступает агрегатором. Фронтенд не подключается к Cassandra напрямую.

### Клиент → Сервер
```ts
// Подписаться на обновления по конкретной бумаге
Subscribe(securityId: string): Promise<void>
// Отписаться
Unsubscribe(securityId: string): Promise<void>
```

### Сервер → Клиент (события)
Все события содержат общий заголовок для синхронизации.
```ts
interface MarketEventBase {
  securityId: string;   // "SBER@TQBR" или "5551932" (фьючерс)
  timestamp: string;    // UTC ISO 8601
  reset: boolean;       // true = первый кадр после реконнекта: сбросить локальное состояние/историю
}

// 1. Дисбаланс потока заявок (Order Flow Imbalance) — виджет A
interface OfiUpdate extends MarketEventBase {
  type: "ofi";
  currentImbalance: number; // дисбаланс последнего изменения (+/-)
  windowSum: number;        // суммарный дисбаланс за скользящее окно
  buyVolume: number;        // агрессивный объём покупок за окно
  sellVolume: number;       // агрессивный объём продаж за окно
}

// 2. Давление стакана (Order Book Pressure) — виджет B
interface PressureUpdate extends MarketEventBase {
  type: "pressure";
  bidVolume: number;
  askVolume: number;
  ratio: number;            // bidVolume / (bidVolume + askVolume), 0..1
  history: PressurePoint[]; // последние 60 точек (1 точка/сек)
}

interface PressurePoint {
  timestamp: string;
  ratio: number;
}

// 3. Статус соединения (UI-индикатор в шапке)
interface StatusUpdate {
  type: "status";
  state: "live" | "reconnecting" | "replay" | "error";
  message?: string;
}
```

## 2. REST API (Бекенд → Фронтенд)

Первичная инициализация (история, справочник).

`GET /api/securities?query={string}`
```ts
interface SecurityDto {
  id: string;       // "SBER@TQBR" или числовой ID
  name: string;     // "Сбербанк"
  board: number;    // 0 (TQBR), 1 (FORTS), 2 (CETS)
  decimals: number;
}
```

`GET /api/history/pressure?securityId={string}&minutes={number}`
```ts
interface PressureHistoryResponse {
  securityId: string;
  points: PressurePoint[]; // до 1000 точек
}
```

## 3. Правила обработки данных (для фронтенда)

- `reset: true` → очистить локальные массивы истории и перерисовать виджет с нуля.
- `state === "reconnecting"` → показать лоадер, не удаляя последние известные данные.
- Все цены и объёмы от бекенда уже нормализованы (учтены `decimals`), приводить их не нужно.

## 4. Открытые вопросы (на согласование команды)

1. Расхождение модели ↔ пример: в примере есть событие `OrderBook`, `GET /api/history/ofi`, `GET /api/health` и `securityId` в `Status`; в моделях их нет. Предложение: считать пример источником правды и дополнить модели.
2. Поле `type`: в моделях есть у `Ofi`/`Pressure`, в примере отсутствует (кроме `Status`). Предложение: убрать `type` — дискриминатор и так имя события SignalR.
3. Окно `windowSum` / `buyVolume` / `sellVolume`: секунды или тики, длина по умолчанию? Нужно для подписи в UI.
4. Точка `/api/history/ofi` — это `windowSum` на конец секунды? (чтобы history и live были одним непрерывным графиком)
5. После `reset: true` можно перезапросить `/api/history/ofi`, чтобы график не пустел после реконнекта?
6. CORS на беке: разрешить origin фронта `http://localhost:5173` с credentials (иначе SignalR не подключится).