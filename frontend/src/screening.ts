export interface RankedStock {
  rank: number;
  stock: {
    symbol: string;
    companyName: string;
    sector: string;
    price: number;
    dailyChangePercent: number;
    researchScore: number;
    risk: string;
    reason: string;
    rsi: number | null;
    relativeVolume: number | null;
  };
}

export interface ScreeningSnapshot {
  snapshot: {
    id: string;
    publishedAtUtc: string;
    sessionDate: string;
    dataMode: string;
    universeSize: number;
    currentSymbolCount: number;
    excludedSymbols: string[];
    candidates: RankedStock[];
  };
  expectedSession: string;
  isStale: boolean;
  scoreDisclaimer: string;
}

export type ScreeningResponse =
  | { kind: 'snapshot'; data: ScreeningSnapshot; etag: string | null }
  | { kind: 'unchanged' }
  | { kind: 'awaiting' | 'disabled'; dataMode: string; expectedSession: string; retryMs: number };

export const POLL_INTERVAL = 45_000;

export function apiUrl(path: string) {
  const base = (import.meta.env.VITE_API_BASE_URL ?? '').replace(/\/+$/, '');
  return `${base}/api${path}`;
}

export async function fetchScreening(
  etag: string | null,
  signal: AbortSignal,
): Promise<ScreeningResponse> {
  const response = await fetch(apiUrl('/screening/latest'), {
    signal,
    cache: 'no-store',
    headers: etag ? { 'If-None-Match': etag } : undefined,
  });

  if (response.status === 304 && etag) return { kind: 'unchanged' };
  if (response.status === 503) {
    const body = await response.json();
    if (body.status === 'awaiting_snapshot' || body.status === 'disabled') {
      const seconds = Number(response.headers.get('Retry-After'));
      return {
        kind: body.status === 'disabled' ? 'disabled' : 'awaiting',
        dataMode: body.dataMode,
        expectedSession: body.expectedSession,
        retryMs: seconds > 0 ? seconds * 1000 : POLL_INTERVAL,
      };
    }
  }
  if (!response.ok) throw new Error(`Screening API returned ${response.status}`);

  const data: ScreeningSnapshot = await response.json();
  if (!data.snapshot || !Array.isArray(data.snapshot.candidates)) {
    throw new Error('Screening API returned an invalid snapshot');
  }
  return { kind: 'snapshot', data, etag: response.headers.get('ETag') };
}

export function dataModeLabel(mode: string | undefined) {
  switch (mode) {
    case 'DELAYED_EOD': return 'Delayed end-of-day';
    case 'HISTORICAL_CSV': return 'Historical CSV';
    case 'DEMO': return 'Synthetic demo';
    default: return 'Source unavailable';
  }
}

export function filterCandidates(candidates: RankedStock[], query: string) {
  const term = query.trim().toLowerCase();
  return term ? candidates.filter(({ stock }) =>
    [stock.symbol, stock.companyName, stock.sector].some(value => value.toLowerCase().includes(term)),
  ) : candidates;
}
