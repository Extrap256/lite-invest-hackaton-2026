# Hack — дополнения для Cassandra: OFI + Pressure Gauge

Хакатон Lite-Invest, номинация 2. Бек на ASP.NET Core читает хабы Cassandra, нормализует данные, считает OFI и давление стакана и отдаёт фронту готовые метрики через SignalR.

## Требования
.NET SDK 10 · Node.js 22+

## Запуск
```bash
cp .env.example .env    # заполнить CASSANDRA__EMAIL / CASSANDRA__PASSWORD
dotnet run --project backend/src/Hack.Api --urls http://localhost:5000
```
```bash
cd frontend && npm install && npm run dev    # http://localhost:5173
```
Проверка: `dotnet build && dotnet test` из директории backend.

## Конфигурация
Один `.env` в корне (в git не попадает): бек читает его через DotNetEnv

## Структура
- `backend/src/Hack.Api` — SignalR-хаб для фронта, REST
- `backend/src/Hack.Core` — модели, расчёты (без зависимостей от ASP.NET)
- `backend/src/Hack.Cassandra` — клиенты Cassandra API
- `backend/tests` — юнит-тесты
- `frontend/packages` — shared (типы+SDK), widget-ofi, widget-pressure, shell
- `docs` — контракты, заметки по API
