using System.Globalization;
using FuelPriceCompass.Api.Data;
using FuelPriceCompass.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.ML;
using Microsoft.ML.Data;
using Microsoft.ML.Trainers.FastTree;

namespace FuelPriceCompass.Api.Services;

// One training row: the observable features of week t and the pump price change from week t to t+1.
// All values are floats because that is what ML.NET trainers consume.
//
// Every input is a CHANGE, not a level. With level inputs (lags, a 4-week mean, the price a year ago)
// the trees learn "high price -> falling price" from whatever history they see. That rule is not stable
// across years (2022 and 2026 rose at high levels, 2025 fell) and it extrapolates badly when the price
// sits at a new high, which produced a 21 cent drop forecast in December 2026. Changes carry the
// information without that level dependence.
public sealed class PriceFeatures
{
    // Change of the pump price from this week to the next - the regression target.
    [ColumnName("Label")]
    public float Label { get; set; }

    // Pump price changes of the last four weeks (week t, t-1, t-2, t-3).
    public float Change1 { get; set; }
    public float Change2 { get; set; }
    public float Change3 { get; set; }
    public float Change4 { get; set; }

    // Refined product cost changes of this week and the week before: the pass-through driver.
    public float ProductCostChange { get; set; }
    public float ProductCostChange1 { get; set; }

    // Excise and VAT are step functions; their change is non-zero only at a revision.
    public float ExciseChange { get; set; }
    public float VatChange { get; set; }
}

// How the "wait" answers would have turned out over the backtest: how many there were, how often the
// price really fell and what waiting a week saved on average (€/litre, negative when it cost money).
public sealed record WaitTrackRecord(int Calls, int PriceFell, decimal AverageSaving);

