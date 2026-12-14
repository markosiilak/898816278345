# AGENTS.md — guide for AI agents

Read this file before every change. The person who owns the project is responsible for the result; an
agent must check the quality of its own work before it marks anything as "done".

## Project in brief

- Backend: .NET 10, ASP.NET Core minimal API, EF Core + SQLite, ML.NET (`src/FuelPriceCompass.Api`).
- Frontend: React 19 + Vite 8 + TypeScript + Mantine (`src/FuelPriceCompass.Web`).
- Shared DTOs: `src/FuelPriceCompass.Shared/Contracts.cs`, mirrored by hand in `Web/src/api/types.ts`.
  A compile-time check (`src/api/contract.ts`) fails `typecheck` if the field sets drift from the API description.
- Electricity: the Elering spot price is ingested (`elering-nps`); the Alexela package offers are copied by hand into
  `src/FuelPriceCompass.Web/src/data/electricity.ts` and dated there.
- Tests: `tests/FuelPriceCompass.Tests` (xUnit), `src/FuelPriceCompass.Web` (Vitest), and the browser
  smoke test in `src/FuelPriceCompass.Web/e2e` (playwright-core with the installed Chrome, see below).
- Decisions: there is no decisions folder. The reason for a design choice (and the measured result, if any) is
  a comment in the code where it is built; see `ForecastService.FeatureColumns`, `lib/theme.ts`,
  `Directory.Build.props` and the cache headers in `Hosting/ApplicationBuilderExtensions.cs`.
- Audience: Alexela's own staff (pricing and demand), not customers. Write UI text as a price
  signal for an analyst ("drop likely"), not as shopping advice. The product name is Alexela andmetekompass; code
  identifiers stay `FuelPriceCompass`. The deployed app is https://fuel.siilak.com.

## Commands

```bash
# whole application for local work: API on :5080, web app on :7100 (Ctrl+C stops both)
npm run dev

# backend
dotnet build FuelPriceCompass.slnx
dotnet test tests/FuelPriceCompass.Tests
dotnet format FuelPriceCompass.slnx --verify-no-changes   # CI runs this; .editorconfig + analyzers

# frontend (run all of these inside src/FuelPriceCompass.Web)
npm run typecheck
npm run lint
npm run format:check
npm test
npm run build
npm run api:types   # regenerates src/api/openapi.gen.ts from openapi/openapi.json

# browser smoke test (API on :5080 and Vite on :7100 must be running)
npm run e2e

# deploy: build everything and print the remote steps, change nothing on the server
DRY_RUN=1 ./deploy/deploy-zone.sh
```

When the API description changes, update the snapshot (`openapi/openapi.json`) from the running API and run
`npm run api:types`. CI checks that the snapshot and the served description are the same.

Package versions live in `Directory.Packages.props` (the project files only name the package); `global.json` pins the SDK
to 10.0.x. The .NET SDK is in `~/.dotnet`; before running dotnet commands use `export PATH="$HOME/.dotnet:$PATH" DOTNET_ROOT="$HOME/.dotnet"`.

## Architecture invariants

These are enforced by the code or by tests. Do not break them, even when a shortcut looks harmless.

- **Ingestion sources:** each source is a pure parser (text or stream in, rows out) with a test and a comment
  describing the upstream layout. URLs and keys live in `appsettings.json` or the environment, never in code.
  Each source is an `IDataSource` class in `Ingestion/Sources/`; `IngestionService` runs every registered source in
  its own wrapper, so a failure is recorded in `IngestRun` and the others continue.
- **Idempotency:** every insert is guarded by a unique index. Running a refresh twice must add nothing.
- **Dates:** `DateOnly` for calendar dates, `DateTimeOffset` for instants. SQLite stores these as text, so
  order by `Id`, not by timestamp, when the order of runs matters.
- **Forecasts (price and demand):** the target is a change, not a level. Inputs are changes too. The served
  model is chosen by a walk-forward test, and a model is deployed only if it wins the latest window and
  most earlier windows. The naive baseline is the fallback.
- **Advice:** one rule (`ForecastService.Assess`) produces both the action and the explanation, so they cannot disagree.
- **Text:** API error messages and the `Describe` explanations are in Estonian. The web app never shows server
  text to the reader; it shows a translated key (`errors.apiStatus`) and logs the server body to the console.
- **Refresh endpoint:** `POST /api/refresh` needs `X-Api-Key` outside Development. Keep the check in `ApiKeyPolicy`.
- **Gemini (optional):** `POST /api/ask` calls Google Gemini only when `Gemini__ApiKey` is set (environment or
  `.env`, never `appsettings.json`). The key goes in the `x-goog-api-key` header, not the URL. Gemini gets no SQL and no
  database: it may call only the read-only functions in the `ModelTools` registry (public market data and model results,
  size-capped). A new function must not expose feedback comments, ingest messages or any user data. Never log or store the
  question. The page must keep working without a key (`source: unavailable` falls back to the keyword rules).
- **Feedback:** anonymous. Store the product, the advice and the answer only. No IP, no user id, no cookie.
- **Exports:** CSV from `Csv.Build` only (BOM, CRLF, dot decimals, ISO dates).
- **Static files:** the API serves the built web app from `wwwroot` (`Hosting/ApplicationBuilderExtensions.cs`, `UseFuelPriceCompassPipeline`). A new static
  file type needs a MIME mapping if .NET does not know it (`.geojson` → `application/geo+json`).
- **Caching:** hashed files under `/assets` are `immutable`; `index.html` is `no-cache`; `GET /api/*` is
  `max-age=60` except `/api/health` and `/api/feedback`. A new API endpoint that must always
  be fresh needs an explicit `Cache-Control`. A forecast that fits models (or any answer that is expensive to build) must go through
  `StampedCache`: it keys the answer by ingest stamp and builds it once at a time.
