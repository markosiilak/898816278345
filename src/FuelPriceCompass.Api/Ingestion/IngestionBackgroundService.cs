using FuelPriceCompass.Api.Data;
using FuelPriceCompass.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace FuelPriceCompass.Api.Ingestion;

// Schedule of the automatic ingest, bound from the "Ingestion" configuration section.
public sealed class IngestionScheduleOptions
{
    // Turns the timer off (the API still exposes POST /api/refresh for manual runs).
    public bool Enabled { get; set; } = true;

    // Minimum time between two automatic runs. The default of twelve hours means exactly two runs a
    // day, which is all the sources need: the bulletin is weekly and the product quotes are daily.
    public TimeSpan Interval { get; set; } = TimeSpan.FromHours(12);
}

// Runs the ingestion pipeline on a schedule so the app fills itself in without anyone calling
// POST /api/refresh.
//
// Starting the application does NOT go to the network: the endpoints already serve whatever the
// database holds. A run happens at startup only when the stored data is older than the interval
// (first deploy, a long downtime, a deleted cache), so restarting during development never repeats an
// upstream request. The next run is then anchored to the last one instead of to the process start, so
// a restart cannot postpone the pipeline by a whole interval either.
//
// A schedule is only safe because every source is idempotent: repeated runs insert nothing new. The
// run is also isolated per source (see IngestionService.RunAsync), so a single unavailable upstream -
// an expired API key, a rate limit - is recorded in IngestRun and never stops the schedule.
public sealed class IngestionBackgroundService(
    IServiceScopeFactory scopes,
    IngestionScheduleOptions schedule,
    ILogger<IngestionBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!schedule.Enabled)
        {
            logger.LogInformation("Automatic ingest is disabled, data is served from the database");
            return;
        }

        var lastRun = await LastSuccessfulRunAsync(stoppingToken);
        var age = lastRun is null ? TimeSpan.MaxValue : DateTimeOffset.UtcNow - lastRun.Value;

        if (age >= schedule.Interval)
        {
            await RunOnceAsync("Catch-up", stoppingToken);
        }
        else
        {
            // Serve what is stored and wait out the rest of the interval.
            var remaining = schedule.Interval - age;
            logger.LogInformation(
                "Stored data is fresh (last run {Age} ago), next ingest in {Remaining}", age, remaining);

            if (!await DelayAsync(remaining, stoppingToken))
            {
                return;
            }

            await RunOnceAsync("Scheduled", stoppingToken);
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            if (!await DelayAsync(schedule.Interval, stoppingToken))
            {
                return;
            }

            await RunOnceAsync("Scheduled", stoppingToken);
        }
    }

    // Completion time of the newest successful run, or null when nothing has ever been ingested.
    private async Task<DateTimeOffset?> LastSuccessfulRunAsync(CancellationToken ct)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            // Ordered by id, not by FinishedAt: the id is monotonic, while comparing DateTimeOffset in
            // SQLite depends on how the value happens to be stored as text.
            return await db.IngestRuns
                .Where(x => x.Success == true && x.FinishedAt != null)
                .OrderByDescending(x => x.Id)
                .Select(x => x.FinishedAt)
                .FirstOrDefaultAsync(ct);
        }
        catch (Exception ex)
        {
            // An unreadable database must not turn into a request loop; treat it as "nothing stored"
            // so the next interval still tries.
            logger.LogError(ex, "Could not determine when the data was last refreshed");
            return null;
        }
    }

    // Waits for delay; false means the application is shutting down.
    private static async Task<bool> DelayAsync(TimeSpan delay, CancellationToken ct)
    {
        if (delay <= TimeSpan.Zero)
        {
            return !ct.IsCancellationRequested;
        }

        try
        {
            await Task.Delay(delay, ct);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    private async Task RunOnceAsync(string trigger, CancellationToken ct)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var ingestion = scope.ServiceProvider.GetRequiredService<IngestionService>();

            logger.LogInformation("{Trigger} ingest started", trigger);
            var result = await ingestion.RefreshAllAsync(ct);
            logger.LogInformation("{Trigger} ingest stored {Rows} new rows", trigger, result.TotalRows);

            // New rows invalidate the forecast cache key, so rebuild it now instead of leaving the
            // first visitor after a refresh to wait for the fits.
            await scope.ServiceProvider.GetRequiredService<ForecastService>().WarmAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Shutting down: leave the records as they are.
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "{Trigger} ingest failed", trigger);
        }
    }
}
