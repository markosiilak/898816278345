using FuelPriceCompass.Api.Services;

namespace FuelPriceCompass.Tests;

// The decision rule and the interval maths are the two places where a silent mistake turns into
// wrong advice in the UI, so they are tested without training a model.
public class ForecastServiceTests
{
    private static readonly WaitTrackRecord Saved = new(Calls: 25, PriceFell: 17, AverageSaving: 0.02m);

    [Fact]
    public void Recommends_waiting_when_the_drop_is_larger_than_the_forecast_error()
    {
        Assert.Equal("wait", ForecastService.Decide(1.955m, 1.900m, margin: 0.05m, Saved, upper: 1.92m));
    }

    [Fact]
    public void Does_not_recommend_waiting_on_a_drop_that_is_several_margins_large()
    {
        // A 25 cent drop with a 5 cent error is more likely a broken forecast than a real saving.
        Assert.Equal("fill-now", ForecastService.Decide(1.955m, 1.700m, margin: 0.05m, Saved, upper: 1.75m));
    }

    [Fact]
    public void Does_not_recommend_waiting_when_the_interval_still_reaches_the_current_price()
    {
        Assert.Equal("fill-now", ForecastService.Decide(1.955m, 1.900m, margin: 0.05m, Saved, upper: 1.96m));
    }

    [Fact]
    public void Does_not_recommend_waiting_on_too_few_earlier_wait_calls()
    {
        var thin = new WaitTrackRecord(Calls: ForecastService.MinimumCalls - 1, PriceFell: 9, AverageSaving: 0.02m);

        Assert.Equal("fill-now", ForecastService.Decide(1.955m, 1.900m, margin: 0.05m, thin, upper: 1.92m));
    }

    [Fact]
    public void Interval_widens_with_the_square_root_of_the_horizon()
    {
        Assert.Equal(1m, ForecastStats.HorizonScale(1));
        Assert.Equal(2m, ForecastStats.HorizonScale(4));
        Assert.Equal(5m, ForecastStats.HorizonScale(25), precision: 10);
    }

    [Fact]
    public void Recommends_filling_now_when_the_drop_is_inside_the_error_margin()
    {
        // Three cents looks like a saving, but the forecast is typically off by five.
        Assert.Equal("fill-now", ForecastService.Decide(1.955m, 1.925m, margin: 0.05m, Saved));
    }

    [Fact]
    public void Recommends_filling_now_when_prices_are_expected_to_rise()
    {
        Assert.Equal("fill-now", ForecastService.Decide(1.900m, 1.980m, margin: 0.05m, Saved));
    }

    [Fact]
    public void Recommends_filling_now_when_waiting_has_never_paid_off()
    {
        var lost = new WaitTrackRecord(Calls: 4, PriceFell: 1, AverageSaving: -0.01m);

        Assert.Equal("fill-now", ForecastService.Decide(1.955m, 1.800m, margin: 0.05m, lost));
    }

    [Fact]
    public void Track_record_counts_only_the_drops_the_model_would_have_acted_on()
    {
        // Real changes (naive residuals): -0.08, +0.02, -0.01. Predicted: -0.10, -0.06, -0.02.
        var record = ForecastService.TrackRecord(
            residuals: [0.02, 0.08, 0.01], naiveResiduals: [-0.08, 0.02, -0.01], margin: 0.05m);

        Assert.Equal(new WaitTrackRecord(Calls: 2, PriceFell: 1, AverageSaving: 0.03m), record);
    }

    [Fact]
    public void Interpolates_between_the_closest_ranks()
    {
        // Sorted residuals; the 10th percentile sits between the first two values.
        var sorted = new List<double> { -0.10, -0.02, 0.01, 0.03, 0.09 };

        // position = (5 - 1) * 0.10 = 0.4 -> -0.10 * 0.6 + -0.02 * 0.4
        Assert.Equal(-0.068, ForecastStats.Percentile(sorted, 0.10), precision: 6);
        // The median is the middle value exactly.
        Assert.Equal(0.01, ForecastStats.Percentile(sorted, 0.50), precision: 6);
        // The 90th percentile sits between the last two values.
        Assert.Equal(0.066, ForecastStats.Percentile(sorted, 0.90), precision: 6);
    }

    [Fact]
    public void Quantiles_use_the_fallback_when_there_are_too_few_residuals()
    {
        Assert.Equal((-0.05m, 0.05m), ForecastStats.Quantiles([0.1, 0.2, 0.3, 0.4], fallback: (-0.05m, 0.05m)));
    }

    [Fact]
    public void Quantiles_are_the_10th_and_90th_percentile_of_the_residuals()
    {
        var (lower, upper) = ForecastStats.Quantiles([-0.10, -0.02, 0.01, 0.03, 0.09], fallback: (0m, 0m));

        Assert.Equal(-0.068m, lower, precision: 6);
        Assert.Equal(0.066m, upper, precision: 6);
    }

    [Theory]
    [InlineData(true, 4, 4, true)]
    [InlineData(true, 3, 4, false)]
    [InlineData(false, 6, 4, false)]
    [InlineData(true, 2, 2, true)]
    public void A_model_is_deployed_only_if_it_wins_the_latest_window_and_enough_windows(
        bool latestWon, int windowsWon, int minimumWins, bool expected)
    {
        Assert.Equal(expected, ModelSelection.ShouldDeploy(latestWon, windowsWon, minimumWins));
    }
}
