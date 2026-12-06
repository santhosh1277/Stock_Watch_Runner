import { useRef, useState } from 'react';
import { createRoot } from 'react-dom/client';
import { dataModeLabel, filterCandidates, type RankedStock } from './screening';
import { useScreening } from './useScreening';
import { StockPanel, WatchlistPanel } from './StockPanels';
import { useWatchlist } from './useWatchlist';
import { GrowwQuotes } from './GrowwQuotes';
import './styles.css';

const sessionFormat = new Intl.DateTimeFormat('en-IN', {
  day: 'numeric', month: 'short', year: 'numeric', timeZone: 'UTC',
});
const publishFormat = new Intl.DateTimeFormat('en-IN', {
  day: 'numeric', month: 'short', hour: 'numeric', minute: '2-digit',
  timeZone: 'Asia/Kolkata', timeZoneName: 'short',
});
const rupees = new Intl.NumberFormat('en-IN', { style: 'currency', currency: 'INR' });
const oneDecimal = new Intl.NumberFormat('en-IN', { maximumFractionDigits: 1 });
const changeFormat = new Intl.NumberFormat('en-IN', {
  minimumFractionDigits: 2, maximumFractionDigits: 2, signDisplay: 'exceptZero',
});

function sessionDate(date?: string) {
  return date ? sessionFormat.format(new Date(`${date}T00:00:00Z`)) : '—';
}

