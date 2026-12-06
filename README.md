# Stock Watch Runner

Stock Watch Runner screens Indian equities after the close and publishes a ranked research snapshot for a UI. Scores are rule-based research signals. They do not predict or guarantee returns or constitute investment advice.

## Run locally

On Windows, install the .NET 8 SDK and Node.js 22.12+ or 20.19+. Start Docker Desktop for the local PostgreSQL service, or configure an existing PostgreSQL server with `ConnectionStrings__StockWatch`. From the repository root, run:

```powershell
.\Start-StockWatch.ps1
```

Open `http://localhost:5140/`. The launcher starts PostgreSQL when using Compose, builds the frontend, and starts the API. In Development, the API serves the built frontend and API on the same address.

### Visual Studio and frontend development

For F5 in Visual Studio, select the API project's **http** profile. Start PostgreSQL before launching the profile. Build the frontend first with `npm ci` and `npm run build` from `frontend`. Without a built frontend, the API's root opens the health endpoint.

```powershell
docker compose up -d --wait db
dotnet run --project backend/StockWatch.Api --launch-profile http
```

The Development profile uses the Compose database on localhost port 5432. If PostgreSQL is already running on that port, use the existing server and override the connection string in the API terminal or your local secret store.

```powershell
$env:ConnectionStrings__StockWatch = 'Host=localhost;Port=5432;Database=stockwatch;Username=postgres;Password=YOUR_LOCAL_PASSWORD'
```

The API waits up to 20 seconds for PostgreSQL, then applies migrations. Set `Database__StartupTimeoutSeconds` for a slower startup. If startup reports that PostgreSQL is unreachable, verify the server is listening on the configured host and port, then restart the API. If Visual Studio paused on the connection exception, start PostgreSQL before restarting the debugger.

With the default demo provider, visit `http://localhost:5140/api/screening/latest`. Demo prices and fundamentals are synthetic. Start the frontend in a second terminal with Node.js 22.12+ or 20.19+:

```powershell
cd frontend
npm ci
npm run dev
```

Open `http://localhost:5173`. Vite proxies `/api` to `http://localhost:5140` by default. Override the proxy target with `STOCKWATCH_API_TARGET` if your API runs on a different port.

