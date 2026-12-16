using FuelPriceCompass.Api.Data;
using FuelPriceCompass.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.ML;
using Microsoft.ML.Data;
using Microsoft.ML.Trainers.FastTree;

namespace FuelPriceCompass.Api.Services;

// Monthly fuel sales (litres, national) forecast for Euro95 and diesel.
//
// Target: the year-over-year change of the month's litres, not the litres themselves. Sales have a strong
// yearly season, so "same month last year" is the honest baseline and the model only has to explain the
// deviation from it. Features are changes too (last three YoY changes, the YoY change of the average pump
// price, the calendar month), for the same reason as the price model: level inputs let trees learn
// "high level -> falls" rules that do not hold across years.
//
// Evaluation: walk-forward over the last three 12-month windows. A model is deployed only if it beats the
// seasonal baseline on the latest window AND on at least two of the three windows; otherwise the baseline
// is served and the response says so.
public sealed class DemandForecastService(AppDbContext db, StampedCache cache)
{
    private static readonly TimeSpan CacheFor = TimeSpan.FromHours(12);

    // Months of history before the first row can be built: a YoY change needs 12 months and the lags of
    // that change need 12 more.
    private const int WarmupMonths = 24;
    private const int WindowMonths = 12;
    private const int Windows = 3;
    private const int MinimumWindowWins = 2;

    public static readonly FuelProduct[] Products = [FuelProduct.Euro95, FuelProduct.Diesel];

    // The fits take about 0.3 s, so the answer is kept until the next successful ingest or 12 hours, the same
    // rule as the price forecast (StampedCache).
    public Task<DemandForecastResponse> GetAsync(FuelProduct product, int horizon, CancellationToken ct) =>
        cache.GetOrCreateAsync($"demand-forecast:{product}:{horizon}", CacheFor, async () =>
        {
            var (months, litres, price) = await LoadSeriesAsync(product, CancellationToken.None);
            return Build(product, months, litres, price, horizon);
        }, ct: ct);

    // Pure part, separated so it can be tested on a synthetic series without the database.
    internal static DemandForecastResponse Build(
        FuelProduct product, IReadOnlyList<DateOnly> months, IReadOnlyList<decimal> litres,
        IReadOnlyList<decimal> price, int horizon)
    {
        var n = litres.Count;
        if (n < WarmupMonths + WindowMonths * Windows + 1)
        {
            return new DemandForecastResponse(product.ToString(), "no-history", 0m, 0m, 0, 0, []);
        }

        var yoy = Yoy(litres);
        var priceYoy = Yoy(price);

        // Walk-forward windows, newest first.
        var treeWins = 0;
        decimal treeMapeLatest = 0m, naiveMapeLatest = 0m;
        var treeResiduals = new List<double>();
        var naiveResiduals = new List<double>();
        for (var window = 0; window < Windows; window++)
        {
            var end = n - window * WindowMonths;
            var start = end - WindowMonths;
            var result = EvaluateWindow(months, litres, yoy, priceYoy, start, end);
            if (result.TreeMape < result.NaiveMape)
            {
                treeWins++;
            }

            if (window == 0)
            {
                treeMapeLatest = result.TreeMape;
                naiveMapeLatest = result.NaiveMape;
                treeResiduals.AddRange(result.TreeResiduals);
                naiveResiduals.AddRange(result.NaiveResiduals);
            }
        }

        var deployTree = ModelSelection.ShouldDeploy(treeMapeLatest < naiveMapeLatest, treeWins, MinimumWindowWins);
        var code = deployTree ? "tree" : "naive";

        // Forecast: a seasonal baseline or the model's YoY change applied to the same month last year.
        // The band comes from the residuals of whichever predictor is served.
        var (lower, upper) = ForecastStats.Quantiles(
            deployTree ? treeResiduals : naiveResiduals, fallback: (-0.05m, 0.05m));
        var ext = litres.ToList();
        var extYoy = yoy.ToList();
        var extPriceYoy = priceYoy.ToList();
        var extMonths = months.ToList();
        var points = new List<DemandForecastPoint>(horizon);
        var rows = deployTree ? TrainingRows(yoy, priceYoy, months, n) : null;
        using var engine = rows is null ? null : Train(new MLContext(seed: 1), rows);

        for (var step = 0; step < horizon; step++)
        {
            var t = ext.Count;
            var month = extMonths[^1].AddMonths(1);
            var baseline = ext[t - WindowMonths];
            var change = engine is null ? 0m : (decimal)engine.Predict(FeaturesAt(extYoy, extPriceYoy, t, month)).Score;

            var scale = ForecastStats.HorizonScale(step + 1);
            var point = Math.Round(baseline * (1 + change), 0);
            points.Add(new DemandForecastPoint(
                month,
                point,
                Math.Round(point + baseline * lower * scale, 0),
                Math.Round(point + baseline * upper * scale, 0)));

            ext.Add(point);
            extMonths.Add(month);
            extYoy.Add(point / baseline - 1);
            extPriceYoy.Add(extPriceYoy[^1]);
        }

        return new DemandForecastResponse(
            product.ToString(), code, Round(treeMapeLatest), Round(naiveMapeLatest), treeWins, Windows, points);
    }

