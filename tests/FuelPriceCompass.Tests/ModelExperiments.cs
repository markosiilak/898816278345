using System.Globalization;
using System.Text;
using FuelPriceCompass.Api.Data;
using FuelPriceCompass.Api.Services;
using FuelPriceCompass.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.ML;
using Microsoft.ML.Data;
using Microsoft.ML.Trainers.FastTree;

namespace FuelPriceCompass.Tests;

// Offline experiments behind the choices in readme-arendus.md section 4. It is NOT a regular test: it does nothing
// unless FPC_EXPERIMENT_DB points at a copy of the SQLite database, so CI and `dotnet test` stay fast.
//
//   FPC_EXPERIMENT_DB=/path/to/copy.db FPC_EXPERIMENT_OUT=/tmp/experiment.md dotnet test tests/FuelPriceCompass.Tests \
//       --filter ModelExperiments
//
// What it measures, with the same walk-forward scheme as ForecastService (52 weeks per window, 6 windows, the
// model sees only weeks before the one it predicts):
//   1. the served tree against alternatives: naive, ridge regression on the same change features, and a tree that
//      predicts the price level instead of the change (the thing section 4 says does worse);
//   2. how the deployment rule reacts to the number of windows required (1..6);
//   3. FastTree settings (leaves x trees), to see whether the 16 x 150 setting is a lucky pick;
//   4. what a "wait" call would have been worth: how often the price really fell after a predicted drop.
// The harness reproduces ForecastService's own numbers for the served tree (checked in the written report), so the
// comparison is against the real model and not against a look-alike.
public sealed class ModelExperiments
{
    private const int BacktestWeeks = 52;
    private const int Windows = 6;
    private const int WarmupWeeks = 52;

    private static readonly string[] ChangeColumns =
    [
        nameof(PriceFeatures.Change1), nameof(PriceFeatures.Change2), nameof(PriceFeatures.Change3),
        nameof(PriceFeatures.Change4), nameof(PriceFeatures.ProductCostChange),
        nameof(PriceFeatures.ProductCostChange1), nameof(PriceFeatures.ExciseChange), nameof(PriceFeatures.VatChange),
    ];

    private static readonly string[] LevelColumns =
        [nameof(LevelFeatures.Lag1), nameof(LevelFeatures.Lag2), nameof(LevelFeatures.Lag3), nameof(LevelFeatures.Lag4),
         nameof(LevelFeatures.ProductCost), nameof(LevelFeatures.Excise), nameof(LevelFeatures.Vat)];

    // Prediction of a pump price level: same weekly series, but the label is the next price itself.
    public sealed class LevelFeatures
    {
        [ColumnName("Label")] public float Label { get; set; }
        public float Lag1 { get; set; }
        public float Lag2 { get; set; }
        public float Lag3 { get; set; }
        public float Lag4 { get; set; }
        public float ProductCost { get; set; }
        public float Excise { get; set; }
        public float Vat { get; set; }
    }

    private sealed record Candidate(string Name, Func<IReadOnlyList<DecompositionPoint>, int, double> PredictPrice);

    [Fact]
    public async Task Compare_models()
    {
        var path = Environment.GetEnvironmentVariable("FPC_EXPERIMENT_DB");
        if (string.IsNullOrWhiteSpace(path))
        {
            return; // not an experiment run
        }

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite($"Data Source={path};Mode=ReadOnly").Options;
        await using var db = new AppDbContext(options);
        var decomposition = new DecompositionService(db);

        var report = new StringBuilder();
        foreach (var product in new[] { FuelProduct.Diesel, FuelProduct.Euro95, FuelProduct.HeatingOil })
        {
            var series = (await decomposition.GetAsync(product, new DateOnly(2011, 1, 1), CancellationToken.None)).Points;
            report.Append(RunProduct(product, series));
        }

        var outPath = Environment.GetEnvironmentVariable("FPC_EXPERIMENT_OUT");
        if (!string.IsNullOrWhiteSpace(outPath))
        {
            await File.WriteAllTextAsync(outPath, report.ToString());
        }
    }

