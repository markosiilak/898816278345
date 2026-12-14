using FuelPriceCompass.Api.Services;
using FuelPriceCompass.Shared;

namespace FuelPriceCompass.Tests;

public class DemandForecastTests
{
    // Seventy-two months of a perfectly repeating yearly pattern: the same month last year is exact.
    private static (List<DateOnly> Months, List<decimal> Litres, List<decimal> Price) Seasonal(int months)
    {
        var start = new DateOnly(2019, 2, 1);
        var list = Enumerable.Range(0, months).Select(i => start.AddMonths(i)).ToList();
        var litres = list.Select(m => 60_000_000m + 5_000_000m * (m.Month % 4)).ToList();
        var price = list.Select(_ => 1.5m).ToList();
        return (list, litres, price);
    }

    [Fact]
    public void Yoy_is_null_for_the_first_year_and_the_change_after_it()
    {
        var yoy = DemandForecastService.Yoy([100m, 200m, 300m, 400m, 500m, 600m, 700m, 800m, 900m, 1000m, 1100m, 1200m, 1500m]);

        Assert.All(yoy.Take(12), x => Assert.Null(x));
        Assert.Equal(14m, yoy[12]); // 1500 against 100 a year earlier
    }

    [Fact]
    public void Yoy_skips_a_zero_base_instead_of_dividing_by_it()
    {
        var yoy = DemandForecastService.Yoy([0m, 1m, 1m, 1m, 1m, 1m, 1m, 1m, 1m, 1m, 1m, 1m, 2m]);

        // Index 12 compares with index 0, which is zero: no ratio can be formed.
        Assert.Null(yoy[12]);
    }

    [Fact]
    public void Too_short_a_series_gets_no_forecast_instead_of_a_guess()
    {
        var (months, litres, price) = Seasonal(30);

        var response = DemandForecastService.Build(FuelProduct.Diesel, months, litres, price, horizon: 3);

        Assert.Equal("no-history", response.ModelCode);
        Assert.Empty(response.Points);
    }

    [Fact]
    public void Baseline_forecast_repeats_the_same_month_last_year_exactly()
    {
        var (months, litres, price) = Seasonal(72);

        var response = DemandForecastService.Build(FuelProduct.Diesel, months, litres, price, horizon: 2);

        // With an exact yearly pattern the tree has nothing to add, so the baseline is served.
        Assert.Equal("naive", response.ModelCode);
        Assert.Equal(litres[72 - 12], response.Points[0].Litres);
        Assert.Equal(litres[72 - 12 + 1], response.Points[1].Litres);
    }

    [Fact]
    public void Forecast_months_continue_the_series_without_gaps()
    {
        var (months, litres, price) = Seasonal(72);

        var response = DemandForecastService.Build(FuelProduct.Euro95, months, litres, price, horizon: 3);

        Assert.Equal(new DateOnly(2025, 2, 1), response.Points[0].Month);
        Assert.Equal(new DateOnly(2025, 4, 1), response.Points[2].Month);
    }

    [Fact]
    public void Band_brackets_the_point_forecast()
    {
        var (months, litres, price) = Seasonal(72);

        var response = DemandForecastService.Build(FuelProduct.Diesel, months, litres, price, horizon: 4);

        Assert.All(response.Points, p => Assert.True(p.Lower80 <= p.Litres && p.Litres <= p.Upper80));
    }
}
