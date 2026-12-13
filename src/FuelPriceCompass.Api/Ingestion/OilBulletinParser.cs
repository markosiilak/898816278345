using ClosedXML.Excel;

namespace FuelPriceCompass.Api.Ingestion;

// One parsed price row. Every product is nullable because countries do not report all of them
// (Estonia, for example, has no fuel oil columns filled in).
public sealed record WeeklyRetailPrices(
    DateOnly Week,
    decimal? Euro95,
    decimal? Diesel,
    decimal? HeatingOil,
    decimal? Lpg);

// One "since" entry from the VAT or excise sheet. The values are kept exactly as reported
// (per 1000 litres for excise, percentage points for VAT); the caller applies the unit.
public sealed record RateChange(
    DateOnly Since,
    decimal? Euro95,
    decimal? Diesel,
    decimal? HeatingOil,
    decimal? Lpg);

// Parser for the European Commission Weekly Oil Bulletin workbook.
// Note: the bulletin has no 98 octane column, so FuelProduct.Euro98 is not ingested here.
//
// Workbook layout (verified against the real file):
//
// - Sheet "Prices with taxes"/"Prices wo taxes": column A is the week date, followed by one
//   8-column block per country: CTR label, scale, Euro95, Diesel, HeatingOil, FuelOil1, FuelOil2, LPG.
//   Values are in national currency per 1000 litres.
// - Sheets "VAT" and "Excise duties": column A is the CTR label, column B the "Since" date and
//   columns C–H are the product rates. A country label is written once and covers the following rows.
//
// The parser deliberately depends on nothing but the sheet names and those offsets, so a change in
// the upstream layout fails loudly in the unit tests instead of silently shifting every price.
public static class OilBulletinParser
{
    // Sheet with pump prices including excise and VAT (the one used for the decomposition).
    public const string PricesWithTaxesSheet = "Prices with taxes";

    // Sheet with prices excluding taxes; ingested separately to keep the net price available.
    public const string PricesWithoutTaxesSheet = "Prices wo taxes";

    // Sheet with the VAT rate history per country.
    public const string VatSheet = "VAT";

    // Sheet with the excise duty history per country and product.
    public const string ExciseSheet = "Excise duties";

    // Reads the weekly price series of one country from a price sheet.
    //
    // workbook: The unzipped .xlsx stream; it is read once and not disposed.
    // countryCode: ISO-style code used by the bulletin, e.g. "EE" (matched as "EE_").
    // withTaxes: Selects the "Prices with taxes" or "Prices wo taxes" sheet.
    // Rows ordered oldest first; weeks without any product value are skipped.
    public static IReadOnlyList<WeeklyRetailPrices> ParsePrices(
        Stream workbook, string countryCode = "EE", bool withTaxes = true)
    {
        using var wb = new XLWorkbook(workbook);
        var ws = wb.Worksheet(withTaxes ? PricesWithTaxesSheet : PricesWithoutTaxesSheet);
        var (headerRow, startCol) = FindCountryBlock(ws, countryCode);

        var result = new List<WeeklyRetailPrices>();

        // The block header shares its row with the first data row, so the loop must start there.
        // Rows without a parseable date in column A (titles, units) are skipped naturally.
        for (var row = headerRow; row <= ws.LastRowUsed()!.RowNumber(); row++)
        {
            if (ReadDate(ws.Cell(row, 1)) is not { } week)
            {
                continue;
            }

            var prices = new WeeklyRetailPrices(
                week,
                ReadPricePerLitre(ws.Cell(row, startCol + 2)),
                ReadPricePerLitre(ws.Cell(row, startCol + 3)),
                ReadPricePerLitre(ws.Cell(row, startCol + 4)),
                ReadPricePerLitre(ws.Cell(row, startCol + 7)));

            if (prices is { Euro95: null, Diesel: null, HeatingOil: null, Lpg: null })
            {
                continue;
            }

            result.Add(prices);
        }

        return result.OrderBy(x => x.Week).ToList();
    }

    // Reads a "CTR / Since / values" history sheet (VAT or excise duties) for one country.
    //
    // workbook: The unzipped .xlsx stream; it is read once and not disposed.
    // sheetName: Use VatSheet or ExciseSheet.
    // countryCode: ISO-style code used by the bulletin, e.g. "EE".
    // Changes ordered by their validity start date, oldest first.
    public static IReadOnlyList<RateChange> ParseRateHistory(
        Stream workbook, string sheetName, string countryCode = "EE")
    {
        using var wb = new XLWorkbook(workbook);
        var ws = wb.Worksheet(sheetName);

        var result = new List<RateChange>();
        var isCurrentCountry = false;

        // Data starts on row 5; rows above hold the title, units and column headers.
        for (var row = 5; row <= ws.LastRowUsed()!.RowNumber(); row++)
        {
            // The country cell is only filled on the first row of the group (merged cell),
            // so the previous value is carried forward until another country starts.
            var ctr = ws.Cell(row, 1).GetString().Trim();
            if (ctr.Length > 0)
            {
                isCurrentCountry = ctr == countryCode + "_";
            }

            if (!isCurrentCountry)
            {
                continue;
            }

            if (ReadDate(ws.Cell(row, 2)) is not { } since)
            {
                continue;
            }

            result.Add(new RateChange(
                since,
                ReadRate(ws.Cell(row, 3)),
                ReadRate(ws.Cell(row, 4)),
                ReadRate(ws.Cell(row, 5)),
                ReadRate(ws.Cell(row, 8))));
        }

        return result.OrderBy(x => x.Since).ToList();
    }

    // Locates the country's first column and the header row by searching for the "EE_" label in
    // the top rows. The columns inside a block never move, only the block position differs per
    // country and per currency section (national currency vs EUR).
    private static (int Row, int Col) FindCountryBlock(IXLWorksheet ws, string countryCode)
    {
        var needle = countryCode + "_";
        foreach (var row in ws.RowsUsed().Take(10))
        {
            foreach (var cell in row.CellsUsed())
            {
                if (string.Equals(cell.GetString().Trim(), needle, StringComparison.OrdinalIgnoreCase))
                {
                    return (row.RowNumber(), cell.Address.ColumnNumber);
                }
            }
        }

        throw new InvalidOperationException($"Country block '{needle}' not found in sheet '{ws.Name}'.");
    }

    // Reads a date cell that may be either a real date or a raw Excel serial number. The range
    // check rejects numbers that are values, not dates.
    private static DateOnly? ReadDate(IXLCell cell)
    {
        if (cell.DataType == XLDataType.DateTime)
        {
            return DateOnly.FromDateTime(cell.GetDateTime());
        }

        return cell.TryGetValue<double>(out var serial) && serial is > 20000 and < 80000
            ? DateOnly.FromDateTime(DateTime.FromOADate(serial))
            : null;
    }

    // Converts the bulletin's "per 1000 litres" figure into €/litre.
    private static decimal? ReadPricePerLitre(IXLCell cell) =>
        cell.TryGetValue<decimal>(out var per1000) && per1000 > 0 ? Math.Round(per1000 / 1000m, 4) : null;

    // Reads a rate as reported, without any unit conversion.
    private static decimal? ReadRate(IXLCell cell) => cell.TryGetValue<decimal>(out var v) ? v : null;
}
