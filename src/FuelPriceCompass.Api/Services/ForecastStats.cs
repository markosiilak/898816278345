namespace FuelPriceCompass.Api.Services;

// Statistics shared by the price and the demand forecast: the 80% interval comes from the 10th and 90th
// percentile of the walk-forward residuals (no normal distribution is assumed), and it widens with the
// square root of the horizon.
public static class ForecastStats
{
    // 10th and 90th percentile of the residuals, i.e. an 80% band around the served prediction.
    // With fewer than five residuals there is nothing to estimate from, so the caller's fallback is used.
    public static (decimal Lower, decimal Upper) Quantiles(
        IReadOnlyList<double> residuals, (decimal Lower, decimal Upper) fallback)
    {
        if (residuals.Count < 5)
        {
            return fallback;
        }

        var sorted = residuals.OrderBy(x => x).ToList();
        return ((decimal)Percentile(sorted, 0.10), (decimal)Percentile(sorted, 0.90));
    }

    // Linear interpolation between the closest ranks.
    public static double Percentile(IReadOnlyList<double> sorted, double fraction)
    {
        var position = (sorted.Count - 1) * fraction;
        var lowerIndex = (int)Math.Floor(position);
        var upperIndex = (int)Math.Ceiling(position);

        if (lowerIndex == upperIndex)
        {
            return sorted[lowerIndex];
        }

        var weight = position - lowerIndex;
        return sorted[lowerIndex] * (1 - weight) + sorted[upperIndex] * weight;
    }

    // The interval comes from one-step residuals, and a random-walk-like error grows with the square root
    // of the number of steps, so the bounds are scaled by this factor.
    public static decimal HorizonScale(int stepsAhead) => (decimal)Math.Sqrt(stepsAhead);
}
