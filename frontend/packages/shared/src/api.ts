import type { SecurityDto, OfiHistoryResponse, PressureHistoryResponse } from './types';

export class Api {
  private readonly baseUrl: string;

  constructor(baseUrl: string) {
    this.baseUrl = baseUrl;
  }

  private async get<T>(path: string): Promise<T> {
    const resp = await fetch(`${this.baseUrl}${path}`);
    if (!resp.ok) {
      let message = `HTTP ${resp.status}`;
      try { const body = await resp.json(); if (body?.message) message = body.message; } catch { /* не JSON */ }
      throw new Error(message);
    }
    return resp.json() as Promise<T>;
  }

  securities(query: string): Promise<SecurityDto[]> {
    return this.get(`/api/securities?query=${encodeURIComponent(query)}`);
  }

  ofiHistory(securityId: string, minutes = 30): Promise<OfiHistoryResponse> {
    return this.get(`/api/history/ofi?securityId=${encodeURIComponent(securityId)}&minutes=${minutes}`);
  }

  pressureHistory(securityId: string, minutes = 30): Promise<PressureHistoryResponse> {
    return this.get(`/api/history/pressure?securityId=${encodeURIComponent(securityId)}&minutes=${minutes}`);
  }
}