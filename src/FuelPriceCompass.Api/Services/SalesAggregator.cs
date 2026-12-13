using FuelPriceCompass.Api.Data;
using FuelPriceCompass.Shared;

namespace FuelPriceCompass.Api.Services;

// The arithmetic behind /api/sales: monthly series with average pump prices, the last twelve months against the
// twelve before, and the same comparison per county. Plain lists in, response out.
public static class SalesAggregator
{
    private const int Window = 12;

    public static SalesResponse Empty { get; } = new([], null, []);

    // sales: every national sales row. weeklyPrices: pump prices with taxes of Euro95 and diesel, at least from
    // the first shown month. countySales: county rows up to the newest national month.
    // months: how many months of the series to return; the summaries always use twelve.
    public static SalesResponse Build(
        IReadOnlyList<FuelSale> sales, IReadOnlyList<RetailPrice> weeklyPrices,
        IReadOnlyList<CountySale> countySales, int months)
    {
        if (sales.Count == 0)
        {
            return Empty;
        }

        var latest = sales.Max(x => x.Month);
        var firstShown = latest.AddMonths(1 - months);

        var prices = weeklyPrices
            .GroupBy(x => (Month: new DateOnly(x.Week.Year, x.Week.Month, 1), x.Product))
            .ToDictionary(g => g.Key, g => Math.Round(g.Average(x => x.EurPerLitre), 4));

        decimal? Price(DateOnly month, FuelProduct product) =>
            prices.TryGetValue((month, product), out var price) ? price : null;

        var series = sales
            .Where(x => x.Month >= firstShown)
            .GroupBy(x => x.Month)
            .OrderBy(g => g.Key)
            .Select(g => new SalesMonth(
                g.Key,
                g.Where(x => x.Product == FuelProduct.Euro95).Sum(x => x.Litres),
                g.Where(x => x.Product == FuelProduct.Euro98).Sum(x => x.Litres),
                g.Where(x => x.Product == FuelProduct.Diesel).Sum(x => x.Litres),
                Price(g.Key, FuelProduct.Euro95),
                Price(g.Key, FuelProduct.Diesel)))
            .ToList();

        var current = latest.AddMonths(1 - Window);
        var previous = current.AddMonths(-Window);

        // A change is only reported when both windows are complete.
        var comparable = sales.Where(x => x.Month >= previous).Select(x => x.Month).Distinct().Count() == 2 * Window;

        var petrol = sales.Where(x => x.Product is FuelProduct.Euro95 or FuelProduct.Euro98).ToList();
        var diesel = sales.Where(x => x.Product == FuelProduct.Diesel).ToList();

        decimal Sum(IEnumerable<FuelSale> rows, DateOnly from) =>
            rows.Where(x => x.Month >= from && x.Month < from.AddMonths(Window)).Sum(x => x.Litres);

        var petrolNow = Sum(petrol, current);
        var dieselNow = Sum(diesel, current);
        var petrol98 = Sum(petrol.Where(x => x.Product == FuelProduct.Euro98), current);

        var summary = new SalesSummary(
            latest,
            petrolNow,
            dieselNow,
            comparable ? Change(petrolNow, Sum(petrol, previous)) : null,
            comparable ? Change(dieselNow, Sum(diesel, previous)) : null,
            petrolNow > 0 ? Math.Round(petrol98 / petrolNow * 100, 1) : 0m);

        var counties = countySales
            .GroupBy(x => x.County)
            .Select(g =>
            {
                decimal Total(string fuel, DateOnly from) => g
                    .Where(x => x.Fuel == fuel && x.Month >= from && x.Month < from.AddMonths(Window))
                    .Sum(x => x.Litres);

                return new CountySalesSummary(
                    g.Key,
                    Total("petrol", current),
                    comparable ? Change(Total("petrol", current), Total("petrol", previous)) : null,
                    Total("diesel", current),
                    comparable ? Change(Total("diesel", current), Total("diesel", previous)) : null);
            })
            .OrderByDescending(x => x.PetrolLitres + x.DieselLitres)
            .ToList();

        return new SalesResponse(series, summary, counties);
    }

    // Percentage change, or null when there is nothing to compare with.
    private static decimal? Change(decimal now, decimal before) =>
        before > 0 ? Math.Round((now - before) / before * 100, 1) : null;
}
