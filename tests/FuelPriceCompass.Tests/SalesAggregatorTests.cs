using FuelPriceCompass.Api.Data;
using FuelPriceCompass.Api.Services;
using FuelPriceCompass.Shared;

namespace FuelPriceCompass.Tests;

// The sales arithmetic on plain lists, with no database.
public sealed class SalesAggregatorTests
{
    private static List<FuelSale> Months(int count, decimal litres = 100m) =>
        Enumerable.Range(0, count)
            .Select(i => new FuelSale { Month = new DateOnly(2024, 1, 1).AddMonths(i), Product = FuelProduct.Diesel, Litres = litres })
            .ToList();

    [Fact]
    public void No_sales_gives_the_empty_response()
    {
        var response = SalesAggregator.Build([], [], [], months: 36);

        Assert.Same(SalesAggregator.Empty, response);
    }

    [Fact]
    public void Weekly_prices_are_averaged_into_their_month()
    {
        var prices = new List<RetailPrice>
        {
            new() { Week = new DateOnly(2024, 1, 1), Product = FuelProduct.Diesel, EurPerLitre = 1.00m, WithTaxes = true },
            new() { Week = new DateOnly(2024, 1, 8), Product = FuelProduct.Diesel, EurPerLitre = 2.00m, WithTaxes = true },
        };

        var response = SalesAggregator.Build(Months(1), prices, [], months: 12);

        Assert.Equal(1.5m, Assert.Single(response.Months).PriceDiesel);
        Assert.Null(response.Months[0].PriceEuro95);
    }

    [Fact]
    public void A_change_is_reported_only_when_both_twelve_month_windows_are_complete()
    {
        var incomplete = SalesAggregator.Build(Months(23), [], [], months: 36);
        var complete = SalesAggregator.Build(Months(24), [], [], months: 36);

        Assert.Null(incomplete.Summary!.DieselChangePct);
        Assert.Equal(0m, complete.Summary!.DieselChangePct);
        Assert.Equal(1200m, complete.Summary.DieselLitres);
    }

    [Fact]
    public void Counties_are_ordered_by_their_total_litres()
    {
        var counties = new List<CountySale>
        {
            new() { Month = new DateOnly(2025, 12, 1), Fuel = "diesel", County = "Harjumaa", Litres = 500m },
            new() { Month = new DateOnly(2025, 12, 1), Fuel = "petrol", County = "Hiiumaa", Litres = 10m },
        };

        var response = SalesAggregator.Build(Months(24), [], counties, months: 36);

        Assert.Equal(["Harjumaa", "Hiiumaa"], response.Counties.Select(x => x.County));
    }
}
