using FuelPriceCompass.Api.Services;
using Xunit;

namespace FuelPriceCompass.Tests;

public class DataFreshnessTests
{
    private static readonly DateOnly Today = new(2026, 12, 14);

    [Fact]
    public void Series_within_its_age_limit_is_not_stale()
    {
        var stale = DataFreshness.Stale(Today, [new("fx", Today.AddDays(-7), 7)]);

        Assert.Empty(stale);
    }

    [Fact]
    public void Series_older_than_its_limit_is_reported()
    {
        var stale = DataFreshness.Stale(Today, [new("fx", Today.AddDays(-8), 7)]);

        Assert.Equal(["fx"], stale);
    }

    [Fact]
    public void Empty_series_is_stale()
    {
        var stale = DataFreshness.Stale(Today, [new("sales", null, 75)]);

        Assert.Equal(["sales"], stale);
    }

    [Fact]
    public void Each_series_is_judged_on_its_own_limit()
    {
        // A month-old weekly retail price is fine, a month-old daily quote is not.
        var stale = DataFreshness.Stale(Today, [
            new("retail", Today.AddDays(-30), 21),
            new("crude", Today.AddDays(-30), 7),
            new("sales", Today.AddDays(-30), 75),
        ]);

        Assert.Equal(["retail", "crude"], stale);
    }
}
