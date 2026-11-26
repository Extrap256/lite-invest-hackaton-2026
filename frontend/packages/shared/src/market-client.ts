import { HubConnectionBuilder, type HubConnection } from '@microsoft/signalr';
import type { ConnectionState, OfiEvent, OrderBookEvent, PressureEvent, StatusEvent } from './types';

export interface MarketHandlers {
  onOrderBook?(e: OrderBookEvent): void;
  onOfi?(e: OfiEvent): void;
  onPressure?(e: PressureEvent): void;
  onStatus?(e: StatusEvent): void;
  onConnection?(state: ConnectionState): void;
}

export class MarketClient {
  private readonly conn: HubConnection;
  private readonly subs = new Set<string>();

  constructor(baseUrl: string, handlers: MarketHandlers) {
    this.conn = new HubConnectionBuilder()
      .withUrl(`${baseUrl}/hubs/market`)
      // бесконечный reconnect: min(1с · 2^n, 15с) — как у upstream
      .withAutomaticReconnect({
        nextRetryDelayInMilliseconds: ctx => Math.min(1000 * 2 ** ctx.previousRetryCount, 15000),
      })
      .build();

    this.conn.on('OrderBook', (e: OrderBookEvent) => handlers.onOrderBook?.(e));
    this.conn.on('Ofi', (e: OfiEvent) => handlers.onOfi?.(e));
    this.conn.on('Pressure', (e: PressureEvent) => handlers.onPressure?.(e));
    this.conn.on('Status', (e: StatusEvent) => handlers.onStatus?.(e));

    this.conn.onreconnecting(() => handlers.onConnection?.('reconnecting'));
    this.conn.onreconnected(async () => {
      handlers.onConnection?.('live');
      // сервер забыл подписки упавшего соединения — переподписываем весь набор,
      // по одной бумаге на вызов
      for (const id of this.subs) await this.conn.invoke('Subscribe', id);
    });
    this.conn.onclose(() => handlers.onConnection?.('error'));
  }

  /** Все бумаги, на которые сейчас подписаны (для отладки и проверок shell). */
  get securityIds(): string[] { return [...this.subs]; }

  async start(): Promise<void> { await this.conn.start(); }

  async stop(): Promise<void> {
    this.subs.clear();
    await this.conn.stop();
  }

  async subscribe(id: string): Promise<void> {
    if (this.subs.has(id)) return;
    this.subs.add(id);
    await this.conn.invoke('Subscribe', id);
  }

  async unsubscribe(id: string): Promise<void> {
    if (!this.subs.delete(id)) return;
    await this.conn.invoke('Unsubscribe', id);
  }
}