using FuelPriceCompass.Api.Data;
using FuelPriceCompass.Shared;
using Microsoft.EntityFrameworkCore;

namespace FuelPriceCompass.Api.Services;

// Demand picture from the Tax and Customs Board sales totals: monthly litres next to the average
// pump price, and the latest twelve months compared with the twelve before them.
//
// This class only reads the database; the arithmetic is in SalesAggregator, which works on plain lists and is
// tested without a database.
public sealed class SalesService(AppDbContext db)
{
    // months: how many months of the series to return; the summaries always use twelve.
    public async Task<SalesResponse> GetAsync(int months, CancellationToken ct)
    {
        var sales = await db.FuelSales.ToListAsync(ct);
        if (sales.Count == 0)
        {
            return SalesAggregator.Empty;
        }

        var latest = sales.Max(x => x.Month);
        var firstShown = latest.AddMonths(1 - months);

        var weekly = await db.RetailPrices
            .Where(x => x.WithTaxes && x.Week >= firstShown
                && (x.Product == FuelProduct.Euro95 || x.Product == FuelProduct.Diesel))
            .ToListAsync(ct);
        var countySales = await db.CountySales.Where(x => x.Month <= latest).ToListAsync(ct);

        return SalesAggregator.Build(sales, weekly, countySales, months);
    }
}