    // Walk-forward over [start, end): each target month is predicted by a model trained only on rows whose
    // target month is already known at that time.
    private static WindowResult EvaluateWindow(
        IReadOnlyList<DateOnly> months, IReadOnlyList<decimal> litres, IReadOnlyList<decimal?> yoy,
        IReadOnlyList<decimal?> priceYoy, int start, int end)
    {
        var treeErrors = new List<decimal>();
        var naiveErrors = new List<decimal>();
        var treeResiduals = new List<double>();
        var naiveResiduals = new List<double>();

        for (var t = start; t < end; t++)
        {
            var actual = litres[t];
            var baseline = litres[t - WindowMonths];
            if (actual == 0m)
            {
                continue;
            }

            var actualChange = actual / baseline - 1;
            naiveResiduals.Add((double)actualChange);
            naiveErrors.Add(Math.Abs(actual - baseline) / actual);

            var trainRows = TrainingRows(yoy, priceYoy, months, t);
            if (trainRows.Count < 12)
            {
                // Too little history to fit: the tree answers like the baseline for this month.
                treeResiduals.Add((double)actualChange);
                treeErrors.Add(Math.Abs(actual - baseline) / actual);
                continue;
            }

            using var engine = Train(new MLContext(seed: 1), trainRows);
            var predictedChange = (decimal)engine.Predict(
                FeaturesAt(yoy, priceYoy, t, months[t])).Score;
            var predicted = baseline * (1 + predictedChange);

            treeResiduals.Add((double)(actualChange - predictedChange));
            treeErrors.Add(Math.Abs(actual - predicted) / actual);
        }

        var tree = treeErrors.Count == 0 ? 0m : treeErrors.Average() * 100m;
        var naive = naiveErrors.Count == 0 ? 0m : naiveErrors.Average() * 100m;
        return new WindowResult(tree, naive, treeResiduals, naiveResiduals);
    }

    private sealed record WindowResult(
        decimal TreeMape, decimal NaiveMape, List<double> TreeResiduals, List<double> NaiveResiduals);

    // Rows whose target month is strictly before `targetIndex`.
    private static List<DemandFeatures> TrainingRows(
        IReadOnlyList<decimal?> yoy, IReadOnlyList<decimal?> priceYoy, IReadOnlyList<DateOnly> months, int targetIndex)
    {
        var rows = new List<DemandFeatures>();
        for (var t = WarmupMonths; t < targetIndex; t++)
        {
            if (yoy[t] is not { } label)
            {
                continue;
            }

            var features = FeaturesAt(yoy, priceYoy, t, months[t]);
            features.Label = (float)label;
            rows.Add(features);
        }
        return rows;
    }

