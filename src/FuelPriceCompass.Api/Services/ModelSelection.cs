namespace FuelPriceCompass.Api.Services;

// The deployment rule shared by the price and the demand forecast. One backtest window says little (the model's
// edge changes from year to year), so a fitted model replaces the naive baseline only if it beats the baseline
// on the latest window AND on at least `minimumWins` of all windows. Otherwise the baseline is served.
//
// The thresholds are decided where the forecast is built (4 of 6 windows for prices, 2 of 3 for demand); the
// rule itself is here so the two forecasts cannot drift apart. Changing it changes what readers see, so it needs
// measured results and an update of README.md and readme-arendus.md (AGENTS.md, rule 5).
public static class ModelSelection
{
    // latestWindowWon: the model's error is below the baseline's on the newest window.
    // windowsWon: in how many of all windows (the newest included) the model won.
    public static bool ShouldDeploy(bool latestWindowWon, int windowsWon, int minimumWins) =>
        latestWindowWon && windowsWon >= minimumWins;
}
