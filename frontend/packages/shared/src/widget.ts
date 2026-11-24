import type { OfiEvent, OrderBookEvent, PressureEvent, StatusEvent } from './types';

export interface Widget {
  mount(container: HTMLElement): void;
  onSecurityChanged?(securityId: string): void;
  onOrderBook?(e: OrderBookEvent): void;
  onOfi?(e: OfiEvent): void;
  onPressure?(e: PressureEvent): void;
  onStatus?(e: StatusEvent): void;
  dispose?(): void;
}