function StocksTable({ candidates, onSelect }: {
  candidates: RankedStock[];
  onSelect: (symbol: string, trigger: HTMLButtonElement) => void;
}) {
  return (
    <table aria-label="Ranked stocks">
      <thead>
        <tr>
          <th scope="col">Rank</th>
          <th scope="col">Stock</th>
          <th scope="col" className="number">Close</th>
          <th scope="col" className="number optional">Day change</th>
          <th scope="col" className="number optional">RSI</th>
          <th scope="col" className="optional">Risk</th>
          <th scope="col" className="number">Score</th>
        </tr>
      </thead>
      <tbody>
        {candidates.map(({ rank, stock }) => (
          <tr key={stock.symbol}>
            <td className="rank">{rank}</td>
            <th scope="row">
              <button type="button" className="stock-link symbol" title={stock.companyName}
                onClick={event => onSelect(stock.symbol, event.currentTarget)}>{stock.symbol}</button>
              <span className="company">{stock.companyName}</span>
            </th>
            <td className="number price">{rupees.format(stock.price)}</td>
            <td className={`number optional ${stock.dailyChangePercent > 0 ? 'gain' : stock.dailyChangePercent < 0 ? 'loss' : ''}`}>
              {changeFormat.format(stock.dailyChangePercent)}%
            </td>
            <td className="number optional">{stock.rsi == null ? '—' : oneDecimal.format(stock.rsi)}</td>
            <td className="optional"><span className="risk">{stock.risk}</span></td>
            <td className="number"><span className="score">{oneDecimal.format(stock.researchScore)}</span></td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}

function App() {
  const { data, pending, error, refreshing, refresh } = useScreening();
  const watchlist = useWatchlist();
  const [query, setQuery] = useState('');
  const [selected, setSelected] = useState<string | null>(null);
  const detailTrigger = useRef<HTMLButtonElement>(null);
  const rankingsHeading = useRef<HTMLHeadingElement>(null);
  function selectStock(symbol: string, trigger: HTMLButtonElement) {
    detailTrigger.current = trigger;
    if (selected === symbol) document.getElementById('stock-heading')?.focus();
    else setSelected(symbol);
  }
  function closeStock() {
    setSelected(null);
    if (detailTrigger.current?.isConnected) detailTrigger.current.focus();
    else rankingsHeading.current?.focus();
  }
  const snapshot = data?.snapshot;
  const candidates = snapshot?.candidates ?? [];
  const visible = filterCandidates(candidates, query);
  const mode = snapshot?.dataMode ?? pending?.dataMode;
  const partial = snapshot && snapshot.currentSymbolCount < snapshot.universeSize;
  const freshness = data?.isStale ? 'Stale snapshot' :
    error || pending ? (snapshot ? 'Last received' : pending?.kind === 'disabled' ? 'Screening disabled' :
      error ? 'Service unavailable' : 'Awaiting snapshot') :
      snapshot ? 'Current session' : 'Awaiting snapshot';

  return (
    <>
      <header className="masthead">
        <div className="shell brand">
          <span className="mark" aria-hidden="true"><i /><i /><i /></span>
          Stock Watch
        </div>
      </header>
      <main className="shell">
        <div className="page-heading">
          <div>
            <h1>Equity screener</h1>
            <p>Ranked research signals for Indian equities.</p>
          </div>
          <button type="button" className="refresh" onClick={refresh} disabled={refreshing}>
            <span aria-hidden="true">↻</span> {refreshing ? 'Checking…' : 'Refresh'}
          </button>
        </div>

        <GrowwQuotes />
        <section className="snapshot" aria-label="Market data snapshot">
          <div className="snapshot-top">
            <span className="snapshot-name">Screening snapshot</span>
            <div className="badges">
              <span className="badge source">{dataModeLabel(mode)}</span>
              <span className={`badge ${freshness === 'Current session' ? 'current' : 'waiting'}`}>
                <span className="dot" aria-hidden="true" />{freshness}
              </span>
            </div>
          </div>
          <dl className="metrics">
            <div><dt>Market session</dt><dd>{sessionDate(snapshot?.sessionDate)}</dd></div>
            <div><dt>Published</dt><dd>{snapshot ? publishFormat.format(new Date(snapshot.publishedAtUtc)) : '—'}</dd></div>
            <div><dt>Universe coverage</dt><dd>{snapshot ? `${snapshot.currentSymbolCount} / ${snapshot.universeSize}` : '—'}</dd></div>
          </dl>
          <div className="notices" role="status">
            {error && <p>{snapshot ? 'Refresh failed. Showing the last received snapshot.' : 'The screening service is unavailable. Try refreshing.'}</p>}
            {!error && pending && (
              <p>{pending.kind === 'disabled' ? 'The screening service is disabled.' :
                `Waiting for the ${sessionDate(pending.expectedSession)} screening run.`}
                {snapshot ? ' Showing the last received snapshot.' : ''}
              </p>
            )}
            {data?.isStale && <p>Expected session {sessionDate(data.expectedSession)}. The rankings below use an older session.</p>}
            {partial && <p>Partial coverage. Some stocks have no bar for this snapshot’s session.</p>}
          </div>
        </section>

        {selected && <StockPanel key={selected} symbol={selected} watchlist={watchlist} onClose={closeStock} />}

        <section className="rankings" aria-labelledby="rankings-title">
          <div className="table-heading">
            <div>
              <h2 id="rankings-title" ref={rankingsHeading} tabIndex={-1}>Ranked stocks</h2>
              {snapshot && <p>{visible.length} of {candidates.length} candidates</p>}
            </div>
            {candidates.length > 0 && (
              <input aria-label="Search ranked stocks" type="search" placeholder="Search stocks"
                value={query} onChange={event => setQuery(event.target.value)} />
            )}
          </div>
          {visible.length > 0 ? <StocksTable candidates={visible} onSelect={selectStock} /> :
            <p className="empty">
              {snapshot ? (candidates.length ? 'No stocks match your search.' : 'No stocks met the screening criteria.') :
                error ? 'Rankings will appear once the service is available.' :
                  pending?.kind === 'disabled' ? 'Rankings are unavailable.' :
                    refreshing && !pending ? 'Loading the latest snapshot…' : 'Rankings will appear after the first screening run.'}
            </p>}
        </section>

        <WatchlistPanel watchlist={watchlist} onSelect={selectStock} />
        <footer className="disclaimer">
          {data?.scoreDisclaimer ?? 'Research scores are screening heuristics. They do not predict or guarantee returns.'}
        </footer>
      </main>
    </>
  );
}

createRoot(document.getElementById('root')!).render(<App />);
