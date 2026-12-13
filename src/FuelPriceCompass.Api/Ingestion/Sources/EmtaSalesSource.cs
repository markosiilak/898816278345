using System.Globalization;
using FuelPriceCompass.Api.Data;
using FuelPriceCompass.Shared;
using Microsoft.EntityFrameworkCore;
using static FuelPriceCompass.Api.Ingestion.IngestHelpers;

namespace FuelPriceCompass.Api.Ingestion.Sources;

// Monthly filling station sales (national and per county) from the Tax and Customs Board.
public sealed class EmtaSalesSource(AppDbContext db, SourceDownloader downloader, SourceOptions options) : IDataSource
{
    public string Name => "emta-sales";

    // Ingests the station sales totals. Late reports revise earlier months, so stored values are
    // overwritten, not only appended to.
    public async Task<int> IngestAsync(CancellationToken ct)
    {
        await using var stream = await downloader.GetAsync(options.EmtaSalesUrl, "emta-sales.xlsx", ct);
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, ct);

        buffer.Position = 0;
        var national = EmtaSalesParser.ParseNational(buffer);
        buffer.Position = 0;
        var counties = EmtaSalesParser.ParseCounties(buffer);

        var added = 0;

        var storedNational = await db.FuelSales.ToDictionaryAsync(x => (x.Month, x.Product), ct);
        foreach (var sale in national)
        {
            if (storedNational.TryGetValue((sale.Month, sale.Product), out var stored))
            {
                stored.Litres = sale.Litres;
                continue;
            }

            db.FuelSales.Add(new FuelSale { Month = sale.Month, Product = sale.Product, Litres = sale.Litres });
            added++;
        }

        var storedCounties = await db.CountySales.ToDictionaryAsync(x => (x.Month, x.Fuel, x.County), ct);
        foreach (var sale in counties)
        {
            if (storedCounties.TryGetValue((sale.Month, sale.Fuel, sale.County), out var stored))
            {
                stored.Litres = sale.Litres;
                continue;
            }

            db.CountySales.Add(new CountySale
            {
                Month = sale.Month,
                Fuel = sale.Fuel,
                County = sale.County,
                Litres = sale.Litres,
            });
            added++;
        }

        await db.SaveChangesAsync(ct);
        return added;
    }
}
