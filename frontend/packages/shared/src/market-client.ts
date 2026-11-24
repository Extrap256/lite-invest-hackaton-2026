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
  private current: string | null = null;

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
      if (this.current) await this.conn.invoke('Subscribe', this.current); // сервер забыл подписку
    });
    this.conn.onclose(() => handlers.onConnection?.('error'));
  }

  get securityId(): string | null { return this.current; }

  async start(): Promise<void> { await this.conn.start(); }

  async subscribe(securityId: string): Promise<void> {
    if (this.current === securityId) return;
    if (this.current) await this.conn.invoke('Unsubscribe', this.current);
    this.current = securityId;
    await this.conn.invoke('Subscribe', securityId);
  }
}