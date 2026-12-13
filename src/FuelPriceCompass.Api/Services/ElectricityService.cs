using FuelPriceCompass.Api.Data;
using FuelPriceCompass.Api.Ingestion;
using FuelPriceCompass.Shared;
using Microsoft.EntityFrameworkCore;

namespace FuelPriceCompass.Api.Services;

// Monthly averages of the Estonian day-ahead electricity price, from the stored 15-minute intervals.
public sealed class ElectricityService(AppDbContext db)
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Tallinn");

    // months: how many of the most recent calendar months to return.
    public async Task<ElectricityMarketResponse> GetAsync(int months, CancellationToken ct)
    {
        var intervals = await db.ElectricityPrices
            .Select(x => new ElectricityInterval(x.Start, x.EurPerMwh))
            .ToListAsync(ct);

        if (intervals.Count == 0)
        {
            return new ElectricityMarketResponse([], null);
        }

        var monthly = ElectricityAggregator.Monthly(intervals, Zone);
        return new ElectricityMarketResponse(
            monthly.TakeLast(months).ToList(),
            intervals.Max(x => x.Start));
    }
}
