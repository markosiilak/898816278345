# Andmetekompass

An internal analysis tool for fuel retail staff (pricing and demand). It breaks the Estonian pump price into
product cost, excise, VAT and spread, forecasts prices and demand, and shows a price signal (drop likely or
not). It is not a customer-facing fuel advisor.

**Live: [fuel.siilak.com](https://fuel.siilak.com)**

> Product name: Andmetekompass (Data Compass). The code still uses `FuelPriceCompass`.
> Analysis letter: [readme-arendus.md](./readme-arendus.md).

## Views

| Route          | Content                                                                                                                                                                              |
| -------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| `/`            | Latest week per product, cost split, ingest health, 12-month diesel trend, county map                                                                                                |
| `/prices`      | Cost chart, 4-week forecast with 80% interval, price signal, week-by-week timeline                                                                                                   |
| `/electricity` | Monthly Elering spot price next to the retailer's electricity packages (hand-copied, dated)                                                                                          |
| `/demand`      | Market sales in litres, demand forecast, county table and map                                                                                                                        |
| `/ml`          | Ask about the forecast models: typed questions are answered by Google Gemini, which looks things up in the app's data, when a key is set; buttons and the fallback use keyword rules |

Products: Euro95, Diesel, HeatingOil, Lpg. Petrol 98 is not offered (`Euro98 = 5` is reserved); its sales still
show on `/demand`. The UI is in Estonian, English and Russian.

## Architecture

```
7 sources → ingestion (parsers, idempotent, isolated per source) → SQLite (App_Data/) → ASP.NET Core API → React app
```

- `src/FuelPriceCompass.Api` — .NET 10 minimal API, EF Core + SQLite, ML.NET FastTree.
- `src/FuelPriceCompass.Shared` — DTOs (`Contracts.cs`), mirrored by hand in `Web/src/api/types.ts`.
- `src/FuelPriceCompass.Web` — React 19, Vite 8, TypeScript, Mantine.
- `tests/FuelPriceCompass.Tests` — xUnit (62 tests). Frontend: Vitest (37 tests) and a browser smoke test (`e2e`).
- The database is filled from public sources, but some history cannot be downloaded again: `App_Data/` is
  gitignored and must never be deleted.

Key rules (details in [AGENTS.md](./AGENTS.md)):

- Price: retail = (product cost + excise + implied spread) × (1 + VAT).
- Forecasts predict changes, not levels. A tree model is served only if it wins the latest walk-forward window
  and most earlier windows; otherwise the naive baseline is served.
- One rule (`ForecastService.Assess`) produces both the signal and its explanation.
- Ingestion runs twice a day; at startup only if the stored data is older than 12 hours.
- `POST /api/refresh` needs `X-Api-Key` outside Development.
- Feedback is anonymous: product, signal and answer only.
- Optional Gemini on `/ml`: set `Gemini__ApiKey` in `.env` (local) or the server environment. Gemini may call read-only lookup
  functions (prices, sales, counties, forecasts, electricity, data freshness); only the question and those results
  go to Google. Feedback comments and ingest messages are not reachable. The question is not stored or logged. Without a key the page uses keyword rules.
- Responses are compressed (Brotli/gzip). Hashed assets are cached for a year, `index.html` is revalidated, and
  `GET /api/*` is cached for a minute. Both forecasts are cached until the next ingest.

## Run locally

```bash
export PATH="$HOME/.dotnet:$PATH" DOTNET_ROOT="$HOME/.dotnet"
npm run dev        # API on :5080, web app on :7100
```

The first run catches up by itself when the database is empty, or call `POST /api/refresh`. Secrets go in `.env`
(gitignored), for example `Admin__ApiKey`.

Checks:

```bash
dotnet build FuelPriceCompass.slnx && dotnet test tests/FuelPriceCompass.Tests
dotnet format FuelPriceCompass.slnx --verify-no-changes
# in src/FuelPriceCompass.Web:
npm run typecheck && npm run lint && npm run format:check && npm test && npm run build
npm run e2e        # needs the API and Vite running
```

After an API change: update `openapi/openapi.json` from `/openapi/v1.json`, then `npm run api:types`.

## API

| Endpoint                                                     | Purpose                                                                                        |
| ------------------------------------------------------------ | ---------------------------------------------------------------------------------------------- |
| `GET /api/health`                                            | Row counts, last ingest run, failed and stale sources                                          |
| `GET /api/prices`                                            | Weekly retail series (`product`, `from`, `withTaxes`)                                          |
| `GET /api/decomposition`                                     | Cost split and formula (`product`, `from`, `take`, `offset`, `order`)                          |
| `GET /api/forecast`                                          | Price forecast, 80% interval, backtest metrics (`product`, `horizon`)                          |
| `GET /api/recommendation`                                    | Price signal `wait` / `fill-now` (`product`, `tank`)                                           |
| `GET /api/sales`                                             | Monthly litres, 12-month totals and changes (`months`)                                         |
| `GET /api/demand-forecast`                                   | Demand forecast with 80% band (`product`, `horizon`)                                           |
| `GET /api/electricity`                                       | Monthly average spot price, c/kWh without VAT (`months`)                                       |
| `POST /api/refresh`                                          | Run ingestion (header `X-Api-Key`)                                                             |
| `POST /api/ask`                                              | Question about the models; answered by Gemini, or `source: unavailable` without a key (10/min) |
| `POST /api/feedback`, `GET /api/feedback/summary`            | Anonymous feedback, rate limited to 20/min                                                     |
| `GET /api/export/sales.csv`, `/api/export/decomposition.csv` | CSV for Power BI (BOM, CRLF, dot decimals)                                                     |
| `GET /healthz`, `GET /openapi/v1.json`                       | Probe (`database`, `ingest`) and the OpenAPI description                                       |

## Data sources

| Data                                         | Source                                                                                                                                            | Frequency              | Ingested as                            |
| -------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------- | ---------------------- | -------------------------------------- |
| EE pump price, excise and VAT history        | [EU Weekly Oil Bulletin](https://energy.ec.europa.eu/data-and-analysis/weekly-oil-bulletin_en) (XLSX)                                             | weekly                 | `RetailPrice`, `ExciseRate`, `VatRate` |
| Refined product benchmarks (`RB=F`, `HO=F`)  | [Yahoo Finance chart API](https://query1.finance.yahoo.com/v8/finance/chart/RB=F)                                                                 | daily                  | `ProductPrice`                         |
| Brent (USD/bbl)                              | [datasets/oil-prices](https://github.com/datasets/oil-prices) (mirror of FRED; FRED blocks .NET's client)                                         | daily                  | `CrudePrice`                           |
| EUR/USD                                      | [ECB data portal](https://data-api.ecb.europa.eu/)                                                                                                | daily                  | `FxRate`                               |
| Station sales in litres, national and county | [Tax and Customs Board](https://emta.ee/ariklient/maksud-ja-tasumine/aktsiisid/vedelkutuse-kaitlemine-ja-andmekogud/kutuse-kaitlemine-kks) (XLSX) | monthly (7th and 22nd) | `FuelSale`, `CountySale`               |
| Diesel gross inland deliveries               | [Eurostat `nrg_cb_oilm`](https://ec.europa.eu/eurostat/databrowser/product/view/NRG_CB_OILM) (`O4671`)                                            | monthly                | `FuelDemand`                           |
| Estonian day-ahead spot price (15-minute)    | [Elering NPS API](https://dashboard.elering.ee/api/nps/price)                                                                                     | daily                  | `ElectricityPrice`                     |
| Retailer electricity packages                | [retailer website](https://www.alexela.ee/et/elekter), copied by hand into `src/data/electricity.ts`                                              | manual                 | static file                            |

Why these: the bulletin is the only public source of the observed pump price and tax history; Yahoo gives a
keyless daily JSON API for product prices (it needs a `User-Agent`); Eurostat's petrol series is incomplete, so
demand uses diesel there and EMTA sales for both fuels. Not used: station-level competitor prices, weather,
the vehicle register.

## Deployment (zone.ee)

PM2 runs one process; Apache forwards the public address to `127.0.0.1:5000`; the API serves `/api` and the web
app from `wwwroot`.

```bash
DRY_RUN=1 ./deploy/deploy-zone.sh   # builds, prints the remote steps, changes nothing
./deploy/deploy-zone.sh             # real deploy
```

- The script rsyncs with `--exclude=App_Data/`. Never remove that, and never delete `App_Data/` by hand.
- It does not configure Apache, run `pm2 save` or set `Admin__ApiKey`. Add the key to the `env` block of
  `ecosystem.config.cjs` on the server, never to the repository.
- `deploy/publish.sh`, `fuelpricecompass.service` and `Caddyfile` are an alternative for a VPS with systemd and Caddy.

## Submitting to the reviewers

| Requirement                                      | Where                                                     |
| ------------------------------------------------ | --------------------------------------------------------- |
| Running app and access                           | below                                                     |
| How to run it                                    | "Run locally"                                             |
| Write-up: problem, data, conclusions, ML quality | [readme-arendus.md](./readme-arendus.md)                  |
| Time spent and next steps                        | [readme-arendus.md](./readme-arendus.md) sections 5 and 6 |

Access is limited to the reviewers with HTTP Basic Auth in front of the whole address (UI and API). The app has
no accounts of its own, so the protection sits in Apache (zone.ee) or in the Caddy setup in `deploy/Caddyfile`.
For Apache, put this in the `.htaccess` of the site root and create the password file outside the web root:

```apache
AuthType Basic
AuthName "Andmetekompass"
AuthUserFile /path/outside/webroot/.htpasswd
Require valid-user
```

```bash
htpasswd -c /path/outside/webroot/.htpasswd <reviewer>   # asks for the password; never commit the file
```

| Item     | Value                                                  |
| -------- | ------------------------------------------------------ |
| URL      | https://fuel.siilak.com (Basic Auth)                   |
| Username | sent to the reviewers separately, with the password    |
| Write-up | [readme-arendus.md](./readme-arendus.md) (in Estonian) |
