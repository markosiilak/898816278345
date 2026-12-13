using System.Text.Json;

namespace FuelPriceCompass.Api.Ingestion;

// Parser for the Yahoo Finance chart endpoint, the only public source found for refined product
// prices that returns JSON, needs no key and can be re-queried as new periods are published.
//
// Response shape (one series per request):
//
// {
//   "chart": {
//     "result": [{
//       "timestamp": [1765440000, 1765526400, ...],
//       "indicators": { "quote": [{ "close": [2.34, null, ...] }] }
//     }],
//     "error": null
//   }
// }
//
// `timestamp` and `close` are parallel arrays and a close is null for days without a trade, so the
// two arrays are zipped and the nulls dropped.
public static class YahooChartParser
{
    // Reads the daily closing prices of the first series in the response.
    //
    // json: Raw response body of /v8/finance/chart/{symbol}.
    // Prices ordered oldest first, in the unit the symbol is quoted in (USD per gallon for the
    // NYMEX refined product contracts).
    public static IReadOnlyList<(DateOnly Date, decimal Value)> ParseDailyCloses(string json)
    {
        using var doc = JsonDocument.Parse(json);

        if (!doc.RootElement.TryGetProperty("chart", out var chart))
        {
            return [];
        }

        // Yahoo reports "no data for symbol" as a 200 with the error inside the body.
        if (chart.TryGetProperty("error", out var error) && error.ValueKind is not JsonValueKind.Null)
        {
            throw new InvalidOperationException($"Yahoo Finance error: {error}");
        }

        if (!chart.TryGetProperty("result", out var results) || results.ValueKind is not JsonValueKind.Array)
        {
            return [];
        }

        var series = results.EnumerateArray().FirstOrDefault();
        if (series.ValueKind is not JsonValueKind.Object)
        {
            return [];
        }

        if (!series.TryGetProperty("timestamp", out var timestamps) ||
            timestamps.ValueKind is not JsonValueKind.Array)
        {
            return [];
        }

        if (!series.TryGetProperty("indicators", out var indicators) ||
            !indicators.TryGetProperty("quote", out var quotes) ||
            quotes.ValueKind is not JsonValueKind.Array ||
            quotes.GetArrayLength() == 0)
        {
            return [];
        }

        if (!quotes[0].TryGetProperty("close", out var closes))
        {
            return [];
        }

        var result = new List<(DateOnly, decimal)>(timestamps.GetArrayLength());
        var index = 0;

        foreach (var timestamp in timestamps.EnumerateArray())
        {
            // The arrays are parallel; a shorter close array simply ends the series.
            if (index >= closes.GetArrayLength())
            {
                break;
            }

            var close = closes[index++];
            if (close.ValueKind is not JsonValueKind.Number)
            {
                continue;
            }

            // Daily bars are stamped at the exchange close, so the UTC date is the trading day.
            var date = DateOnly.FromDateTime(
                DateTimeOffset.FromUnixTimeSeconds(timestamp.GetInt64()).UtcDateTime);

            result.Add((date, close.GetDecimal()));
        }

        return result.OrderBy(x => x.Item1).ToList();
    }
}
