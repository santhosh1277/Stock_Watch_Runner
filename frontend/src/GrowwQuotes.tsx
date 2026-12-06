import { useEffect, useState } from 'react';
import { apiUrl } from './screening';

interface Quotes {
  status: string;
  trades: { symbol: string; price: number; tradedAtUtc: string }[];
}

const prices = new Intl.NumberFormat('en-IN', { style: 'currency', currency: 'INR' });
const times = new Intl.DateTimeFormat('en-IN', {
  dateStyle: 'medium', timeStyle: 'medium', timeZone: 'Asia/Kolkata',
});

export function GrowwQuotes() {
  const [quotes, setQuotes] = useState<Quotes | null>(null);
  useEffect(() => {
    const controller = new AbortController();
    let timer: ReturnType<typeof setTimeout>;
    async function refresh() {
      try {
        const response = await fetch(apiUrl('/quotes/groww'), {
          signal: AbortSignal.any([controller.signal, AbortSignal.timeout(8000)]), cache: 'no-store',
        });
        if (!response.ok) throw new Error();
        const value: Quotes = await response.json();
        if (controller.signal.aborted) return;
        setQuotes(value);
        if (value.status === 'disabled') return;
      } catch {
        if (controller.signal.aborted) return;
        setQuotes(previous => previous && { status: 'incomplete', trades: [] });
      }
      timer = setTimeout(refresh, 15_000);
    }
    void refresh();
    return () => { controller.abort(); clearTimeout(timer); };
  }, []);

  if (!quotes || quotes.status === 'disabled') return null;
  return (
    <section className="stock-panel" aria-label="Groww NSE quotes" style={{ marginBottom: 20 }}>
      <h2>Groww · NSE last trades</h2>
      <p className="detail-subtitle">Trade times in IST. Prices can remain unchanged outside market hours.</p>
      {quotes.status === 'loading' && <p role="status">Fetching quotes…</p>}
      {quotes.status === 'authorization_required' && <p role="alert">Check your Groww subscription and restart with a fresh access token.</p>}
      {quotes.status === 'invalid_symbols' && <p role="alert">Configure one to five NSE symbols.</p>}
      {quotes.status === 'incomplete' && <p role="status">Some quotes are unavailable. Retrying…</p>}
      <ul className="watchlist">
        {quotes.trades.map(trade => (
          <li key={trade.symbol}>
            <strong>{trade.symbol}</strong>
            <span>{prices.format(trade.price)}</span>
            <time dateTime={trade.tradedAtUtc}>{times.format(new Date(trade.tradedAtUtc))}</time>
          </li>
        ))}
      </ul>
    </section>
  );
}
