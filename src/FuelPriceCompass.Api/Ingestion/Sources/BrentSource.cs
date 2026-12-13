using System.Globalization;
using FuelPriceCompass.Api.Data;
using FuelPriceCompass.Shared;
using Microsoft.EntityFrameworkCore;
using static FuelPriceCompass.Api.Ingestion.IngestHelpers;

namespace FuelPriceCompass.Api.Ingestion.Sources;

// Daily Brent spot price.
public sealed class BrentSource(AppDbContext db, SourceDownloader downloader, SourceOptions options) : IDataSource
{
    public string Name => "brent-daily";

    // Ingests the daily Brent spot price.
    public async Task<int> IngestAsync(CancellationToken ct)
    {
        var series = CsvSeriesParser.ParseTwoColumnCsv(await downloader.ReadTextAsync(options.BrentUrl, "brent.csv", ct));
        var existing = (await db.CrudePrices.Select(x => x.Date).ToListAsync(ct)).ToHashSet();

        var added = AddMissing(
            series, existing, x => x.Date,
            x => new CrudePrice { Date = x.Date, UsdPerBarrel = x.Value }, db.CrudePrices);

        await db.SaveChangesAsync(ct);
        return added;
    }
}
