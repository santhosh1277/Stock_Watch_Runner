import { afterEach, describe, expect, it, vi } from 'vitest';
import { dataModeLabel, fetchScreening, filterCandidates, type RankedStock } from './screening';

afterEach(() => vi.unstubAllGlobals());

describe('screening API', () => {
  it('sends the previous ETag and treats 304 as unchanged', async () => {
    const fetch = vi.fn().mockResolvedValue(new Response(null, { status: 304 }));
    vi.stubGlobal('fetch', fetch);

    await expect(fetchScreening('"snapshot-1"', new AbortController().signal))
      .resolves.toEqual({ kind: 'unchanged' });
    expect(fetch).toHaveBeenCalledWith('/api/screening/latest', expect.objectContaining({
      headers: { 'If-None-Match': '"snapshot-1"' },
    }));
  });

  it('uses the retry interval when the API is still preparing the first snapshot', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(Response.json({
      status: 'awaiting_snapshot',
      dataMode: 'DELAYED_EOD',
      expectedSession: '2026-12-04',
    }, { status: 503, headers: { 'Retry-After': '60' } })));

    await expect(fetchScreening(null, new AbortController().signal)).resolves.toEqual({
      kind: 'awaiting', retryMs: 60_000, dataMode: 'DELAYED_EOD', expectedSession: '2026-12-04',
    });
  });

  it('reports server failure instead of an empty successful result', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response(null, { status: 500 })));
    await expect(fetchScreening(null, new AbortController().signal)).rejects.toThrow('500');
  });
});

it('labels feed modes explicitly', () => {
  expect(dataModeLabel('DELAYED_EOD')).toBe('Delayed end-of-day');
  expect(dataModeLabel('DEMO')).toBe('Synthetic demo');
  expect(dataModeLabel('HISTORICAL_CSV')).toBe('Historical CSV');
  expect(dataModeLabel('LIVE')).toBe('Source unavailable');
});

it('filters by symbol, company or sector while preserving the original rank', () => {
  const candidates: RankedStock[] = [{
    rank: 3,
    stock: {
      symbol: 'TCS', companyName: 'Tata Consultancy Services', sector: 'Technology',
      price: 2500, dailyChangePercent: 0, researchScore: 65, risk: 'Medium',
      rsi: null, relativeVolume: null, reason: 'Moving average history available',
    },
  }];
  for (const query of [' TCS ', 'consultancy', 'TECHNOLOGY']) {
    expect(filterCandidates(candidates, query)).toEqual(candidates);
  }
  expect(filterCandidates(candidates, 'INFY')).toEqual([]);
});
