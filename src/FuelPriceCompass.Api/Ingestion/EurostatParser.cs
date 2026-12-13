using System.Text.Json;

namespace FuelPriceCompass.Api.Ingestion;

// Parser for Eurostat JSON-stat2 responses.
//
// The query is always filtered down to a single series (geo, siec, nrg_bal,
// unit and freq are fixed), so only the time dimension varies. That allows the flat
// index in the value object to be used directly as the position in the time dimension.
public static class EurostatParser
{
    // Extracts a monthly series from the JSON-stat2 payload.
    //
    // Month/value pairs ordered oldest first, where the month is the first day of the month.
    // Values reported as 0 or as a string are returned as-is; the caller decides whether a zero
    // means "not yet reported" (that is what Eurostat publishes for future months).
    public static IReadOnlyList<(DateOnly Month, decimal ThousandTonnes)> ParseMonthlyConsumption(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var timeIndex = root.GetProperty("dimension").GetProperty("time")
            .GetProperty("category").GetProperty("index");

        // JSON-stat2 stores the time labels as "2026-08", so a day is appended to parse a full date.
        var byPosition = new Dictionary<int, DateOnly>();
        foreach (var entry in timeIndex.EnumerateObject())
        {
            if (!DateOnly.TryParse(entry.Name + "-01", out var month))
            {
                continue;
            }

            byPosition[entry.Value.GetInt32()] = month;
        }

        var result = new List<(DateOnly, decimal)>();
        foreach (var entry in root.GetProperty("value").EnumerateObject())
        {
            if (!int.TryParse(entry.Name, out var position))
            {
                continue;
            }

            if (!byPosition.TryGetValue(position, out var month))
            {
                continue;
            }

            // Values are numbers in practice; the string branch keeps the parser tolerant of the
            // "s"/"x" status encodings Eurostat uses for estimates and confidential cells.
            var value = entry.Value.ValueKind == JsonValueKind.Number
                ? entry.Value.GetDecimal()
                : entry.Value.GetString() is { } s && decimal.TryParse(s, out var parsed) ? parsed : 0m;

            result.Add((month, value));
        }

        return result.OrderBy(x => x.Item1).ToList();
    }
}