    // Features known at the start of month `t`: the three YoY changes before it, the price YoY change and
    // the calendar month. The label is filled in by the caller.
    private static DemandFeatures FeaturesAt(
        IReadOnlyList<decimal?> yoy, IReadOnlyList<decimal?> priceYoy, int t, DateOnly month) => new()
        {
            Yoy1 = (float)(yoy[t - 1] ?? 0m),
            Yoy2 = (float)(yoy[t - 2] ?? 0m),
            Yoy3 = (float)(yoy[t - 3] ?? 0m),
            PriceYoy = (float)(priceYoy[t - 1] ?? 0m),
            Month = month.Month,
        };

    private static PredictionEngine<DemandFeatures, DemandPrediction> Train(MLContext ml, List<DemandFeatures> rows)
    {
        var data = ml.Data.LoadFromEnumerable(rows);
        var options = new FastTreeRegressionTrainer.Options
        {
            NumberOfLeaves = 4,
            NumberOfTrees = 100,
            LearningRate = 0.1,
            MinimumExampleCountPerLeaf = 3,
            // Same reason as ForecastService: one fit has a few dozen rows, so fanning it out over every
            // core of the server costs more in thread contention than it saves.
            NumberOfThreads = 1,
        };
        var pipeline = ml.Transforms
            .Concatenate("Features", nameof(DemandFeatures.Yoy1), nameof(DemandFeatures.Yoy2), nameof(DemandFeatures.Yoy3),
                nameof(DemandFeatures.PriceYoy), nameof(DemandFeatures.Month))
            .Append(ml.Regression.Trainers.FastTree(options));
        return ml.Model.CreatePredictionEngine<DemandFeatures, DemandPrediction>(pipeline.Fit(data));
    }

    // YoY change at index i (i >= 12); earlier indices are null.
    internal static List<decimal?> Yoy(IReadOnlyList<decimal> series)
    {
        var result = new List<decimal?>(series.Count);
        for (var i = 0; i < series.Count; i++)
        {
            result.Add(i < 12 || series[i - 12] == 0m ? null : series[i] / series[i - 12] - 1);
        }

        return result;
    }

    private async Task<(List<DateOnly> Months, List<decimal> Litres, List<decimal> Price)> LoadSeriesAsync(
        FuelProduct product, CancellationToken ct)
    {
        var sales = await db.FuelSales
            .Where(x => x.Product == product)
            .OrderBy(x => x.Month)
            .Select(x => new { x.Month, x.Litres })
            .ToListAsync(ct);

        var prices = await db.RetailPrices
            .Where(x => x.Product == product && x.WithTaxes)
            .Select(x => new { x.Week, x.EurPerLitre })
            .ToListAsync(ct);

        var monthlyPrice = prices
            .GroupBy(x => new DateOnly(x.Week.Year, x.Week.Month, 1))
            .ToDictionary(g => g.Key, g => g.Average(x => x.EurPerLitre));

        // Only months that have both a sales figure and an average price are used.
        var joined = sales
            .Where(s => monthlyPrice.ContainsKey(s.Month))
            .Select(s => (Month: s.Month, Litres: s.Litres, Price: monthlyPrice[s.Month]))
            .ToList();

        return (joined.Select(x => x.Month).ToList(), joined.Select(x => x.Litres).ToList(),
            joined.Select(x => x.Price).ToList());
    }

    private static decimal Round(decimal value) => Math.Round(value, 2);
}

// One training row. Every input is a change, matching the price model.
public sealed class DemandFeatures
{
    [ColumnName("Label")]
    public float Label { get; set; }

    public float Yoy1 { get; set; }
    public float Yoy2 { get; set; }
    public float Yoy3 { get; set; }
    public float PriceYoy { get; set; }
    public float Month { get; set; }
}

public sealed class DemandPrediction
{
    [ColumnName("Score")]
    public float Score { get; set; }
}