    private static string RunProduct(FuelProduct product, IReadOnlyList<DecompositionPoint> series)
    {
        var ml = new MLContext(seed: 1);
        var changeRows = Enumerable.Range(WarmupWeeks, series.Count - 1 - WarmupWeeks)
            .Select(i => ChangeRow(series, i, series[i + 1].Retail - series[i].Retail)).ToList();
        var levelRows = Enumerable.Range(WarmupWeeks, series.Count - 1 - WarmupWeeks)
            .Select(i => LevelRow(series, i, series[i + 1].Retail)).ToList();

        // Each candidate is evaluated per window; `fit(index)` trains on rows known strictly before `index`.
        var names = new List<string> { "naive", "tree 16x150 (served)", "ridge (change features)", "tree on price level" };
        var grid = new[] { (4, 50), (8, 100), (32, 300) };
        names.AddRange(grid.Select(g => $"tree {g.Item1}x{g.Item2}"));

        var mape = names.ToDictionary(n => n, _ => new double[Windows]);
        var mae = names.ToDictionary(n => n, _ => new double[Windows]);
        var treeCalls = new List<(double Predicted, double Actual, double Margin)>();
        var allChanges = new List<double>();

        for (var window = 0; window < Windows; window++)
        {
            var last = series.Count - 1 - window * BacktestWeeks;
            var first = last - BacktestWeeks + 1;
            var errors = names.ToDictionary(n => n, _ => new List<double>());
            var pct = names.ToDictionary(n => n, _ => new List<double>());
            var windowCalls = new List<(double Predicted, double Actual)>();

            for (var index = first; index <= last; index++)
            {
                var training = index - WarmupWeeks - 1;
                if (training < 30)
                {
                    continue;
                }

                var actual = (double)series[index].Retail;
                var previous = (double)series[index - 1].Retail;
                var predictions = new Dictionary<string, double>
                {
                    ["naive"] = previous,
                    ["tree 16x150 (served)"] = previous + PredictChange(ml, changeRows.Take(training).ToList(), series, index, 16, 150),
                    ["ridge (change features)"] = previous + RidgeChange(changeRows.Take(training).ToList(), ChangeRow(series, index - 1, 0m)),
                    ["tree on price level"] = PredictLevel(ml, levelRows.Take(training).ToList(), LevelRow(series, index - 1, 0m)),
                };
                foreach (var (leaves, trees) in grid)
                {
                    predictions[$"tree {leaves}x{trees}"] =
                        previous + PredictChange(ml, changeRows.Take(training).ToList(), series, index, leaves, trees);
                }

                foreach (var name in names)
                {
                    var error = Math.Abs(actual - predictions[name]);
                    errors[name].Add(error);
                    pct[name].Add(error / actual * 100);
                }

                windowCalls.Add((predictions["tree 16x150 (served)"] - previous, actual - previous));
                allChanges.Add(actual - previous);
            }

            foreach (var name in names)
            {
                mae[name][window] = errors[name].Average();
                mape[name][window] = pct[name].Average();
            }

            // The margin the advice rule uses is the model's MAE; a call is a predicted drop larger than it.
            var margin = mae["tree 16x150 (served)"][window];
            treeCalls.AddRange(windowCalls.Select(c => (c.Predicted, c.Actual, margin)));
        }

        return Format(product, names, mape, mae, treeCalls, allChanges);
    }

