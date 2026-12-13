using System.Globalization;
using FuelPriceCompass.Api.Data;
using FuelPriceCompass.Shared;
using Microsoft.EntityFrameworkCore;
using static FuelPriceCompass.Api.Ingestion.IngestHelpers;

namespace FuelPriceCompass.Api.Ingestion.Sources;

// Estonian day-ahead electricity spot price (Nord Pool, 15-minute intervals) from Elering.
public sealed class EleringElectricitySource(AppDbContext db, SourceDownloader downloader, SourceOptions options) : IDataSource
{
    public string Name => "elering-nps";

    // Ingests the Estonian day-ahead spot price from Elering, one request per UTC month so each
    // response stays small. Requests start at the newest stored interval's month, so a daily run
    // fetches only the current month. Intervals already stored are skipped.
    public async Task<int> IngestAsync(CancellationToken ct)
    {
        // SQLite cannot take MAX over DateTimeOffset, so the newest interval is the last inserted one:
        // intervals are written in time order, and Id is the order of insertion.
        var latest = await db.ElectricityPrices
            .OrderByDescending(x => x.Id)
            .Select(x => (DateTimeOffset?)x.Start)
            .FirstOrDefaultAsync(ct);
        var firstMonth = latest is { } newest
            ? new DateOnly(newest.UtcDateTime.Year, newest.UtcDateTime.Month, 1)
            : DateOnly.Parse(options.ElectricityFrom, CultureInfo.InvariantCulture);
        var now = DateTime.UtcNow;
        var lastMonth = new DateOnly(now.Year, now.Month, 1);

        var known = (await db.ElectricityPrices.Select(x => x.Start).ToListAsync(ct)).ToHashSet();
        var added = 0;

        for (var month = firstMonth; month <= lastMonth; month = month.AddMonths(1))
        {
            var start = new DateTimeOffset(month.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            var end = start.AddMonths(1).AddMilliseconds(-1);
            var url = $"{options.EleringPriceUrl}?start={FormatUtc(start)}&end={FormatUtc(end)}";

            var intervals = EleringPriceParser.Parse(await downloader.ReadTextAsync(url, $"elering-{month:yyyy-MM}.json", ct));

            added += AddMissing(
                intervals, known, x => x.Start,
                x => new ElectricityPrice { Start = x.Start, EurPerMwh = x.EurPerMwh }, db.ElectricityPrices);
        }

        await db.SaveChangesAsync(ct);
        return added;
    }

    // The API expects ISO 8601 UTC with milliseconds, e.g. 2026-11-01T00:00:00.000Z.
    private static string FormatUtc(DateTimeOffset value) =>
        value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
}
