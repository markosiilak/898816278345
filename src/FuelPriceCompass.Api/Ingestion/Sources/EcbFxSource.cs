using System.Globalization;
using FuelPriceCompass.Api.Data;
using FuelPriceCompass.Shared;
using Microsoft.EntityFrameworkCore;
using static FuelPriceCompass.Api.Ingestion.IngestHelpers;

namespace FuelPriceCompass.Api.Ingestion.Sources;

// Daily ECB EUR/USD reference rate.
public sealed class EcbFxSource(AppDbContext db, SourceDownloader downloader, SourceOptions options) : IDataSource
{
    public string Name => "ecb-eurusd";

    // Ingests the daily ECB EUR/USD reference rate.
    public async Task<int> IngestAsync(CancellationToken ct)
    {
        var series = CsvSeriesParser.ParseEcbSeries(await downloader.ReadTextAsync(options.EurUsdUrl, "eurusd.csv", ct));
        var existing = (await db.FxRates.Select(x => x.Date).ToListAsync(ct)).ToHashSet();

        var added = AddMissing(
            series, existing, x => x.Date,
            x => new FxRate { Date = x.Date, UsdPerEur = x.Value }, db.FxRates);

        await db.SaveChangesAsync(ct);
        return added;
    }
}
