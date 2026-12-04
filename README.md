# Hack — дополнения для Cassandra: OFI + Pressure Gauge
Хакатон Lite-Invest × СБЕР 21, номинация 2. Бек на ASP.NET Core читает хабы Cassandra, нормализует цены и время, расчитывает метрики и отдаёт фронту готовые данные через SignalR. Фронт — TypeScript, Canvas + requestAnimationFrame.

- **OFI** (Cont–Kukanov–Stoikov) — дисбаланс потока заявок: вклады изменений лучших bid/ask за скользящее окно 60 с и агрессивные объёмы покупок/продаж из ленты сделок.
- **Pressure** — доля bid-объёма в суммарном объёме стакана: 0.5 — паритет, >0.5 — перевес покупателей, <0.5 — перевес продавцов. История до 24 ч, разрывы данных не интерполируются.

## Скриншоты и демо
![Доска](docs/screenshots/dark.png)

Демо-видео: docs/presentation/Демонстрация без звука.mp4

## Требования
.NET SDK 10 · Node.js 22+ · аккаунт Cassandra

## Запуск
```bash
cp .env.example .env    # заполнить CASSANDRA__EMAIL / CASSANDRA__PASSWORD
dotnet run --project backend/src/Hack.Api --urls http://localhost:5000
```
```bash
cd frontend && npm install && npm run dev    # http://localhost:5173
```
Проверка: `dotnet build && dotnet test` из директории backend.

Важно:
- Фронт строго на порту **5173** — под него настроен CORS бека
- Live-данные идут в торговые часы MOEX; вне сессии виден снимок стакана, лента пуста
- История метрик хранится в памяти и обнуляется при рестарте бека
- Одновременно до 4 инструментов на доске

## Конфигурация
Один `.env` в корне (в git не попадает): бек читает его через DotNetEnv.
```bash
CASSANDRA__EMAIL=...       # свой аккаунт Cassandra
CASSANDRA__PASSWORD=...
CASSANDRA__BASEURL=https://api-cassandra.lite-invest.com
VITE_API_URL=http://localhost:5000   # фронт; по умолчанию localhost:5000
```

## Источники данных (Cassandra API)
- SignalR `/hubs/orderBook` — стакан: снимок при подключении, далее дельты
- SignalR `/hubs/tick` — лента обезличенных сделок
- REST `/Security/{board}` — справочник по инструментам
- REST `/api/Authentication/login` / `refresh` — токен один на бек, продление на 80% срока

Обработка ошибок: `data:false` при HTTP 200, 400/401/429 (`retryAfter`), reconnect `min(1с·2^n, 15с)`, watchdog "молчаливого" соединения. На хакатон-аккаунтах доступен борд 0 (акции MOEX); числовые ID фьючерсов поддержаны кодом и тестами

## API бека (для фронта)
- SignalR `/hubs/market`: `Subscribe/Unsubscribe(securityId)` (несколько бумаг на соединение);
  события `OrderBook`, `Ofi`, `Pressure`, `Status`
- REST: `/api/health`, `/api/securities?query=`, `/api/history/ofi`, `/api/history/pressure`;
  схема — `/openapi/v1.json`

Полный контракт: `docs/contracts.md` (цены — decimal рубли, время — UTC ISO, camelCase).

## Структура
- `backend/src/Hack.Api` — SignalR-хаб для фронта, REST
- `backend/src/Hack.Core` — модели, расчёты (без зависимостей от ASP.NET)
- `backend/src/Hack.Cassandra` — клиенты Cassandra API
- `backend/tests` — юнит-тесты
- `frontend/packages` — shared, widget-ofi, widget-pressure, shell
- `docs` — контракты, заметки по API

## Тесты
Юнит-тесты покрывают: нормализацию цен, машину стакана, истечение окна, историю, парсеры кадров Cassandra и реестр подписок.

## Права
Проект разработан в рамках хакатона **Lite-Invest × СБЕР 21** (номинация 2 — создание дополнений для Cassandra, команда team-16, ноябрь 2026).

Согласно условиям хакатона исключительные права на исходный код и сопутствующие материалы переданы АО «Лайт-Инвест». Репозиторий опубликован автором с согласия правообладателя.

Роль автора: Кутлов Салават — backend (ASP.NET Core). Сокомандник: Курбанова Сабина — frontend (TypeScript, виджеты OFI и Pressure).