namespace FuelPriceCompass.Api.Ingestion;

// One upstream data source. To add a source: write a class that implements this interface (a pure parser plus
// the insert loop), register it in DataSourceRegistration, and add its freshness limit and health field.
// IngestionService runs every registered source in order and records each run separately.
public interface IDataSource
{
    // Stable name stored in IngestRun.Source and shown in /api/health, e.g. "brent-daily".
    string Name { get; }

    // Loads the source into the database and returns how many rows were inserted. Must be idempotent: running
    // it twice adds nothing the second time.
    Task<int> IngestAsync(CancellationToken ct);
}
