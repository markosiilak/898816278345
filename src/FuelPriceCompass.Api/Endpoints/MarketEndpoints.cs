using System.Globalization;
using FuelPriceCompass.Api.Services;
using FuelPriceCompass.Shared;
using static FuelPriceCompass.Api.Http.RequestValidation;

namespace FuelPriceCompass.Api.Endpoints;

// Electricity, station sales and the demand forecast, with the CSV export of sales.
public static class MarketEndpoints
{
    public static void MapMarketEndpoints(this IEndpointRouteBuilder app)
    {
        // Monthly averages of the Estonian day-ahead electricity price (cents per kWh, VAT excluded).
        app.MapGet("/api/electricity", async (ElectricityService service, int months = 16, CancellationToken ct = default) =>
            Range("months", months, 1, 60) ?? Results.Ok(await service.GetAsync(months, ct)))
            .Produces<ElectricityMarketResponse>();


        // Station sales totals: monthly litres with the average pump price, and county comparisons.
        app.MapGet("/api/sales", async (SalesService service, int months = 36, CancellationToken ct = default) =>
            Range("months", months, 12, 120) ?? Results.Ok(await service.GetAsync(months, ct)))
            .Produces<SalesResponse>();


        // Monthly litres forecast for Euro95 and diesel. The response says whether the model or the
        // same-month-last-year baseline is served, and why in the numbers.
        app.MapGet("/api/demand-forecast", async (
            DemandForecastService service, string product = "diesel", int horizon = 6, CancellationToken ct = default) =>
        {
            if (!TryParseProduct(product, out var fuelProduct) || !DemandForecastService.Products.Contains(fuelProduct))
            {
                return Results.BadRequest("Kasuta product väärtust 'euro95' või 'diesel'.");
            }

            if (Range("horizon", horizon, 1, 12, "kuud") is { } invalidHorizon)
            {
                return invalidHorizon;
            }

            return Results.Ok(await service.GetAsync(fuelProduct, horizon, ct));
        }).WithName("DemandForecast").Produces<DemandForecastResponse>();


        // CSV exports for Power BI or spreadsheets. Same data as the JSON endpoints, flat and typed.
        app.MapGet("/api/export/sales.csv", async (SalesService service, int months = 120, CancellationToken ct = default) =>
        {
            if (Range("months", months, 12, 120) is { } invalidMonths)
            {
                return invalidMonths;
            }

            var response = await service.GetAsync(months, ct);
            var bytes = Csv.Build(
                ["month", "euro95_litres", "euro98_litres", "diesel_litres", "euro95_eur_per_litre", "diesel_eur_per_litre"],
                response.Months.Select(m => new[]
                {
                m.Month.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                Csv.Number(m.Euro95), Csv.Number(m.Euro98), Csv.Number(m.Diesel),
                m.PriceEuro95 is { } p95 ? Csv.Number(p95) : "",
                m.PriceDiesel is { } pd ? Csv.Number(pd) : "",
                }));
            return Results.File(bytes, "text/csv; charset=utf-8", "sales.csv");
        }).WithName("ExportSales");

    }
}
