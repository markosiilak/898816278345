using System.Globalization;
using FuelPriceCompass.Api.Data;
using FuelPriceCompass.Shared;
using Microsoft.EntityFrameworkCore;
using static FuelPriceCompass.Api.Ingestion.IngestHelpers;

namespace FuelPriceCompass.Api.Ingestion.Sources;

// Refined product benchmarks (RBOB, NYMEX heating oil) from the Yahoo Finance chart API.
public sealed class ProductPriceSource(AppDbContext db, SourceDownloader downloader, SourceOptions options, ILogger<ProductPriceSource> logger) : IDataSource
{
    public string Name => "yahoo-products";

    // Ingests the refined product benchmarks from the Yahoo Finance chart API. This is the API
    // source for the product layer: unlike a workbook it can be re-queried at any time and it
    // publishes a new quote every trading day.
    public async Task<int> IngestAsync(CancellationToken ct)
    {
        // Products can share a benchmark (diesel and heating oil are both NYMEX heating oil), so the
        // symbol is fetched once and then stored under every product that points at it.
        var bySymbol = new Dictionary<string, List<FuelProduct>>(StringComparer.OrdinalIgnoreCase);

        foreach (var (productName, symbol) in options.ProductPriceSymbols)
        {
            if (!Enum.TryParse<FuelProduct>(productName, ignoreCase: true, out var product))
            {
                logger.LogWarning("Ignoring Sources:ProductPriceSymbols entry for unknown product {Product}", productName);
                continue;
            }

            if (!bySymbol.TryGetValue(symbol, out var products))
            {
                bySymbol[symbol] = products = [];
            }

            products.Add(product);
        }

        var added = 0;

        foreach (var (symbol, products) in bySymbol)
        {
            var url = string.Format(CultureInfo.InvariantCulture, options.ProductPriceUrlTemplate, Uri.EscapeDataString(symbol));
            var fileName = $"yahoo-{FileSafe(symbol)}.json";

            var series = YahooChartParser.ParseDailyCloses(await downloader.ReadTextAsync(url, fileName, ct));

            foreach (var product in products)
            {
                var existing = await db.ProductPrices
                    .Where(x => x.Product == product)
                    .ToDictionaryAsync(x => x.Date, ct);

                foreach (var (date, value) in series)
                {
                    // Today's bar is still trading when it is first fetched, so a later run has to
                    // be able to replace it with the final close.
                    if (existing.TryGetValue(date, out var stored))
                    {
                        stored.UsdPerGallon = value;
                        continue;
                    }

                    var quote = new ProductPrice { Date = date, Product = product, UsdPerGallon = value };
                    db.ProductPrices.Add(quote);
                    existing[date] = quote;
                    added++;
                }
            }
        }

        await db.SaveChangesAsync(ct);
        return added;
    }

    // The symbol carries characters that are not portable in a file name ("RB=F").
    private static string FileSafe(string symbol) =>
        string.Concat(symbol.Select(c => char.IsLetterOrDigit(c) ? c : '-'));
}
