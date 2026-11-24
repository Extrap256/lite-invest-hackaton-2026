export interface EventBase { securityId: string; timestamp: string; reset: boolean; }

export interface PriceLevel { price: number; volume: number; }

export interface OrderBookEvent extends EventBase {
  isSnapshot: boolean;
  bids: PriceLevel[];              // по убыванию цены
  asks: PriceLevel[];              // по возрастанию
  bestBid: number | null;
  bestAsk: number | null;
}

export interface OfiEvent extends EventBase {
  currentImbalance: number;
  windowSum: number;
  windowSeconds: number;
  buyVolume: number;
  sellVolume: number;
}

export interface PressurePoint { timestamp: string; ratio: number; }

export interface PressureEvent extends EventBase {
  bidVolume: number;
  askVolume: number;
  ratio: number;                   // 0..1, пустой стакан → 0.5
  history: PressurePoint[];        // последние 60 с, 1 точка/сек
}

export type ConnectionState = 'live' | 'reconnecting' | 'error';

export interface StatusEvent {
  securityId: string | null;
  state: ConnectionState;
  message: string | null;
}

export interface SecurityDto { id: string; name: string; board: 0 | 1 | 2; decimals: number; }

export interface OfiHistoryPoint { timestamp: string; value: number; windowSum: number; }
export interface OfiHistoryResponse { securityId: string; windowSeconds: number; points: OfiHistoryPoint[]; }
export interface PressureHistoryResponse { securityId: string; points: PressurePoint[]; }