using System.Globalization;

namespace FuelPriceCompass.Api.Ingestion;

// Parsers for the two daily CSV series: the Brent spot price and the ECB EUR/USD reference rate.
// Both are pure functions over the CSV text so they can be unit tested without network access.
public static class CsvSeriesParser
{
    // Parses a FRED-style series ("observation_date,VALUE_COLUMN"). Missing observations are
    // written as "." and are skipped rather than treated as zero.
    //
    // csv: Raw CSV text.
    // valueColumn: Header name of the value column, e.g. "DCOILBRENTEU".
    public static IReadOnlyList<(DateOnly Date, decimal Value)> ParseFredSeries(string csv, string valueColumn)
    {
        var lines = csv.Split('\n', StringSplitOptions.RemoveEmptyEntries);

        var header = lines[0].Split(',');
        var index = Array.FindIndex(header, h => h.Trim().Equals(valueColumn, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
        {
            throw new FormatException($"Column '{valueColumn}' not found in FRED CSV.");
        }

        return ReadRows(lines, dateIndex: 0, valueIndex: index);
    }

    // Parses a two-column "Date,Price" CSV. Used for the Brent series because the public mirror
    // of FRED's DCOILBRENTEU is served in this format.
    public static IReadOnlyList<(DateOnly Date, decimal Value)> ParseTwoColumnCsv(string csv) =>
        ReadRows(csv.Split('\n', StringSplitOptions.RemoveEmptyEntries), dateIndex: 0, valueIndex: 1);

    // Parses the ECB data portal CSV export. Column positions are resolved from the header
    // instead of being hard-coded, because the export carries 30+ metadata columns.
    public static IReadOnlyList<(DateOnly Date, decimal Value)> ParseEcbSeries(string csv)
    {
        var lines = csv.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length < 2)
        {
            return [];
        }

        var header = lines[0].Split(',');
        var timeIndex = Array.FindIndex(header, h => h.Trim() == "TIME_PERIOD");
        var valueIndex = Array.FindIndex(header, h => h.Trim() == "OBS_VALUE");
        if (timeIndex < 0 || valueIndex < 0)
        {
            throw new FormatException("Unexpected ECB CSV layout.");
        }

        return ReadRows(lines, timeIndex, valueIndex);
    }

    // The part all three layouts share: skip the header, then keep every row whose date column is a date
    // and whose value column is a number ("." and empty cells are dropped, never read as zero).
    private static List<(DateOnly Date, decimal Value)> ReadRows(string[] lines, int dateIndex, int valueIndex)
    {
        var result = new List<(DateOnly, decimal)>();
        var width = Math.Max(dateIndex, valueIndex) + 1;

        foreach (var line in lines.Skip(1))
        {
            var parts = line.Split(',');
            if (parts.Length < width)
            {
                continue;
            }

            if (!DateOnly.TryParse(parts[dateIndex].Trim(), CultureInfo.InvariantCulture, out var date))
            {
                continue;
            }

            if (!decimal.TryParse(parts[valueIndex].Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var value))
            {
                continue;
            }

            result.Add((date, value));
        }

        return result;
    }
}