    private static string Format(
        FuelProduct product, List<string> names, Dictionary<string, double[]> mape, Dictionary<string, double[]> mae,
        List<(double Predicted, double Actual, double Margin)> calls, List<double> allChanges)
    {
        var c = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine($"## {product}");
        sb.AppendLine();
        sb.AppendLine("MAPE % per window (window 1 = latest 52 weeks, window 6 = oldest); wins = windows with a lower MAPE than naive.");
        sb.AppendLine();
        sb.AppendLine("| Model | " + string.Join(" | ", Enumerable.Range(1, Windows).Select(w => $"W{w}")) + " | Mean | Wins | Latest MAE |");
        sb.AppendLine("|---|" + string.Concat(Enumerable.Repeat("---:|", Windows + 3)));
        foreach (var name in names)
        {
            var wins = Enumerable.Range(0, Windows).Count(w => mape[name][w] < mape["naive"][w]);
            sb.AppendLine($"| {name} | " + string.Join(" | ", mape[name].Select(v => v.ToString("0.00", c)))
                + $" | {mape[name].Average().ToString("0.00", c)} | {(name == "naive" ? "-" : wins.ToString(c))} | {mae[name][0].ToString("0.0000", c)} |");
        }

        // Deployment rule sensitivity for the served tree: latest window won AND at least k windows won.
        var served = "tree 16x150 (served)";
        var served_wins = Enumerable.Range(0, Windows).Count(w => mape[served][w] < mape["naive"][w]);
        var latestWon = mape[served][0] < mape["naive"][0];
        sb.AppendLine();
        sb.AppendLine("Deployment rule (latest window won AND at least k of 6 windows won), served tree:");
        sb.AppendLine();
        sb.AppendLine("| k | " + string.Join(" | ", Enumerable.Range(1, Windows)) + " |");
        sb.AppendLine("|---|" + string.Concat(Enumerable.Repeat("---|", Windows)));
        sb.AppendLine("| tree deployed | " + string.Join(" | ", Enumerable.Range(1, Windows).Select(k => latestWon && served_wins >= k ? "yes" : "no")) + " |");

        // What a "wait" call would have been worth over all 312 backtest weeks.
        var made = calls.Where(x => x.Predicted < -x.Margin).ToList();
        var fell = made.Count(x => x.Actual < 0);
        sb.AppendLine();
        sb.AppendLine("Wait calls (predicted drop larger than the window's MAE), pooled over 6 windows:");
        sb.AppendLine();
        sb.AppendLine($"- weeks tested: {calls.Count}; base rate of a price fall in a week: {(allChanges.Count(x => x < 0) * 100.0 / allChanges.Count).ToString("0.0", c)}%");
        sb.AppendLine(made.Count == 0
            ? "- calls: 0"
            : $"- calls: {made.Count}; price fell after {fell} ({(fell * 100.0 / made.Count).ToString("0.0", c)}%); average next-week change after a call: {(made.Average(x => x.Actual) * 100).ToString("0.0", c)} cents/l");
        sb.AppendLine();
        return sb.ToString();
    }

    // Features of week `index`, label = the change to the following week (copy of ForecastService.BuildRow).
    private static PriceFeatures ChangeRow(IReadOnlyList<DecompositionPoint> series, int index, decimal label)
    {
        var point = series[index];
        var previous = series[index - 1];
        float Change(int back) => (float)(series[index - back].Retail - series[index - back - 1].Retail);
        return new PriceFeatures
        {
            Label = (float)label,
            Change1 = Change(0),
            Change2 = Change(1),
            Change3 = Change(2),
            Change4 = Change(3),
            ProductCostChange = (float)(point.ProductCost - previous.ProductCost),
            ProductCostChange1 = (float)(previous.ProductCost - series[index - 2].ProductCost),
            ExciseChange = (float)(point.Excise - previous.Excise),
            VatChange = (float)(point.Vat - previous.Vat),
        };
    }

    private static LevelFeatures LevelRow(IReadOnlyList<DecompositionPoint> series, int index, decimal nextPrice) => new()
    {
        Label = (float)nextPrice,
        Lag1 = (float)series[index].Retail,
        Lag2 = (float)series[index - 1].Retail,
        Lag3 = (float)series[index - 2].Retail,
        Lag4 = (float)series[index - 3].Retail,
        ProductCost = (float)series[index].ProductCost,
        Excise = (float)series[index].Excise,
        Vat = (float)series[index].Vat,
    };

