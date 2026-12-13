using System.Globalization;
using FuelPriceCompass.Api.Data;
using FuelPriceCompass.Shared;
using Microsoft.EntityFrameworkCore;
using static FuelPriceCompass.Api.Ingestion.IngestHelpers;

namespace FuelPriceCompass.Api.Ingestion.Sources;

// Monthly diesel deliveries to the Estonian market (demand signal) from Eurostat.
public sealed class EurostatDemandSource(AppDbContext db, SourceDownloader downloader, SourceOptions options) : IDataSource
{
    public string Name => "eurostat-demand";

    // Ingests the monthly demand signal. Only automotive diesel is used: the Estonian motor
    // gasoline series in Eurostat is incomplete (3–6 kt/month for a country that consumes far
    // more), while diesel deliveries (60–75 kt/month) are consistent and usable.
    public async Task<int> IngestAsync(CancellationToken ct)
    {
        const FuelProduct product = FuelProduct.Diesel;

        var series = EurostatParser.ParseMonthlyConsumption(
            await downloader.ReadTextAsync(options.EurostatDemandUrl, "eurostat-diesel.json", ct));

        var existing = (await db.FuelDemands
                .Where(x => x.Product == product)
                .Select(x => x.Month)
                .ToListAsync(ct))
            .ToHashSet();

        // Eurostat publishes 0 for months that are not yet reported; storing those would look like
        // a demand collapse in the model.
        var added = AddMissing(
            series.Where(x => x.ThousandTonnes > 0), existing, x => x.Month,
            x => new FuelDemand { Month = x.Month, Product = product, ThousandTonnes = x.ThousandTonnes },
            db.FuelDemands);

        await db.SaveChangesAsync(ct);
        return added;
    }
}