Run `npm test` and `npm run build` from `frontend`. Select a ranked symbol to view its completed closing prices. The detail view uses `GET /api/stocks/{symbol}`, and the watchlist uses `GET /api/watchlist` plus `POST` and `DELETE` on `/api/watchlist/{symbol}`. Delayed-feed symbols need the catalog persistence from [PR #3](https://github.com/santhosh1277/Stock_Watch_Runner/pull/3) to appear in the detail and watchlist endpoints.

For deployment, serve `frontend/dist` and route `/api` to the backend on the same origin. If you deploy the API separately, set `VITE_API_BASE_URL` when building the frontend and set `Frontend__Origin` on the API to the frontend origin.

## Groww NSE quotes

With an active Groww Trading API subscription, generate an access token in Groww under Settings → Trading APIs. Start the app with `./Start-StockWatch.ps1 -Groww` and enter the token at the masked local prompt. For an existing database set `ConnectionStrings__StockWatch` first. Direct API launches can use the server environment variable `Groww__AccessToken`. Restart with a new token after expiry.

The optional panel polls `GET /api/quotes/groww` every 15 seconds. The backend reads the [Groww quote API](https://groww.in/trade-api/docs/curl/live-data) for RELIANCE, TCS and INFY by default. Override `Groww__Symbols` with one to five comma-separated NSE cash symbols. Prices show the exchange trade time. The screening scores and history still use the separately configured daily provider. Use this integration locally with your own account.

## Configure the universe and feed

| Environment variable | Default | Purpose |
| --- | --- | --- |
| `MarketData__Provider` | `demo` | `demo`, `csv`, or `httpcsv` |
| `MarketData__CsvPath` | — | File path for a local historical CSV |
| `MarketData__FeedUrl` | — | HTTPS endpoint serving normalized daily CSV for `httpcsv` |
| `MarketData__FeedToken` | — | Optional bearer token, supplied through secrets |
| `Screening__Symbols` | Provider universe | Comma-separated exchange symbols, for example `RELIANCE,TCS,INFY,HDFCBANK,M&M` |
| `Screening__MinimumScore` | `60` | Minimum research score, from 0 to 100 |
| `Screening__MinimumHistory` | `50` | Minimum session bars, from 50 to 1,000 |
| `Screening__PublishAfterIst` | `16:30` | India time cutoff in 24-hour `HH:mm` |
| `Screening__RetryMinutes` | `5` | Refresh check interval, from 1 to 60 minutes |
| `Screening__Enabled` | `true` | Enable the scheduled worker |
| `MarketCalendar__Holidays` | — | Comma-separated full-market closures in `yyyy-MM-dd` |
| `MarketCalendar__SpecialSessions` | — | Comma-separated exceptional trading dates in `yyyy-MM-dd` |
| `Frontend__Origin` | `http://localhost:5173` | Allowed origin for cross-origin UI requests |

Use one unambiguous exchange symbol per equity. The sample universe is illustrative. Populate the exchange calendar for the intended market and keep it current. Special sessions use the configured cutoff. Increase the cutoff for feeds that publish later.

Both CSV sources use the required columns `Symbol,Date,Open,High,Low,Close,Volume`. Use dates in `yyyy-MM-dd`, prices in INR and volume in shares. Optional metadata includes `CompanyName,Sector,MarketCapCrores,PeRatio,PbRatio,ReturnOnEquity,DebtToEquity`. Put current, point-in-time fundamentals on the first row for each symbol and provide ROE in percentage points. Supply one completed bar per symbol and date, with consistent corporate-action adjustment across the OHLC series. Source at least 200 sessions per symbol to compute the long moving average and avoid the short-history penalty. The HTTPS provider accepts up to 10 MB and the CSV parser accepts up to 100,000 rows. Serve the normalized file from a trusted vendor adapter or your own authorized feed gateway.

### Data labels

| API value | Meaning |
| --- | --- |
| `DEMO` | Synthetic prices and fundamentals |
| `HISTORICAL_CSV` | Completed daily bars from a local file |
| `DELAYED_EOD` | Completed daily bars retrieved from the HTTPS feed |

The UI can receive fresh screening results as soon as it polls again. Every price in a snapshot is a completed daily close. Live exchange quotes require a separate real-time feed integration and a licence covering display to the intended audience. An HTTPS feed can be licensed and still deliver end-of-day data. See [NSE market data products](https://www.nseindia.com/market-data/real-time-data-subscription).

## UI contract

Poll `GET /api/screening/latest` approximately every 30–60 seconds. Keep the last response and let the browser revalidate, or send its `ETag` as `If-None-Match`. A `304` means reuse the previous response. Before the first snapshot, `503` reports `awaiting_snapshot` with `Retry-After` in seconds. If the worker is disabled, `503` reports `disabled`.

A `200` includes:

- `snapshot.id`, `publishedAtUtc`, `sessionDate` and `dataMode`. Publication time is when this API generated the snapshot. Session date is the India trading session represented by the prices.
- `expectedSession` and `isStale`. Display the labelled last successful snapshot with a stale indicator when its session predates the expected session.
- `universeSize`, `currentSymbolCount`, `excludedSymbols` and ranked `candidates` inside the snapshot. Exclusions cover missing symbols, older bars and insufficient history. A current snapshot with fewer current symbols than universe members has partial coverage. A candidate omitted by the score threshold does not count as a coverage exclusion.
- `scoreDisclaimer`. Show it alongside the rankings. Each candidate contains `rank` and `stock`, with score, risk, reasons, source mode, session and indicators.

The worker scans at startup using the latest expected completed session. After the configured India cutoff on a trading day, the target moves forward. Failed or incomplete loads are retried. Older input cannot replace a newer snapshot. Snapshots are cached in memory per API instance and rebuilt from the feed after a restart. Use a single API instance for consistent snapshot versions. The CSV and HTTPS workers save each published session's current universe stocks and their bars to the PostgreSQL catalog before publishing the snapshot. Local CSV stocks retain the historical CSV label, and HTTPS stocks retain the delayed end-of-day label. The stock detail and watchlist endpoints can then use ranked feed symbols. A manual CSV upload that includes a feed-managed symbol returns `409 Conflict` to preserve the feed's provenance. Schedule the screening feed through the configured file or HTTPS endpoint.

## Ranking methodology

The existing engine combines 20- and 50-session moving-average trend, MACD, RSI, relative volume and available fundamentals. It applies penalties for short histories, missing fundamentals, low liquidity, high ATR relative to price and high leverage. The output also exposes a 200-session moving average where history permits. Candidates are sorted by descending score, lower risk, then symbol. News sentiment remains unavailable. Scores have not been calibrated to expected returns.
