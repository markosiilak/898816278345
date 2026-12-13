namespace FuelPriceCompass.Shared;

// Fuel products covered by the Weekly Oil Bulletin (columns I, II and the LPG column).
// Numeric values are persisted in the database, so new members must be appended, not inserted.
public enum FuelProduct
{
    // Euro-super 95, bulletin column I.
    Euro95 = 1,

    // Automotive gas oil / diesel, bulletin column II.
    Diesel = 2,

    // Heating gas oil, reported per 1000 l and only analysed alongside the others.
    HeatingOil = 3,

    // Motor LPG, the last product column of each country block.
    Lpg = 4,

    // 98 octane petrol. Retired: no public price source exists, so the pump price is no longer collected
    // or offered. The value stays reserved so stored rows keep their meaning; see FuelProducts.
    Euro98 = 5,
}

// The products the API offers for pump prices and forecasts. Euro98 is retired (see above).
public static class FuelProducts
{
    public static readonly FuelProduct[] Offered =
    [
        FuelProduct.Euro95, FuelProduct.Diesel, FuelProduct.HeatingOil, FuelProduct.Lpg,
    ];

    public static bool IsOffered(FuelProduct product) => Array.IndexOf(Offered, product) >= 0;
}

// One weekly retail price observation.
// Week: Week the price was observed (the bulletin reports Mondays).
// EurPerLitre: Pump price including excise and VAT, in euros per litre.
public sealed record PricePoint(DateOnly Week, decimal EurPerLitre);

// A weekly retail price series for one product, ordered from oldest to newest.
public sealed record PriceSeries(string Product, IReadOnlyList<PricePoint> Points);

// One week of the pump price split into observable cost components. All amounts are €/litre
// and add up to Retail.
//
// Week: Week the components refer to.
// Retail: Pump price including excise and VAT.
// ProductCost: Cost of the refined product in one litre of fuel (NYMEX benchmark converted with
// the ECB EUR/USD rate; Brent is used only for products that have no benchmark).
// Excise: Excise duty valid in that week.
// Vat: VAT contained in the pump price (not an extra layer on top of the sum).
// ImpliedSpread: everything not explained by crude, excise and VAT, i.e. refining crack spread,
// logistics, retail costs and profit. It is a gross figure, not a net margin.
public sealed record DecompositionPoint(
    DateOnly Week,
    decimal Retail,
    decimal ProductCost,
    decimal Excise,
    decimal Vat,
    decimal ImpliedSpread);

// Price decomposition for a date range, together with the formula so the UI never has to
// hard-code the definition of the components. FormulaCode is the stable translation key
// ("decomposition"); Formula keeps the Estonian text for clients that do not translate.
public sealed record DecompositionResponse(
    string Product,
    string Formula,
    IReadOnlyList<DecompositionPoint> Points,
    string FormulaCode = "decomposition");

// A single forecasted week: point estimate plus an 80% interval derived from the backtest
// residuals (10th and 90th percentile), so the UI can show honest uncertainty.
public sealed record ForecastPoint(DateOnly Week, decimal Point, decimal Lower80, decimal Upper80);

// Model quality report. NaiveMae refers to the "last observed value"
// baseline; a useful model must beat it.
public sealed record ForecastMetrics(
    string Model,
    decimal Mae,
    decimal Mape,
    decimal NaiveMae,
    decimal NaiveMape,
    int BacktestWeeks,
    // How many of the consecutive 52-week windows the tree beat the naive baseline on, out of Windows.
    int WindowsWon = 0,
    int Windows = 0);

// Forecast series plus the metrics produced by the walk-forward backtest. ModelCode is the
// stable translation key ("naive" / "tree" / "no-history"); ModelDescription keeps the
// Estonian text for clients that do not translate.
public sealed record ForecastResponse(
    string Product,
    string ModelDescription,
    ForecastMetrics Metrics,
    IReadOnlyList<ForecastPoint> Points,
    string ModelCode = "");

