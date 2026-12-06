import { useEffect, useRef, useState } from 'react';
import { dataModeLabel } from './screening';
import { fetchStock, type StockDetail } from './stocks';
import { formatSession, PriceHistory } from './PriceHistory';
import type { useWatchlist } from './useWatchlist';

type Watchlist = ReturnType<typeof useWatchlist>;

export function StockPanel({ symbol, watchlist, onClose }: {
  symbol: string;
  watchlist: Watchlist;
  onClose: () => void;
}) {
  const [detail, setDetail] = useState<StockDetail | null>(null);
  const [error, setError] = useState('');
  const [attempt, setAttempt] = useState(0);
  const heading = useRef<HTMLHeadingElement>(null);
  const saved = watchlist.symbols?.includes(symbol) ?? false;

  useEffect(() => { heading.current?.focus(); }, []);
  useEffect(() => {
    const controller = new AbortController();
    const signal = AbortSignal.any([controller.signal, AbortSignal.timeout(10_000)]);
    setError('');
    fetchStock(symbol, signal).then(result => {
      if (!controller.signal.aborted) setDetail(result);
    }).catch(problem => {
      if (!controller.signal.aborted) {
        setError(signal.aborted ? 'The stock detail request timed out.' : problem.message);
      }
    });
    return () => controller.abort();
  }, [symbol, attempt]);

  return (
    <section className="stock-panel" aria-labelledby="stock-heading">
      <div className="chart-heading">
        <div>
          <h2 id="stock-heading" tabIndex={-1} ref={heading}>{symbol}</h2>
          {detail && <p className="detail-subtitle">{detail.summary.companyName} · {detail.summary.sector} · {detail.summary.risk} risk</p>}
        </div>
        <div className="stock-actions">
          {detail && (
            <button className="panel-button" type="button"
              disabled={!watchlist.symbols || watchlist.loading || watchlist.busy !== null}
              onClick={() => void watchlist.update(symbol, !saved)}>
              {watchlist.busy === symbol ? 'Saving…' : saved ? 'Remove from watchlist' : 'Add to watchlist'}
            </button>
          )}
          <button type="button" className="panel-button" onClick={onClose}>Close detail</button>
        </div>
      </div>
      {!detail && <div role="status" className="detail-notice">
        {error || 'Loading price history…'}
        {error && <button className="panel-button" type="button" onClick={() => setAttempt(value => value + 1)}>Retry</button>}
      </div>}
      {detail && watchlist.error && <p className="detail-notice" role="status">{watchlist.error}</p>}
      {detail && (
        <>
          <div className="detail-meta">
            <span className="badge source">{dataModeLabel(detail.summary.dataMode)}</span>
            {detail.summary.priceSession && <span>Latest close {formatSession(detail.summary.priceSession)}</span>}
          </div>
          <p className="detail-subtitle">{detail.summary.reason}</p>
          <PriceHistory history={detail.history} />
        </>
      )}
    </section>
  );
}

export function WatchlistPanel({ watchlist, onSelect }: {
  watchlist: Watchlist;
  onSelect: (symbol: string, trigger: HTMLButtonElement) => void;
}) {
  const { symbols, loading, busy, error, load, update } = watchlist;
  return (
    <section className="stock-panel" aria-labelledby="watchlist-heading">
      <div className="chart-heading">
        <h2 id="watchlist-heading">Watchlist</h2>
        <button className="panel-button" type="button" disabled={loading || busy !== null}
          onClick={() => void load()}>Refresh watchlist</button>
      </div>
      {error && <p className="detail-notice" role="alert">{error}</p>}
      {loading && !symbols && <p className="detail-notice" role="status">Loading watchlist…</p>}
      {symbols?.length === 0 && <p className="detail-notice">Open a stock to add it to your watchlist.</p>}
      {symbols && symbols.length > 0 && (
        <ul className="watchlist">
          {symbols.map(symbol => (
            <li key={symbol}>
              <button type="button" className="stock-link" onClick={event => onSelect(symbol, event.currentTarget)}>{symbol}</button>
              <button className="panel-button" type="button" aria-label={`Remove ${symbol} from watchlist`}
                disabled={loading || busy !== null} onClick={() => void update(symbol, false)}>
                {busy === symbol ? 'Removing…' : 'Remove'}
              </button>
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}
