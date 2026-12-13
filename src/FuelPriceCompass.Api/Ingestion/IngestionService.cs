using FuelPriceCompass.Api.Data;

namespace FuelPriceCompass.Api.Ingestion;

// Loads all public sources into the local database.
//
// Two invariants define the behaviour:
//
// 1. Idempotent: every insert is guarded by a unique index and an in-memory key set, so running
//    POST /api/refresh twice adds nothing the second time.
// 2. Isolated: each source runs in its own recorded IngestRun; a failing upstream
//    is reported in the result instead of aborting the other sources.
public sealed class IngestionService(AppDbContext db, IEnumerable<IDataSource> sources, ILogger<IngestionService> logger)
{
    // Runs every source in sequence and returns per-source results plus the total inserted.
    public async Task<IngestBatchResult> RefreshAllAsync(CancellationToken ct)
    {
        // Sequential on purpose: the sources are small and SQLite writes are serialised anyway.
        var summaries = new List<IngestSummary>();
        foreach (var source in sources)
        {
            summaries.Add(await RunAsync(source, ct));
        }

        return new IngestBatchResult(summaries.Sum(x => x.Rows), summaries);
    }

    // Wraps one source: creates the audit row up front (so a crash still leaves a trace), then
    // stores the outcome instead of rethrowing.
    private async Task<IngestSummary> RunAsync(IDataSource dataSource, CancellationToken ct)
    {
        var source = dataSource.Name;
        var run = new IngestRun { Source = source, StartedAt = DateTimeOffset.UtcNow };
        db.IngestRuns.Add(run);
        await db.SaveChangesAsync(ct);

        try
        {
            var rows = await dataSource.IngestAsync(ct);
            run.Rows = rows;
            run.Success = true;
            run.FinishedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            return new IngestSummary(source, rows, true, null);
        }
        catch (Exception ex)
        {
            run.Success = false;
            run.Message = ex.Message;
            run.FinishedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            logger.LogError(ex, "Ingest {Source} failed", source);
            return new IngestSummary(source, 0, false, ex.Message);
        }
    }
}

// Outcome of one source: how many rows were inserted and why it failed, if it did.
public sealed record IngestSummary(string Source, int Rows, bool Success, string? Message);

// Outcome of a whole refresh, suitable for returning directly from the API.
public sealed record IngestBatchResult(int TotalRows, IReadOnlyList<IngestSummary> Sources);
