import { useEffect, useMemo, useRef, useState } from 'react';
import { priceWindow, type PriceBar } from './stocks';

const money = new Intl.NumberFormat('en-IN', { style: 'currency', currency: 'INR' });
const axisMoney = new Intl.NumberFormat('en-IN', { maximumFractionDigits: 2 });
const date = new Intl.DateTimeFormat('en-IN', {
  day: 'numeric', month: 'short', year: 'numeric', timeZone: 'UTC',
});

export function formatSession(value: string) {
  return date.format(new Date(`${value}T00:00:00Z`));
}

function draw(canvas: HTMLCanvasElement, bars: PriceBar[], low: number, high: number) {
  const width = canvas.clientWidth;
  const height = canvas.clientHeight;
  const context = canvas.getContext('2d');
  if (!width || !height || !context) return;

  const pixelRatio = window.devicePixelRatio || 1;
  canvas.width = Math.round(width * pixelRatio);
  canvas.height = Math.round(height * pixelRatio);
  context.scale(pixelRatio, pixelRatio);

  const top = 14;
  const bottom = height - 14;
  const inset = 7;
  const padding = high === low ? Math.max(high * .01, .01) : (high - low) * .1;
  const min = Math.max(0, low - padding);
  const max = high + padding;
  const y = (value: number) => bottom - (bottom - top) * ((value - min) / (max - min));
  const x = (index: number) => inset + index * (width - inset * 2 - 68) / (bars.length - 1);
  context.font = '12px system-ui, sans-serif';
  context.textBaseline = 'middle';
  for (let index = 0; index <= 4; index++) {
    const value = min + (max - min) * index / 4;
    const level = y(value);
    context.strokeStyle = '#30443b';
    context.beginPath();
    context.moveTo(inset, level);
    context.lineTo(width - 70, level);
    context.stroke();
    context.fillStyle = '#a4b7ae';
    context.fillText(axisMoney.format(value), width - 63, level, 61);
  }

  context.strokeStyle = '#a5eac5';
  context.lineWidth = 2;
  context.lineJoin = 'round';
  context.beginPath();
  context.moveTo(x(0), y(bars[0].close));
  for (let index = 1; index < bars.length; index++) {
    context.lineTo(x(index), y(bars[index].close));
  }
  context.stroke();
}

export function PriceHistory({ history }: { history: PriceBar[] }) {
  const [range, setRange] = useState<number | 'all'>(90);
  const canvas = useRef<HTMLCanvasElement>(null);
  const bars = useMemo(() => priceWindow(history, range), [history, range]);
  const low = bars.reduce((value, bar) => Math.min(value, bar.close), Infinity);
  const high = bars.reduce((value, bar) => Math.max(value, bar.close), -Infinity);

  useEffect(() => {
    const element = canvas.current;
    if (!element || bars.length < 2) return;
    const redraw = () => draw(element, bars, low, high);
    const observer = new ResizeObserver(redraw);
    observer.observe(element);
    redraw();
    return () => observer.disconnect();
  }, [bars, high, low]);

  if (!bars.length) return <p className="detail-notice">No completed prices are available for this stock.</p>;
  if (bars.length === 1) {
    return <p className="detail-notice">
      One closing price is available, {money.format(bars[0].close)} on {formatSession(bars[0].date)}.
    </p>;
  }

  const last = bars[bars.length - 1];
  return (
    <figure className="price-history">
      <div className="chart-heading">
        <h3>Closing price <span>INR</span></h3>
        <div className="ranges" role="group" aria-label="Chart range">
          {([30, 90, 'all'] as const).map(value => (
            <button type="button" key={value} aria-pressed={value === range} onClick={() => setRange(value)}>
              {value === 'all' ? 'All sessions' : `${value} sessions`}
            </button>
          ))}
        </div>
      </div>
      <canvas ref={canvas} role="img"
        aria-label={`Closing prices in rupees across ${bars.length} sessions, from ${formatSession(bars[0].date)} to ${formatSession(last.date)}.`} />
      <div className="chart-dates" aria-hidden="true"><span>{formatSession(bars[0].date)}</span><span>{formatSession(last.date)}</span></div>
      <figcaption>{bars.length} sessions · Low {money.format(low)} · High {money.format(high)} · Last {money.format(last.close)}</figcaption>
    </figure>
  );
}
