import { useEffect, useRef, useState } from 'react';
import { changeWatchlist, fetchWatchlist } from './stocks';

export function useWatchlist() {
  const [symbols, setSymbols] = useState<string[] | null>(null);
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState<string | null>(null);
  const [error, setError] = useState('');
  const active = useRef<AbortController | null>(null);

  async function load() {
    if (active.current) return;
    const controller = new AbortController();
    active.current = controller;
    setLoading(true);
    setError('');
    try {
      const entries = await fetchWatchlist(AbortSignal.any([controller.signal, AbortSignal.timeout(10_000)]));
      if (!controller.signal.aborted) setSymbols(entries.map(entry => entry.symbol));
    } catch {
      if (!controller.signal.aborted) setError('Could not load the watchlist. Try again.');
    } finally {
      if (active.current === controller) {
        active.current = null;
        setLoading(false);
      }
    }
  }

  useEffect(() => {
    void load();
    return () => {
      active.current?.abort();
      active.current = null;
    };
  }, []);

  async function update(symbol: string, include: boolean) {
    if (active.current || !symbols) return;
    const controller = new AbortController();
    active.current = controller;
    setBusy(symbol);
    setError('');
    try {
      await changeWatchlist(symbol, include, AbortSignal.any([controller.signal, AbortSignal.timeout(10_000)]));
      if (!controller.signal.aborted) {
        setSymbols(current => {
          const rest = (current ?? []).filter(entry => entry !== symbol);
          return include ? [...rest, symbol] : rest;
        });
      }
    } catch {
      if (!controller.signal.aborted) {
        setError(`Could not ${include ? 'add' : 'remove'} ${symbol}. Refresh the watchlist to confirm its state.`);
      }
    } finally {
      if (active.current === controller) {
        active.current = null;
        setBusy(null);
      }
    }
  }

  return { symbols, loading, busy, error, load, update };
}
