using System.Globalization;
using FuelPriceCompass.Api.Data;
using FuelPriceCompass.Api.Services;
using FuelPriceCompass.Shared;
using Microsoft.EntityFrameworkCore;
using static FuelPriceCompass.Api.Http.RequestValidation;

namespace FuelPriceCompass.Api.Endpoints;

// Pump prices, their decomposition, the price forecast and the price signal.
public static class PriceEndpoints
{
    public static void MapPriceEndpoints(this IEndpointRouteBuilder app)
    {
        // Raw weekly series, useful for charts and for verifying the ingest against the source file.
        app.MapGet("/api/prices", async (
            AppDbContext db, string product = "diesel", DateOnly? from = null, bool withTaxes = true,
            CancellationToken ct = default) =>
        {
            if (!TryParseProduct(product, out var fuelProduct))
            {
                return Results.BadRequest(UnknownProduct(product));
            }

            var fromDate = from ?? DateOnly.FromDateTime(DateTime.UtcNow.AddYears(-2));
            var points = await db.RetailPrices
                .Where(x => x.Product == fuelProduct && x.WithTaxes == withTaxes && x.Week >= fromDate)
                .OrderBy(x => x.Week)
                .Select(x => new PricePoint(x.Week, x.EurPerLitre))
                .ToListAsync(ct);

            return Results.Ok(new PriceSeries(fuelProduct.ToString(), points));
        }).Produces<PriceSeries>();


        // The analytical core: price = (crude + excise + spread) x (1 + VAT).
        // `take` + `offset` + `order=desc` page the series for the infinite-scroll timeline; omitting
        // `take` returns the whole range oldest first, which is what the chart needs.
        app.MapGet("/api/decomposition", async (
            DecompositionService service, string product = "diesel", DateOnly? from = null,
            int? take = null, int offset = 0, string order = "asc", CancellationToken ct = default) =>
        {
            if (!TryParseProduct(product, out var fuelProduct))
            {
                return Results.BadRequest(UnknownProduct(product));
            }

            if (take is <= 0 || offset < 0)
            {
                return Results.BadRequest("Kasuta take > 0 ja offset >= 0.");
            }

            var newestFirst = string.Equals(order, "desc", StringComparison.OrdinalIgnoreCase);
            return Results.Ok(await service.GetAsync(fuelProduct, from, ct, take, offset, newestFirst));
        }).Produces<DecompositionResponse>();


        // Weekly forecast for the next `horizon` weeks plus the walk-forward metrics behind it.
        // Training (52 backtest fits + 1 final fit, a few seconds) is cached per ingest stamp and warmed in
        // the background; the UI still shows a loader while a cold build runs.
        app.MapGet("/api/forecast", async (
            ForecastService service, string product = "diesel", int horizon = 4, CancellationToken ct = default) =>
        {
            if (!TryParseProduct(product, out var fuelProduct))
            {
                return Results.BadRequest(UnknownProduct(product));
            }

            if (Range("horizon", horizon, 1, 26, "nädalat") is { } invalidHorizon)
            {
                return invalidHorizon;
            }

            return Results.Ok(await service.GetAsync(fuelProduct, horizon, ct));
        }).Produces<ForecastResponse>();


        // The price signal: "wait" (drop likely) or "fill-now" (no drop forecast) for a tank of the given size.
        //
        // The app is a tool for Alexela's own staff (pricing and network managers), not for customers, so the page
        // words this as a signal and shows only the per-litre figures. The codes `wait` / `fill-now`, the `tank`
        // parameter and the saving per tank stay in the contract: renaming them would change the OpenAPI snapshot,
        // the stored feedback values and the tests, and the rule (`ForecastService.Assess`) would not change.
        app.MapGet("/api/recommendation", async (
            ForecastService service, string product = "diesel", int tank = 50, CancellationToken ct = default) =>
        {
            if (!TryParseProduct(product, out var fuelProduct))
            {
                return Results.BadRequest(UnknownProduct(product));
            }

            if (Range("tank", tank, 1, 1000, "liitrit") is { } invalidTank)
            {
                return invalidTank;
            }

            return Results.Ok(await service.RecommendAsync(fuelProduct, tank, ct));
        }).Produces<RecommendationResponse>();


        app.MapGet("/api/export/decomposition.csv", async (
            DecompositionService service, string product = "diesel", CancellationToken ct = default) =>
        {
            if (!TryParseProduct(product, out var fuelProduct))
            {
                return Results.BadRequest(UnknownProduct(product));
            }

            var response = await service.GetAsync(fuelProduct, new DateOnly(2011, 1, 1), ct);
            var bytes = Csv.Build(
                ["week", "retail_eur_per_litre", "product_cost_eur_per_litre", "excise_eur_per_litre", "vat_eur_per_litre", "implied_spread_eur_per_litre"],
                response.Points.Select(p => new[]
                {
                p.Week.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                Csv.Number(p.Retail), Csv.Number(p.ProductCost), Csv.Number(p.Excise),
                Csv.Number(p.Vat), Csv.Number(p.ImpliedSpread),
                }));
            return Results.File(bytes, "text/csv; charset=utf-8", $"decomposition-{product.ToLowerInvariant()}.csv");
        }).WithName("ExportDecomposition");
    }
}