// Weekly price forecast and the "fill up now or wait" answer derived from it.
//
// Model: ML.NET FastTree (gradient-boosted decision trees) regression on the decomposition series.
// Why this and not something heavier:
//
// - The dataset is tiny (~700 weekly rows per product) and tabular, where boosted trees are the
//   strongest off-the-shelf choice; a neural net has nothing to learn from that many rows.
// - The target is driven by step changes (excise and VAT revisions) and threshold effects, which
//   trees model directly and a linear model cannot without manual features.
// - It needs no GPU, no training service and no model registry: one library call per product.
//
// The honest caveat is that the price is strongly autocorrelated, so a naive "last value" is a hard
// baseline. The response therefore always reports the naive metrics next to the model's, and the
// 80% interval comes from the walk-forward residuals rather than from an assumption.
public sealed class ForecastService(
    AppDbContext db, DecompositionService decomposition, StampedCache cache)
{
    // A build costs a few seconds (52 walk-forward fits plus the deployed model), so results are cached
    // per ingest stamp; the lifetime only bounds memory use.
    private static readonly TimeSpan CacheFor = TimeSpan.FromHours(12);

    // Weeks used both for the walk-forward evaluation and for the interval calibration.
    private const int BacktestWeeks = 52;

    // The evaluation is repeated on this many consecutive 52-week windows (the latest one first).
    private const int BacktestWindows = 6;

    // The tree is deployed only if it wins on at least this many windows (a majority of six).
    private const int MinimumWindowWins = 4;

    // "Wait" needs at least this many earlier wait calls behind its saving estimate.
    public const int MinimumCalls = 20;

    // A predicted drop larger than this many margins is treated as a suspect forecast, not as advice.
    private const decimal ImplausibleFactor = 3m;

    // Lag 52 requires a year of history before the first training row.
    private const int WarmupWeeks = 52;

    private const string TreeModel = "ML.NET FastTree (muutuse-mudel)";
    private const string NaiveModel = "Naiivne viimane väärtus";
    private const string NoHistory = "Andmeid ei ole piisavalt";

    // Smallest predicted drop that can ever count, even for a very accurate series.
    private const decimal MinimumMargin = 0.01m;

    // Rationale numbers follow the Estonian UI regardless of the server's locale.
    private static readonly CultureInfo Estonian = CultureInfo.GetCultureInfo("et-EE");

    private sealed record Result(ForecastResponse Response, WaitTrackRecord Record);

    // Inputs are changes only: the last four weekly pump price changes, the product cost change (this week and
    // the previous one) and the excise and VAT changes. Level inputs (price lags, a 4-week mean, the price a
    // year ago, cost and tax levels) let the trees learn "high level -> falling", which does not hold across
    // years: 2022 and 2026 rose from high levels, 2025 fell, and the average weekly change at a year-on-year
    // rise above 0.4 EUR/l was -0.005 EUR/l. With level inputs the diesel forecast for the week of 7 Dec 2026
    // was -21 cents while the backtest MAE was about 5 cents; with changes it is -5.6 cents and the interval
    // reaches the current price. Measured (14 Dec 2026, tree vs naive MAPE, windows won of 6): diesel 2.39% vs
    // 2.94% (1), Euro95 1.79% vs 2.09% (1), heating oil 3.83% vs 3.15% (0), so the naive forecast is served
    // everywhere. A clamp on level features was rejected because it hides the cause, and a linear model on
    // levels has the same extrapolation problem and handles the step changes in excise and VAT worse.
    // Re-measured on 16 Dec 2026 with tests/FuelPriceCompass.Tests/ModelExperiments.cs (mean MAPE of 6 windows,
    // diesel / Euro95 / heating oil): naive 1.93 / 1.53 / 2.27, this tree 2.13 / 1.65 / 2.76, a tree on price
    // levels 2.30 / 1.90 / 3.06, ridge regression on the same inputs 1.78 / 1.49 / 2.35, FastTree 4x50 1.90 / 1.51 /
    // 2.40. So the change target is right, but 16 leaves x 150 trees is too large for ~700 rows, and ridge would pass
    // the deployment rule for diesel. It was not adopted: it was picked after seeing these same windows, so it has
    // to be confirmed on weeks no choice has seen (see readme-arendus.md, section 4).
    private static readonly string[] FeatureColumns =
    [
        nameof(PriceFeatures.Change1), nameof(PriceFeatures.Change2), nameof(PriceFeatures.Change3),
        nameof(PriceFeatures.Change4), nameof(PriceFeatures.ProductCostChange),
        nameof(PriceFeatures.ProductCostChange1), nameof(PriceFeatures.ExciseChange), nameof(PriceFeatures.VatChange),
    ];

    // Builds the forecast for one product.
    //
    // horizon: number of weeks to predict (1-26).
    // ct: Cancellation token.
    // The forecast never throws for "not enough data": it returns zero points and a metrics record
    // with BacktestWeeks = 0, which the UI can render as "not enough history yet".
    public async Task<ForecastResponse> GetAsync(FuelProduct product, int horizon, CancellationToken ct) =>
        (await BuildAsync(product, horizon)).Response;

    // Cached per ingest stamp, one build at a time per key (see StampedCache).
    private Task<Result> BuildAsync(FuelProduct product, int horizon) =>
        cache.GetOrCreateAsync($"forecast:{product}:{horizon}", CacheFor, () => ComputeAsync(product, horizon));

    private async Task<Result> ComputeAsync(FuelProduct product, int horizon)
    {
        // Decomposition gives the weekly components the model uses as features, already rounded and
        // verified by its own tests, instead of re-deriving them here.
        var series = (await decomposition.GetAsync(product, new DateOnly(2011, 1, 1), CancellationToken.None)).Points;

        if (series.Count < WarmupWeeks + BacktestWeeks + 2)
        {
            return new Result(
                new ForecastResponse(product.ToString(), NoHistory, EmptyMetrics(NoHistory), [], ModelCode: "no-history"),
                new WaitTrackRecord(0, 0, 0m));
        }

        var rows = BuildRows(series, upTo: series.Count - 1);

        var (modelResiduals, naiveResiduals, metrics) = Backtest(series, rows);

        // One backtest window says little (the model's edge changed from year to year), so the tree is
        // deployed only if it beats the naive baseline on the latest window AND on most earlier windows.
        var windowsWon = 0;
        for (var offset = 0; offset < BacktestWindows * BacktestWeeks; offset += BacktestWeeks)
        {
            var windowMetrics = offset == 0 ? metrics : Backtest(series, rows, offset).Metrics;
            if (windowMetrics.Mape < windowMetrics.NaiveMape)
            {
                windowsWon++;
            }
        }

        var treeDeployed = ModelSelection.ShouldDeploy(metrics.Mape < metrics.NaiveMape, windowsWon, MinimumWindowWins);
        var naiveWins = !treeDeployed;
        var deployed = naiveWins ? NaiveModel : TreeModel;
        var residuals = naiveWins ? naiveResiduals : modelResiduals;

        using var predictor = naiveWins ? null : Train(new MLContext(seed: 1), rows);
        var points = PredictAhead(series, naiveWins ? null : predictor, horizon, residuals);

        var response = new ForecastResponse(
            product.ToString(),
            deployed,
            metrics with { Model = deployed, WindowsWon = windowsWon, Windows = BacktestWindows },
            points,
            ModelCode: naiveWins ? "naive" : "tree");

        var result = new Result(
            response, TrackRecord(modelResiduals, naiveResiduals, Margin(metrics.Mae)));

        return result;
    }

    // Fills the cache for every product, so that opening the page never waits for the fits. Products
    // with too little history resolve instantly and land in the cache like the rest.
    public async Task WarmAsync(CancellationToken ct)
    {
        // Diesel first: it is the page's default, so the visitor who arrives during the warm-up is the
        // one served soonest.
        var order = new[] { FuelProduct.Diesel }
            .Concat(FuelProducts.Offered.Where(x => x != FuelProduct.Diesel));

        foreach (var product in order)
        {
            if (ct.IsCancellationRequested)
            {
                return;
            }

            try
            {
                await GetAsync(product, horizon: 4, ct);
            }
            catch (Exception)
            {
                // A warm-up is best effort: the first request for this product computes it again.
            }
        }
    }

    // "Fill up now or wait" for a tank, derived from the same forecast.
    //
    // tankLitres: tank size in litres, used to turn the price difference into euros.
    public async Task<RecommendationResponse> RecommendAsync(FuelProduct product, decimal tankLitres, CancellationToken ct)
    {
        var (forecast, record) = await BuildAsync(product, horizon: 4);

        if (forecast.Points.Count == 0)
        {
            return new RecommendationResponse(
                product.ToString(), 0m, 0m, "no-data", 0m,
                "Andmeid on prognoosiks liiga vähe (vaja vähemalt kaks aastat nädalaseid hindu).",
                RationaleCode: "noData");
        }

        var current = await CurrentPriceAsync(product, ct);
        var expected = forecast.Points[0].Point;
        var upper = forecast.Points[0].Upper80;
        var margin = Margin(forecast.Metrics.Mae);
        var naive = forecast.ModelDescription == NaiveModel;

        var verdict = naive
            ? new Verdict("fill-now", "naive", new Dictionary<string, decimal>
            {
                ["current"] = current,
                ["expected"] = expected,
            })
            : Assess(current, expected, margin, record, upper, tankLitres);
        var saving = verdict.Action == "wait" ? Math.Round(record.AverageSaving * tankLitres, 2) : 0m;

        return new RecommendationResponse(
            product.ToString(), current, expected, verdict.Action, saving,
            Describe(verdict), RationaleCode: verdict.Code, RationaleParams: verdict.Params);
    }

    // The outcome of the decision rule: the action, the stable reason code and the numbers behind it.
    private sealed record Verdict(string Action, string Code, IReadOnlyDictionary<string, decimal> Params);

    // The single decision rule. Every branch that can say "wait" is listed here, and every other branch
    // says why not. Decide and the explanation both come from this one function, so they cannot disagree.
    //
    // upper: the 80% upper bound of next week's forecast; null when no interval is available.
    private static Verdict Assess(
        decimal current, decimal expected, decimal margin, WaitTrackRecord record,
        decimal? upper, decimal tankLitres)
    {
        IReadOnlyDictionary<string, decimal> parameters = new Dictionary<string, decimal>
        {
            ["current"] = current,
            ["expected"] = expected,
            ["margin"] = margin,
            ["calls"] = record.Calls,
            ["fell"] = record.PriceFell,
            ["savingPerLitre"] = record.AverageSaving * 100m,
            ["saving"] = record.AverageSaving * tankLitres,
            ["tank"] = tankLitres,
            ["weeks"] = BacktestWeeks,
        };

        var drop = current - expected;
        if (expected - current > margin)
        {
            return new Verdict("fill-now", "rise", parameters);
        }

        if (drop <= margin)
        {
            return new Verdict("fill-now", "withinMargin", parameters);
        }

        if (drop > ImplausibleFactor * margin)
        {
            return new Verdict("fill-now", "implausible", parameters);
        }

        if (upper is { } high && high >= current)
        {
            return new Verdict("fill-now", "unconfirmed", parameters);
        }

        if (record.Calls < MinimumCalls)
        {
            return new Verdict("fill-now", "fewCalls", parameters);
        }

        if (record.AverageSaving <= 0m)
        {
            return new Verdict("fill-now", "noSaving", parameters);
        }

        return new Verdict("wait", "uncertain", parameters);
    }

    // The "fill up now or wait" rule, kept separate from the forecast so it can be tested directly.
    //
    // current: pump price today, €/litre.
    // expected: forecast price for the coming week, €/litre.
    // margin: typical forecast error, €/litre. A smaller predicted drop is noise.
    // record: how earlier "wait" answers turned out; advice that never saved anything is not repeated.
    public static string Decide(
        decimal current, decimal expected, decimal margin, WaitTrackRecord record, decimal? upper = null) =>
        Assess(current, expected, margin, record, upper, tankLitres: 50m).Action;

    // The error margin of a series is the model's own backtest MAE.
    private static decimal Margin(decimal mae) => Math.Max(MinimumMargin, mae);

    // Replays the rule over the backtest. A residual is actual - predicted, so the two residual lists
    // give both the predicted change (naive - model) and the real one (naive).
    internal static WaitTrackRecord TrackRecord(
        IReadOnlyList<double> residuals, IReadOnlyList<double> naiveResiduals, decimal margin)
    {
        var changes = residuals
            .Zip(naiveResiduals, (model, naive) => (Predicted: naive - model, Actual: naive))
            .Where(x => -x.Predicted > (double)margin)
            .Select(x => x.Actual)
            .ToList();

        return changes.Count == 0
            ? new WaitTrackRecord(0, 0, 0m)
            : new WaitTrackRecord(
                changes.Count, changes.Count(x => x < 0), Round((decimal)-changes.Average()));
    }

    // The Estonian text stays for clients that do not translate; the code and parameters let the web UI
    // render the same explanation in the reader's language.
    private static string Describe(Verdict verdict)
    {
        var p = verdict.Params;
        var forecast = string.Create(Estonian,
            $"Prognoos järgmiseks nädalaks on {p["expected"]:0.000} €/l, praegune hind {p["current"]:0.000} €/l.");

        return verdict.Code switch
        {
            "naive" => string.Create(Estonian,
                $"Selle toote puhul ei ületanud mudel naiivset prognoosi, seega hinna suunda ei ennustata. Praegune hind on {p["current"]:0.000} €/l."),
            "rise" => $"{forecast} Mudel ootab hinnatõusu.",
            "withinMargin" => forecast + string.Create(Estonian,
                $" Muutus jääb mudeli tüüpilise vea ({p["margin"]:0.000} €/l) piiresse, seega usaldusväärset hinnalangust ei prognoosita."),
            "implausible" => forecast + string.Create(Estonian,
                $" Mudeli ennustatud langus ületab tüüpilise vea ({p["margin"]:0.000} €/l) rohkem kui kolm korda, seega prognoosi ei usaldata ja langussignaali ei anna."),
            "unconfirmed" => forecast
                + " Prognoosi 80% vahemik ulatub praeguse hinnani, seega langus ei ole kindel.",
            "fewCalls" => forecast + string.Create(Estonian,
                $" Backtestis oli langussignaale vaid {p["calls"]:0} korda, seega nende täpsuse hinnang ei ole piisavalt kindel."),
            "noSaving" => $"{forecast} Mudel ootab langust, kuid tema varasemad sama suured langusprognoosid pole end õigustanud.",
            "uncertain" => forecast + string.Create(Estonian,
                $" Prognoos on ebakindel: viimase {p["weeks"]:0} nädala testis oleks mudel andnud langussignaali {p["calls"]:0} korda, hind langes {p["fell"]:0} korral ja keskmine hinnalangus oli {p["savingPerLitre"]:0.0} senti liitrilt."),
            _ => forecast,
        };
    }

    // Latest observed pump price, or 0 when the series is empty.
    private async Task<decimal> CurrentPriceAsync(FuelProduct product, CancellationToken ct)
    {
        var latest = await db.RetailPrices
            .Where(x => x.Product == product && x.WithTaxes)
            .OrderByDescending(x => x.Week)
            .Select(x => (decimal?)x.EurPerLitre)
            .FirstOrDefaultAsync(ct);

        return latest ?? 0m;
    }

    // Builds one feature row per week, from WarmupWeeks up to `upTo` (inclusive) exclusive of the
    // last point, because every row needs the following week as its label.
    private static List<PriceFeatures> BuildRows(IReadOnlyList<DecompositionPoint> series, int upTo)
    {
        var rows = new List<PriceFeatures>(Math.Max(0, upTo - WarmupWeeks));

        for (var index = WarmupWeeks; index < upTo; index++)
        {
            rows.Add(BuildRow(series, index, series[index + 1].Retail - series[index].Retail));
        }

        return rows;
    }

    // Features of week `index`; label is the price change the row should predict.
    private static PriceFeatures BuildRow(
        IReadOnlyList<DecompositionPoint> series, int index, decimal label)
    {
        var point = series[index];
        var previous = series[index - 1];

        float RetailChange(int back) => (float)(series[index - back].Retail - series[index - back - 1].Retail);

        return new PriceFeatures
        {
            Label = (float)label,
            Change1 = RetailChange(0),
            Change2 = RetailChange(1),
            Change3 = RetailChange(2),
            Change4 = RetailChange(3),
            ProductCostChange = (float)(point.ProductCost - previous.ProductCost),
            ProductCostChange1 = (float)(previous.ProductCost - series[index - 2].ProductCost),
            ExciseChange = (float)(point.Excise - previous.Excise),
            VatChange = (float)(point.Vat - previous.Vat),
        };
    }

    // Walk-forward evaluation: for each of the last BacktestWeeks weeks, train only on what was known
    // before it and predict it. This is the only honest way to score a time series - a random split
    // would let the model see the future.
    private static (List<double> Residuals, List<double> NaiveResiduals, ForecastMetrics Metrics) Backtest(
        IReadOnlyList<DecompositionPoint> series, List<PriceFeatures> allRows, int endOffset = 0)
    {
        var residuals = new List<double>(BacktestWeeks);
        var naiveResiduals = new List<double>(BacktestWeeks);
        var absoluteErrors = new List<double>(BacktestWeeks);
        var percentageErrors = new List<double>(BacktestWeeks);
        var naiveErrors = new List<double>(BacktestWeeks);
        var naivePercentage = new List<double>(BacktestWeeks);

        // endOffset moves the test window back in time, so the same evaluation can be repeated on older years.
        var lastIndex = series.Count - 1 - endOffset;
        var firstIndex = lastIndex - BacktestWeeks + 1;
        var ml = new MLContext(seed: 1);

        for (var index = firstIndex; index <= lastIndex; index++)
        {
            // Only rows whose label is already known strictly before `index`.
            var trainingRows = allRows.Take(index - WarmupWeeks - 1).ToList();
            if (trainingRows.Count < 30)
            {
                continue;
            }

            var actual = series[index].Retail;
            var naive = series[index - 1].Retail;

            using var predictor = Train(ml, trainingRows);
            var change = (decimal)predictor.Predict(BuildRow(series, index - 1, 0m)).Score;
            var predicted = series[index - 1].Retail + change;

            residuals.Add((double)(actual - predicted));
            naiveResiduals.Add((double)(actual - naive));
            absoluteErrors.Add((double)Math.Abs(actual - predicted));
            naiveErrors.Add((double)Math.Abs(actual - naive));

            if (actual != 0m)
            {
                percentageErrors.Add((double)(Math.Abs(actual - predicted) / actual) * 100);
                naivePercentage.Add((double)(Math.Abs(actual - naive) / actual) * 100);
            }
        }

        // The model column is overwritten by the caller with whichever predictor is deployed.
        var metrics = new ForecastMetrics(
            TreeModel,
            Round(absoluteErrors.Count > 0 ? (decimal)absoluteErrors.Average() : 0m),
            Round(percentageErrors.Count > 0 ? (decimal)percentageErrors.Average() : 0m),
            Round(naiveErrors.Count > 0 ? (decimal)naiveErrors.Average() : 0m),
            Round(naivePercentage.Count > 0 ? (decimal)naivePercentage.Average() : 0m),
            residuals.Count);

        return (residuals, naiveResiduals, metrics);
    }

    // Trains the regression pipeline on the supplied rows.
    private static PredictionEngine<PriceFeatures, PricePrediction> Train(MLContext ml, List<PriceFeatures> rows)
    {
        var data = ml.Data.LoadFromEnumerable(rows);

        var options = new FastTreeRegressionTrainer.Options
        {
            NumberOfLeaves = 16,
            NumberOfTrees = 150,
            LearningRate = 0.1,
            MinimumExampleCountPerLeaf = 5,
            // The server has dozens of cores but each fit has under a thousand rows; letting every fit
            // fan out over all cores made one product's backtest take minutes instead of seconds.
            NumberOfThreads = 1,
        };
        var pipeline = ml.Transforms
            .Concatenate("Features", FeatureColumns)
            .Append(ml.Regression.Trainers.FastTree(options));

        return ml.Model.CreatePredictionEngine<PriceFeatures, PricePrediction>(pipeline.Fit(data));
    }

    // Predicts horizon weeks ahead, feeding each prediction back in as the next lag.
    //
    // Crude product cost, excise and VAT are held at their latest observed level: they are not
    // forecast here, and inventing a path for them would hide that assumption.
    // predictor: the trained model, or null to deploy the naive "last value" forecast instead.
    private static List<ForecastPoint> PredictAhead(
        IReadOnlyList<DecompositionPoint> series, PredictionEngine<PriceFeatures, PricePrediction>? predictor,
        int horizon, List<double> residuals)
    {
        var (lower, upper) = ForecastStats.Quantiles(residuals, fallback: (0m, 0m));
        var working = series.ToList();
        var points = new List<ForecastPoint>(horizon);

        for (var step = 0; step < horizon; step++)
        {
            var last = working[^1];
            var change = predictor is null
                ? 0m
                : (decimal)predictor.Predict(BuildRow(working, working.Count - 1, 0m)).Score;

            var prediction = last.Retail + change;
            var week = last.Week.AddDays(7);

            var scale = ForecastStats.HorizonScale(step + 1);
            points.Add(new ForecastPoint(
                week,
                Round(prediction),
                Round(prediction + lower * scale),
                Round(prediction + upper * scale)));

            working.Add(new DecompositionPoint(
                week, Round(prediction), last.ProductCost, last.Excise, last.Vat, last.ImpliedSpread));
        }

        return points;
    }

    private static ForecastMetrics EmptyMetrics(string model) => new(model, 0m, 0m, 0m, 0m, 0);

    // Same rounding as the decomposition: a tenth of a cent.
    private static decimal Round(decimal value) => Math.Round(value, 4);
}

// Prediction container required by ML.NET.
public sealed class PricePrediction
{
    [ColumnName("Score")]
    public float Score { get; set; }
}
