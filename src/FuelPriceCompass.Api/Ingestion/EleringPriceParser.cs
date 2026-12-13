using System.Text.Json;
using FuelPriceCompass.Shared;

namespace FuelPriceCompass.Api.Ingestion;

// One 15-minute day-ahead spot price, EUR per MWh, exclusive of VAT.
public sealed record ElectricityInterval(DateTimeOffset Start, decimal EurPerMwh);

// Parser for the Elering NPS price API (https://dashboard.elering.ee/api/nps/price?start=...&end=...).
// The API republishes the Nord Pool day-ahead prices for Estonia without a key. Its layout:
//   {"success":true,"data":{"ee":[{"timestamp":1796083200,"price":96.68}, ...]}}
// timestamp is the Unix time (seconds, UTC) of the interval start; price is EUR/MWh without VAT.
public static class EleringPriceParser
{
    public const string Zone = "ee";

    public static IReadOnlyList<ElectricityInterval> Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        if (!root.TryGetProperty("success", out var success) || !success.GetBoolean())
        {
            throw new FormatException("Elering response is not successful.");
        }

        if (!root.GetProperty("data").TryGetProperty(Zone, out var series))
        {
            throw new FormatException($"Series '{Zone}' is missing from the Elering response.");
        }

        var result = new List<ElectricityInterval>(series.GetArrayLength());
        foreach (var item in series.EnumerateArray())
        {
            var start = DateTimeOffset.FromUnixTimeSeconds(item.GetProperty("timestamp").GetInt64());
            var price = item.GetProperty("price").GetDecimal();
            result.Add(new ElectricityInterval(start, price));
        }

        return result;
    }
}

// Turns intervals into monthly averages. Months follow the Estonian calendar (Europe/Tallinn), so a
// month starts at local midnight, not at UTC midnight.
public static class ElectricityAggregator
{
    // Converts EUR/MWh to cents per kWh: 1 EUR/MWh = 0.1 c/kWh.
    public static IReadOnlyList<ElectricityMonth> Monthly(IEnumerable<ElectricityInterval> intervals, TimeZoneInfo zone) =>
        intervals
            .GroupBy(x =>
            {
                var local = TimeZoneInfo.ConvertTime(x.Start, zone);
                return new DateOnly(local.Year, local.Month, 1);
            })
            .OrderBy(g => g.Key)
            .Select(g => new ElectricityMonth(
                g.Key,
                decimal.Round(g.Average(x => x.EurPerMwh) / 10m, 3, MidpointRounding.AwayFromZero),
                g.Count()))
            .ToList();
}