    private static double PredictChange(
        MLContext ml, List<PriceFeatures> rows, IReadOnlyList<DecompositionPoint> series, int index, int leaves, int trees)
    {
        var options = new FastTreeRegressionTrainer.Options
        {
            NumberOfLeaves = leaves,
            NumberOfTrees = trees,
            LearningRate = 0.1,
            MinimumExampleCountPerLeaf = 5,
            NumberOfThreads = 1,
        };
        var pipeline = ml.Transforms.Concatenate("Features", ChangeColumns).Append(ml.Regression.Trainers.FastTree(options));
        using var engine = ml.Model.CreatePredictionEngine<PriceFeatures, PricePrediction>(pipeline.Fit(ml.Data.LoadFromEnumerable(rows)));
        return engine.Predict(ChangeRow(series, index - 1, 0m)).Score;
    }

    private static double PredictLevel(MLContext ml, List<LevelFeatures> rows, LevelFeatures query)
    {
        var options = new FastTreeRegressionTrainer.Options
        {
            NumberOfLeaves = 16,
            NumberOfTrees = 150,
            LearningRate = 0.1,
            MinimumExampleCountPerLeaf = 5,
            NumberOfThreads = 1,
        };
        var pipeline = ml.Transforms.Concatenate("Features", LevelColumns).Append(ml.Regression.Trainers.FastTree(options));
        using var engine = ml.Model.CreatePredictionEngine<LevelFeatures, PricePrediction>(pipeline.Fit(ml.Data.LoadFromEnumerable(rows)));
        return engine.Predict(query).Score;
    }

    // Ridge regression with an intercept on standardised features (lambda 1 on n of a few hundred rows): the
    // simplest sensible alternative for a small, almost random-walk series. Closed form, deterministic.
    private static double RidgeChange(List<PriceFeatures> rows, PriceFeatures query)
    {
        double[] X(PriceFeatures f) =>
            [f.Change1, f.Change2, f.Change3, f.Change4, f.ProductCostChange, f.ProductCostChange1, f.ExciseChange, f.VatChange];
        var x = rows.Select(X).ToList();
        var y = rows.Select(r => (double)r.Label).ToArray();
        var p = x[0].Length;
        var mean = Enumerable.Range(0, p).Select(j => x.Average(r => r[j])).ToArray();
        var sd = Enumerable.Range(0, p).Select(j => Math.Sqrt(x.Average(r => (r[j] - mean[j]) * (r[j] - mean[j])))).Select(s => s < 1e-12 ? 1 : s).ToArray();
        var yMean = y.Average();

        // Normal equations (Z'Z + lambda I) w = Z'(y - mean), solved by Gauss-Jordan elimination.
        var a = new double[p, p + 1];
        for (var i = 0; i < p; i++)
        {
            for (var j = 0; j < p; j++)
            {
                a[i, j] = x.Sum(r => (r[i] - mean[i]) / sd[i] * ((r[j] - mean[j]) / sd[j])) + (i == j ? 1.0 : 0.0);
            }

            a[i, p] = x.Select((r, k) => (r[i] - mean[i]) / sd[i] * (y[k] - yMean)).Sum();
        }

        for (var col = 0; col < p; col++)
        {
            var pivot = Enumerable.Range(col, p - col).MaxBy(r => Math.Abs(a[r, col]));
            for (var k = 0; k <= p; k++)
            {
                (a[col, k], a[pivot, k]) = (a[pivot, k], a[col, k]);
            }

            for (var r = 0; r < p; r++)
            {
                if (r == col)
                {
                    continue;
                }

                var factor = a[r, col] / a[col, col];
                for (var k = col; k <= p; k++)
                {
                    a[r, k] -= factor * a[col, k];
                }
            }
        }

        var q = X(query);
        return yMean + Enumerable.Range(0, p).Sum(j => a[j, p] / a[j, j] * ((q[j] - mean[j]) / sd[j]));
    }
}
