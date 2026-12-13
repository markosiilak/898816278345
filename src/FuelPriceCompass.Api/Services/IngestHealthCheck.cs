using FuelPriceCompass.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace FuelPriceCompass.Api.Services;

// Reports Degraded when the newest run of a source failed or no run exists yet. Degraded still
// answers HTTP 200 by default, so a monitor can alert on the body without the API looking down.
public sealed class IngestHealthCheck(AppDbContext db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var latestRuns = db.IngestRuns.GroupBy(x => x.Source).Select(g => g.Max(x => x.Id));
        var failed = await db.IngestRuns
            .Where(x => latestRuns.Contains(x.Id) && x.Success == false)
            .Select(x => x.Source)
            .ToListAsync(cancellationToken);

        if (!await db.IngestRuns.AnyAsync(cancellationToken))
        {
            return HealthCheckResult.Degraded("No ingest has run yet.");
        }

        return failed.Count == 0
            ? HealthCheckResult.Healthy("All sources loaded successfully.")
            : HealthCheckResult.Degraded($"Failed sources: {string.Join(", ", failed)}");
    }
}

// Fails (Unhealthy) only when the database file cannot be opened at all.
public sealed class DatabaseHealthCheck(AppDbContext db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            return await db.Database.CanConnectAsync(cancellationToken)
                ? HealthCheckResult.Healthy()
                : HealthCheckResult.Unhealthy("Database is not reachable.");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Database check failed.", ex);
        }
    }
}
