import { apiUrl, type RankedStock } from './screening';

export interface PriceBar {
  date: string;
  close: number;
}

export interface StockDetail {
  summary: RankedStock['stock'] & { dataMode: string; priceSession: string | null };
  history: PriceBar[];
}

export interface WatchlistItem {
  symbol: string;
  addedAtUtc: string;
}

async function request(path: string, method: 'GET' | 'POST' | 'DELETE', signal: AbortSignal) {
  const response = await fetch(apiUrl(path), { method, signal, cache: 'no-store' });
  if (!response.ok) {
    if (response.status === 404) throw new Error('This stock is unavailable in the catalog.');
    throw new Error('The request could not be completed. Try again.');
  }
  return response;
}

export async function fetchStock(symbol: string, signal: AbortSignal): Promise<StockDetail> {
  const response = await request(`/stocks/${encodeURIComponent(symbol)}`, 'GET', signal);
  return response.json();
}

export async function fetchWatchlist(signal: AbortSignal): Promise<WatchlistItem[]> {
  const response = await request('/watchlist', 'GET', signal);
  return response.json();
}

export async function changeWatchlist(symbol: string, include: boolean, signal: AbortSignal) {
  await request(`/watchlist/${encodeURIComponent(symbol)}`, include ? 'POST' : 'DELETE', signal);
}

export function priceWindow(history: PriceBar[], sessions: number | 'all') {
  const ordered = [...history].sort((a, b) => a.date.localeCompare(b.date));
  return sessions === 'all' ? ordered : ordered.slice(-sessions);
}