// Answer to "should I fill up now or wait". Action is a stable identifier
// ("fill-now" / "wait"), so the UI can style it without parsing the rationale text.
// ExpectedPriceInTwoWeeks holds the coming week's forecast, and ExpectedSavingEur is what such "wait"
// calls saved on average in the backtest - not the gap to the forecast.
// RationaleCode ("noData" / "naive" / "forecast" / "rise" / "withinMargin" / "noSaving" /
// "uncertain") plus RationaleParams let the UI render the explanation in its own language;
// Rationale keeps the Estonian text for clients that do not translate.
public sealed record RecommendationResponse(
    string Product,
    decimal CurrentPrice,
    decimal ExpectedPriceInTwoWeeks,
    string Action,
    decimal ExpectedSavingEur,
    string Rationale,
    string RationaleCode = "",
    IReadOnlyDictionary<string, decimal>? RationaleParams = null);

// One month of filling station sales in litres, with the average pump price of that month.
public sealed record SalesMonth(
    DateOnly Month,
    decimal Euro95,
    decimal Euro98,
    decimal Diesel,
    decimal? PriceEuro95,
    decimal? PriceDiesel);

// The latest twelve months compared with the twelve before; a change is null when the earlier
// window is incomplete.
public sealed record SalesSummary(
    DateOnly LatestMonth,
    decimal PetrolLitres,
    decimal DieselLitres,
    decimal? PetrolChangePct,
    decimal? DieselChangePct,
    decimal Share98Pct);

public sealed record CountySalesSummary(
    string County,
    decimal PetrolLitres,
    decimal? PetrolChangePct,
    decimal DieselLitres,
    decimal? DieselChangePct);

public sealed record SalesResponse(
    IReadOnlyList<SalesMonth> Months,
    SalesSummary? Summary,
    IReadOnlyList<CountySalesSummary> Counties);

// One calendar month (Estonian time) of the Nord Pool EE day-ahead price. Cents per kWh without VAT;
// Intervals counts the 15-minute prices behind the average, so a partial month is visible.
public sealed record ElectricityMonth(DateOnly Month, decimal AverageCentsPerKwh, int Intervals);

// Monthly electricity spot prices, oldest first, plus the newest stored interval.
public sealed record ElectricityMarketResponse(
    IReadOnlyList<ElectricityMonth> Months,
    DateTimeOffset? LatestInterval);

// One forecasted month of national fuel sales, in litres, with an 80% band.
public sealed record DemandForecastPoint(DateOnly Month, decimal Litres, decimal Lower80, decimal Upper80);

// Monthly sales forecast. ModelCode is "tree" or "naive" (the same month last year) or "no-history".
// Mape and NaiveMape are the latest 12-month walk-forward window; WindowsWon counts how many of the
// three windows the tree beat the baseline on.
public sealed record DemandForecastResponse(
    string Product,
    string ModelCode,
    decimal Mape,
    decimal NaiveMape,
    int WindowsWon,
    int Windows,
    IReadOnlyList<DemandForecastPoint> Points);

// Last ingest attempt as reported by /api/health.
public sealed record IngestRunInfo(
    int Id, string Source, DateTimeOffset StartedAt, DateTimeOffset? FinishedAt,
    int Rows, bool? Success, string? Message);

// Data report of GET /api/health: row counts, the last run, failed and stale series.
public sealed record HealthReport(
    string Status,
    int RetailPrices,
    int CrudePrices,
    int ProductPrices,
    int FxRates,
    int FuelDemands,
    int FuelSales,
    int ElectricityPrices,
    IngestRunInfo? LastIngest,
    IReadOnlyList<string> FailedSources,
    IReadOnlyDictionary<string, string?> DataAsOf,
    IReadOnlyList<string> StaleSeries);

// Question to the model assistant on /ml. Language is "et", "en" or "ru"; Product defaults to diesel.
public sealed record AskRequest(string? Question, string? Product, string? Language);

// Source is "gemini" when the text came from the language model. "unavailable" (Answer is null) means there is
// no API key or the call failed, and the client then answers from its own rules.
public sealed record AskResponse(string? Answer, string Source);