- **Electricity:** intervals are stored as UTC instants (`ElectricityPrice.Start`, unique). Monthly averages are
  computed on read in Europe/Tallinn time by `ElectricityAggregator`, so a month is cut in local time.

## Rules that must not be broken

1. **Never delete or overwrite the database.** `App_Data/` is gitignored and holds historical rows that
   cannot always be downloaded again. Schema changes go through `SchemaUpgrade.CreateMissingTables`.
2. **Enum values are never shifted.** `FuelProduct` numbers are stored in the database; a new member is
   appended at the end. `Euro98 = 5` is reserved and retired (see `FuelProducts.Offered`).
3. **User-visible text is translated into all three languages** (`et`, `en`, `ru`). The key sets must match;
   `et.json` is the default language. Add a key to all three files in the same change.
4. **API responses and DTOs change together:** `Shared/Contracts.cs` → OpenAPI snapshot → `npm run api:types`
   → `Web/src/api/types.ts` → test → README endpoint table.
5. **The model deployment rule** (`MinimumWindowWins`) and the advice rule (`Assess`) change what users see.
   Do not change them without measured results, and update the documentation (`README.md`, `readme-arendus.md`).
6. **Secrets are never committed.** API keys go into `.env` (gitignored) or an environment variable.
7. **Colours come from the theme.** Use `mapColors`, `seriesColors` or Mantine tokens (`navy`, `brand`,
   `positive`, `danger`). No hex values in components.
8. **Browser storage keys start with `fpc.`.** User choices (product, period, county) are stored in the browser
   only, never sent to the server.

## Checklists for common changes

**New API endpoint:** the matching file in `Endpoints/` (with `.Produces<T>()`; query checks from
`Http/RequestValidation.cs`) → DTO in `Shared/Contracts.cs` → regenerate the
OpenAPI snapshot → `npm run api:types` → `types.ts` (the contract check must pass) → xUnit test for any logic
→ README endpoint table.

**New data source:** parser + test → `SourceOptions` entry → an `IDataSource` class in `Ingestion/Sources/` and
one line in `DataSourceRegistration` (the idempotency test checks the order) → a
`DataFreshness` limit → a field in `/api/health` → README source table → `readme-arendus.md` data table.

**New page or chart:** lazy-load it with `React.lazy` if it uses Recharts or a large library → wrap API data in
`LoadingArea`, use `ErrorState` and `EmptyState` → translations in all three languages → check at 375, 768 and
1280 px in the browser (`npm run e2e`, plus a screenshot for anything visual).

**New translation key:** add it to `et.json`, `en.json` and `ru.json` in one change. `src/i18n.test.ts` fails otherwise.

## Responsive and accessibility rules

- Mobile first. Show or hide with `visibleFrom` / `hiddenFrom` (Mantine), not with CSS `display: none` hacks.
- Interactive elements must be keyboard reachable (`role="button"`, `tabIndex`, Enter and Space).
- Respect `prefers-reduced-motion` for every animation.
- Hover must never be the only way to get information (touch screens have no hover).

## Definition of done

A change is done when:

- [ ] All commands listed above pass (at least the ones the change affects).
- [ ] New logic is covered by tests (backend xUnit, frontend Vitest).
- [ ] User-visible changes were checked in a browser at 375, 768 and 1280 px, with no horizontal scroll and no
      JavaScript errors in the console.
- [ ] README, and `readme-arendus.md` where relevant, match the code (numbers included, not only wording).
- [ ] A decision that changes behaviour or architecture is explained in a comment in the code where it is built
      (why, what was rejected, the measured result).
- [ ] `git diff` has been reviewed; accidental formatting changes in unrelated files are removed.
- [ ] Only the files the change needs were formatted (`npx prettier --write <file>`, not `src`).

## Known pitfalls

- zsh does not split variables into words. Write curl arguments out in full, or use `$=VAR`.
- There is no `launchSettings.json` and the project does not depend on an IDE. `dotnet run` alone starts in
  `Production` on port 5000: set `ASPNETCORE_ENVIRONMENT=Development` and `--urls` yourself (`npm run dev` does).
  To test production mode set `ASPNETCORE_ENVIRONMENT=Production` and `ASPNETCORE_URLS` explicitly.
- On macOS, port 5000 is used by AirPlay Receiver. Use another port for local production-mode tests.
- Background processes started in a shell tool call are stopped when the call ends. Start servers with
  `( ... &)` and run the checks in the same call.
- `prettier --write src` also changes unrelated files. Format only the files you changed.
- `.prettierignore` replaces, it does not append. Keep the existing entries (`public`, `package-lock.json`).
- `deploy/deploy-zone.sh` runs under `bash` in a non-interactive shell, which does not load nvm. Put Node 20.19+ and
  `~/.dotnet` on `PATH` before the run, or `publish.sh` fails with `npm: command not found`. Run `DRY_RUN=1` first.
- Check web changes in the production shape too (published API with the `dist` copied to `wwwroot`, another
  port), not only through Vite: missing MIME types and SPA fallback bugs show up only there.
- README is deliberately short. Keep the endpoint table and the data-source table in it current; put long
  explanations in `readme-arendus.md` or a decision file.
- Use a separate database file for manual testing. Test submissions (e.g. feedback rows) must not stay in the
  real `App_Data` database.

## What an agent does not do without asking

- Does not deploy to the server or send data to outside parties (for example e-mails or public requests to third parties).
- Does not add a new external service, API key or dependency that needs a paid plan.
- Does not change `publish.sh` or the `deploy/` folder without confirmation.
- Does not run `deploy/deploy-zone.sh` without a dry run and a confirmation: it writes to the server.
- Does not commit or push unless asked.
