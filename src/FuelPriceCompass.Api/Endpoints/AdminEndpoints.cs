using System.Globalization;
using FuelPriceCompass.Api.Data;
using FuelPriceCompass.Api.Ingestion;
using FuelPriceCompass.Api.Security;
using FuelPriceCompass.Api.Services;
using FuelPriceCompass.Shared;
using Microsoft.EntityFrameworkCore;

namespace FuelPriceCompass.Api.Endpoints;

// Operations: the health report (also an ingest monitor) and the manual refresh.
public static class AdminEndpoints
{
    public static void MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        // Health check doubles as an ingest monitor: row counts plus the last ingest attempt.
        app.MapGet("/api/health", async (AppDbContext db, CancellationToken ct) =>
        {
            // The newest run of each source, so one failing upstream is not hidden by a later success.
            var latestRuns = db.IngestRuns.GroupBy(x => x.Source).Select(g => g.Max(x => x.Id));
            var failedSources = await db.IngestRuns
                .Where(x => latestRuns.Contains(x.Id) && x.Success == false)
                .Select(x => x.Source)
                .ToListAsync(ct);

            // The newest date actually stored per series, and how old each may be before it counts as stale.
            // Weekly pump prices may lag a few weeks; daily quotes skip weekends and holidays; sales are monthly.
            var series = new[]
            {
            new DataFreshness.Series("retail", await db.RetailPrices.Where(x => x.WithTaxes)
                .MaxAsync(x => (DateOnly?)x.Week, ct), MaxAgeDays: 21),
            new DataFreshness.Series("crude", await db.CrudePrices.MaxAsync(x => (DateOnly?)x.Date, ct), MaxAgeDays: 7),
            new DataFreshness.Series("product", await db.ProductPrices.MaxAsync(x => (DateOnly?)x.Date, ct), MaxAgeDays: 7),
            new DataFreshness.Series("fx", await db.FxRates.MaxAsync(x => (DateOnly?)x.Date, ct), MaxAgeDays: 7),
            new DataFreshness.Series("sales", await db.FuelSales.MaxAsync(x => (DateOnly?)x.Month, ct), MaxAgeDays: 75),
            new DataFreshness.Series("electricity", LastElectricityDate(await db.ElectricityPrices
                .OrderByDescending(x => x.Id).Select(x => (DateTimeOffset?)x.Start).FirstOrDefaultAsync(ct)), MaxAgeDays: 3),
            };
            var today = DateOnly.FromDateTime(DateTime.UtcNow);

            var lastRun = await db.IngestRuns.OrderByDescending(x => x.Id).FirstOrDefaultAsync(ct);

            return Results.Ok(new HealthReport(
                Status: "ok",
                RetailPrices: await db.RetailPrices.CountAsync(ct),
                CrudePrices: await db.CrudePrices.CountAsync(ct),
                ProductPrices: await db.ProductPrices.CountAsync(ct),
                FxRates: await db.FxRates.CountAsync(ct),
                FuelDemands: await db.FuelDemands.CountAsync(ct),
                FuelSales: await db.FuelSales.CountAsync(ct),
                ElectricityPrices: await db.ElectricityPrices.CountAsync(ct),
                LastIngest: lastRun is null ? null : new IngestRunInfo(
                    lastRun.Id, lastRun.Source, lastRun.StartedAt, lastRun.FinishedAt, lastRun.Rows, lastRun.Success, lastRun.Message),
                FailedSources: failedSources,
                DataAsOf: series.ToDictionary(s => s.Name, s => s.AsOf?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                StaleSeries: DataFreshness.Stale(today, series)));
        }).Produces<HealthReport>();


        // Manual refresh: idempotent, so it is safe to call on a schedule or by hand.
        app.MapPost("/api/refresh", async (
            HttpRequest request, IngestionService ingestion, IConfiguration configuration,
            IHostEnvironment environment, ILogger<Program> logger, CancellationToken ct) =>
        {
            var allowed = ApiKeyPolicy.IsAllowed(
                configuration["Admin:ApiKey"], request.Headers[ApiKeyPolicy.HeaderName].ToString(), environment.IsDevelopment());

            if (!allowed)
            {
                logger.LogWarning("Refresh rejected: missing or wrong {Header}", ApiKeyPolicy.HeaderName);
                return Results.Unauthorized();
            }

            var result = await ingestion.RefreshAllAsync(ct);
            logger.LogInformation("Manual refresh stored {Rows} rows", result.TotalRows);
            return Results.Ok(result);
        }).WithName("RefreshData").Produces<IngestBatchResult>().WithSummary("Runs the ingestion pipeline now. Requires X-Api-Key outside Development.");

    }

    // The day of the newest stored interval, in UTC, for the freshness check.
    private static DateOnly? LastElectricityDate(DateTimeOffset? newest) =>
        newest is null ? null : DateOnly.FromDateTime(newest.Value.UtcDateTime);
}
