using FuelPriceCompass.Api.Data;
using FuelPriceCompass.Api.Ingestion;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace FuelPriceCompass.Tests;

// Architecture invariant: running a refresh twice must add nothing. The sources are read from cached files
// (UseCachedFiles) so no network is needed; sources without a file fail and are recorded, which also checks
// that one failing source does not stop the others.
public sealed class IngestionIdempotencyTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "fpc-ingest-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public async Task Second_refresh_adds_no_rows_and_a_failing_source_does_not_stop_the_others()
    {
        Directory.CreateDirectory(_directory);
        var month = DateTime.UtcNow;
        var monthStart = new DateTimeOffset(month.Year, month.Month, 1, 0, 0, 0, TimeSpan.Zero);

        // The Brent file repeats a date on purpose: the batch itself must not insert it twice.
        File.WriteAllText(Path.Combine(_directory, "brent.csv"),
            "Date,Price\n2026-01-02,60.5\n2026-01-03,61.0\n2026-01-03,61.0\n2026-01-04,.\n");
        File.WriteAllText(Path.Combine(_directory, "eurusd.csv"),
            "KEY,TIME_PERIOD,OBS_VALUE\nEXR,2026-01-02,1.17\nEXR,2026-01-03,1.18\n");
        File.WriteAllText(Path.Combine(_directory, $"elering-{month:yyyy-MM}.json"),
            "{\"success\":true,\"data\":{\"ee\":["
            + $"{{\"timestamp\":{monthStart.ToUnixTimeSeconds()},\"price\":96.68}},"
            + $"{{\"timestamp\":{monthStart.AddMinutes(15).ToUnixTimeSeconds()},\"price\":90.1}}]}}}}");

        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        var dbOptions = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await using var db = new AppDbContext(dbOptions);
        await db.Database.EnsureCreatedAsync();

        var sources = new SourceOptions
        {
            RawDataPath = _directory,
            UseCachedFiles = true,
            ElectricityFrom = monthStart.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            EleringPriceUrl = "http://localhost/unused",
        };
        // The same registration the application uses, so a source that is missing from it fails here.
        using var http = new HttpClient();
        var services = new ServiceCollection();
        services.AddSingleton(db);
        services.AddSingleton(sources);
        services.AddSingleton(new SourceDownloader(http, sources, NullLogger<SourceDownloader>.Instance));
        services.AddLogging();
        services.AddDataSources();
        await using var provider = services.BuildServiceProvider();
        var service = provider.GetRequiredService<IngestionService>();

        var first = await service.RefreshAllAsync(CancellationToken.None);
        Assert.Equal(
            ["eu-oil-bulletin", "yahoo-products", "brent-daily", "ecb-eurusd", "eurostat-demand", "emta-sales", "elering-nps"],
            first.Sources.Select(x => x.Source));
        Assert.Equal(2, RowsOf(first, "brent-daily"));
        Assert.Equal(2, RowsOf(first, "ecb-eurusd"));
        Assert.Equal(2, RowsOf(first, "elering-nps"));
        Assert.Contains(first.Sources, x => !x.Success);

        var second = await service.RefreshAllAsync(CancellationToken.None);
        Assert.Equal(0, RowsOf(second, "brent-daily"));
        Assert.Equal(0, RowsOf(second, "ecb-eurusd"));
        Assert.Equal(0, RowsOf(second, "elering-nps"));

        Assert.Equal(2, await db.CrudePrices.CountAsync());
        Assert.Equal(2, await db.FxRates.CountAsync());
        Assert.Equal(2, await db.ElectricityPrices.CountAsync());
    }

    private static int RowsOf(IngestBatchResult result, string source) =>
        result.Sources.Single(x => x.Source == source).Rows;
}
