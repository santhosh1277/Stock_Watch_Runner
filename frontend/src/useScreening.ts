import { useEffect, useRef, useState } from 'react';
import { fetchScreening, POLL_INTERVAL, type ScreeningResponse, type ScreeningSnapshot } from './screening';

interface ScreeningState {
  data: ScreeningSnapshot | null;
  pending: Extract<ScreeningResponse, { retryMs: number }> | null;
  refreshing: boolean;
  error: boolean;
}

export function useScreening() {
  const [state, setState] = useState<ScreeningState>({
    data: null, pending: null, refreshing: true, error: false,
  });
  const refresh = useRef<() => void>(() => {});

  useEffect(() => {
    const lifecycle = new AbortController();
    let timer: ReturnType<typeof setTimeout>;
    let etag: string | null = null;
    let inFlight = false;

    async function load() {
      if (inFlight) return;
      clearTimeout(timer);
      inFlight = true;
      let delay = POLL_INTERVAL;
      setState(previous => ({ ...previous, refreshing: true }));

      try {
        const signal = AbortSignal.any([lifecycle.signal, AbortSignal.timeout(10_000)]);
        const result = await fetchScreening(etag, signal);
        if (lifecycle.signal.aborted) return;
        if (result.kind === 'snapshot') {
          etag = result.etag;
          setState({ data: result.data, pending: null, refreshing: false, error: false });
        } else if (result.kind === 'unchanged') {
          setState(previous => ({ ...previous, pending: null, refreshing: false, error: false }));
        } else {
          delay = result.retryMs;
          setState(previous => ({ ...previous, pending: result, refreshing: false, error: false }));
        }
      } catch {
        if (!lifecycle.signal.aborted) {
          setState(previous => ({ ...previous, refreshing: false, error: true }));
        }
      } finally {
        inFlight = false;
        if (!lifecycle.signal.aborted) timer = setTimeout(load, delay);
      }
    }

    refresh.current = load;
    void load();
    return () => {
      lifecycle.abort();
      clearTimeout(timer);
    };
  }, []);

  return { ...state, refresh: () => refresh.current() };
}
