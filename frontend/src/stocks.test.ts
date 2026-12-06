import { afterEach, expect, it, vi } from 'vitest';
import { changeWatchlist, fetchStock, fetchWatchlist, priceWindow } from './stocks';

afterEach(() => vi.unstubAllGlobals());

it('fetches a catalog stock with a URL-safe symbol', async () => {
  const detail = { summary: { symbol: 'M&M' }, history: [{ date: '2026-12-04', close: 1300 }] };
  const fetch = vi.fn().mockResolvedValue(Response.json(detail));
  vi.stubGlobal('fetch', fetch);
  const signal = new AbortController().signal;
  await expect(fetchStock('M&M', signal)).resolves.toEqual(detail);
  expect(fetch).toHaveBeenCalledWith('/api/stocks/M%26M', { method: 'GET', signal, cache: 'no-store' });
});

it('loads the watchlist and uses POST and DELETE for confirmed changes', async () => {
  const entries = [{ symbol: 'TCS', addedAtUtc: '2026-12-04T15:00:00Z' }];
  const fetch = vi.fn()
    .mockResolvedValueOnce(Response.json(entries))
    .mockResolvedValueOnce(Response.json({ symbol: 'TCS' }))
    .mockResolvedValueOnce(new Response(null, { status: 204 }));
  vi.stubGlobal('fetch', fetch);
  const signal = new AbortController().signal;
  await expect(fetchWatchlist(signal)).resolves.toEqual(entries);
  await changeWatchlist('TCS', true, signal);
  await changeWatchlist('TCS', false, signal);
  expect(fetch.mock.calls.map(([url, options]) => [url, options.method])).toEqual([
    ['/api/watchlist', 'GET'], ['/api/watchlist/TCS', 'POST'], ['/api/watchlist/TCS', 'DELETE'],
  ]);
});

it('rejects a missing stock or an unsuccessful watchlist update', async () => {
  const fetch = vi.fn()
    .mockResolvedValueOnce(new Response(null, { status: 404 }))
    .mockResolvedValueOnce(new Response(null, { status: 500 }));
  vi.stubGlobal('fetch', fetch);
  const signal = new AbortController().signal;
  await expect(fetchStock('MISSING', signal)).rejects.toThrow('unavailable in the catalog');
  await expect(changeWatchlist('TCS', true, signal)).rejects.toThrow('could not be completed');
});

it('selects the most recent sessions in date order without changing API data', () => {
  const old = { date: '2026-12-01', close: 100 };
  const middle = { date: '2026-12-02', close: 110 };
  const recent = { date: '2026-12-04', close: 120 };
  const history = [recent, old, middle];
  expect(priceWindow(history, 2)).toEqual([middle, recent]);
  expect(priceWindow(history, 'all')).toEqual([old, middle, recent]);
  expect(history).toEqual([recent, old, middle]);
});
