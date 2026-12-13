using FuelPriceCompass.Api.Data;
using FuelPriceCompass.Shared;
using Microsoft.EntityFrameworkCore;

namespace FuelPriceCompass.Api.Services;

// Splits the pump price into components that can be observed or estimated from public data.
//
// The identity is retail = (productCost + excise + impliedSpread) × (1 + VAT).
//
// The product cost comes from a refined product benchmark (NYMEX RBOB for petrol, NYMEX heating oil
// for distillates) because that already prices in refining; crude oil is only the fallback for
// products without a benchmark. The implied spread is what remains after the product, excise and
// VAT. It is intentionally named "spread" and not "margin": it also contains logistics and retail
// costs, which are not observable from public data. Presenting it as a net retail margin would
// overstate Alexela's profit.
//
// VAT is not a cost layer on top of the sum but is contained in the pump price, so it is reported as
// the extracted amount (retail − retail / (1 + VAT)) and the four components add up to the
// retail price exactly.
public sealed class DecompositionService(AppDbContext db)
{
    // Barrels to litres: 1 barrel = 158.987 litres, the conversion used for Brent.
    private const decimal LitresPerBarrel = 158.987m;

    // US gallons to litres: the NYMEX refined product contracts are quoted per gallon.
    private const decimal LitresPerGallon = 3.785411784m;

    // Computes the weekly decomposition for one product.
    //
    // product: Product to analyse.
    // from: First week to include; defaults to two years back.
    // ct: Cancellation token.
    // take/offset/newestFirst: optional paging for the timeline feed; without take the whole range
    // is returned oldest first, which is what the chart uses.
    // Weeks without a crude, FX, excise or VAT value are skipped.
    public async Task<DecompositionResponse> GetAsync(
        FuelProduct product, DateOnly? from, CancellationToken ct,
        int? take = null, int offset = 0, bool newestFirst = false)
    {
        var fromDate = from ?? DateOnly.FromDateTime(DateTime.UtcNow.AddYears(-2));

        var prices = await db.RetailPrices
            .Where(x => x.Product == product && x.WithTaxes && x.Week >= fromDate)
            .OrderBy(x => x.Week)
            .ToListAsync(ct);

        var excise = await LoadExciseAsync(product, ct);

        var vat = await db.VatRates.OrderBy(x => x.ValidFrom).ToListAsync(ct);

        // Two-week lookback so the first price week already has a preceding daily quote.
        var crude = await db.CrudePrices
            .Where(x => x.Date >= fromDate.AddDays(-14))
            .OrderBy(x => x.Date)
            .ToListAsync(ct);

        var productQuotes = await db.ProductPrices
            .Where(x => x.Product == product && x.Date >= fromDate.AddDays(-14))
            .OrderBy(x => x.Date)
            .ToListAsync(ct);

        var fx = await db.FxRates
            .Where(x => x.Date >= fromDate.AddDays(-14))
            .OrderBy(x => x.Date)
            .ToListAsync(ct);

        var points = new List<DecompositionPoint>(prices.Count);

        foreach (var price in prices)
        {
            // Daily series are forward-filled to the price week: the bulletin reports a weekly
            // average, so the most recent quote at or before the week is the best proxy.
            var productQuote = LastBefore(productQuotes, price.Week);
            var crudePrice = LastBefore(crude, price.Week);
            var fxRate = LastBefore(fx, price.Week);
            var exciseRate = LastBefore(excise, price.Week);
            var vatRate = LastBefore(vat, price.Week);
            if (fxRate is null || exciseRate is null || vatRate is null)
            {
                continue;
            }

            // The refined product benchmark is the better cost; crude only covers products that
            // have no benchmark. Both are converted to EUR/litre before the spread is taken.
            var productCost = productQuote is not null
                ? productQuote.UsdPerGallon / LitresPerGallon / fxRate.UsdPerEur
                : crudePrice?.UsdPerBarrel / LitresPerBarrel / fxRate.UsdPerEur;

            if (productCost is not { } cost)
            {
                continue;
            }

            var grossMargin = price.EurPerLitre / (1 + vatRate.Percent / 100m) - cost - exciseRate.EurPerLitre;
            var vatAmount = price.EurPerLitre - price.EurPerLitre / (1 + vatRate.Percent / 100m);

            points.Add(new DecompositionPoint(
                price.Week,
                Round(price.EurPerLitre),
                Round(cost),
                Round(exciseRate.EurPerLitre),
                Round(vatAmount),
                Round(grossMargin)));
        }

        return new DecompositionResponse(
            product.ToString(),
            "hind = (tootehind €/l + aktsiis + vahe: logistika + jaemüük) × (1 + KM)",
            Page(points, take, offset, newestFirst));
    }

    // Loads the excise history of one product.
    private async Task<List<ExciseRate>> LoadExciseAsync(FuelProduct product, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var rates = await db.ExciseRates
            .Where(x => x.Product == product && x.ValidFrom <= today)
            .OrderBy(x => x.ValidFrom)
            .ToListAsync(ct);

        return rates;
    }

    // Slices the series for the paged timeline feed. A page shorter than `take` tells the caller
    // there is nothing older left, so the response shape stays unchanged.
    private static List<DecompositionPoint> Page(
        List<DecompositionPoint> points, int? take, int offset, bool newestFirst)
    {
        IEnumerable<DecompositionPoint> query = points;
        if (newestFirst)
        {
            query = query.Reverse();
        }

        if (offset > 0)
        {
            query = query.Skip(offset);
        }

        if (take is > 0)
        {
            query = query.Take(take.Value);
        }

        return query.ToList();
    }

    // Returns the last element whose date is not after week.
    // Assumes series is sorted ascending, which every caller guarantees.
    private static T? LastBefore<T>(IReadOnlyList<T> series, DateOnly week) where T : class
    {
        T? found = null;
        foreach (var item in series)
        {
            var date = item switch
            {
                CrudePrice c => c.Date,
                ProductPrice p => p.Date,
                FxRate f => f.Date,
                ExciseRate e => e.ValidFrom,
                VatRate v => v.ValidFrom,
                _ => DateOnly.MinValue,
            };

            if (date > week)
            {
                break;
            }

            found = item;
        }

        return found;
    }

    // Four decimals is the precision of a tenth of a cent — enough for a per-litre price.
    private static decimal Round(decimal value) => Math.Round(value, 4);
}
