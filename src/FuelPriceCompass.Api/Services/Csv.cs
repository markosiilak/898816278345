using System.Globalization;
using System.Text;

namespace FuelPriceCompass.Api.Services;

// Plain CSV for Power BI and spreadsheets: comma separator, dot decimals, ISO dates, UTF-8 with a BOM
// so Excel reads the Estonian letters correctly. Values are culture-invariant on purpose; the reader's
// locale decides how the file is displayed, not how it is written.
public static class Csv
{
    public static byte[] Build(IEnumerable<string> header, IEnumerable<IEnumerable<string>> rows)
    {
        var text = new StringBuilder();
        text.Append(string.Join(',', header.Select(Escape))).Append("\r\n");
        foreach (var row in rows)
        {
            text.Append(string.Join(',', row.Select(Escape))).Append("\r\n");
        }

        var bom = Encoding.UTF8.GetPreamble();
        return bom.Concat(Encoding.UTF8.GetBytes(text.ToString())).ToArray();
    }

    public static string Number(decimal value) => value.ToString("0.####", CultureInfo.InvariantCulture);

    // Quotes a field that contains a separator, a quote or a line break (RFC 4180).
    internal static string Escape(string value) =>
        value.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? $"\"{value.Replace("\"", "\"\"")}\"" : value;
}
