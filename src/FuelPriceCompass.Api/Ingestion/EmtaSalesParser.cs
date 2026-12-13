using System.Globalization;
using ClosedXML.Excel;
using FuelPriceCompass.Shared;

namespace FuelPriceCompass.Api.Ingestion;

// Litres sold from filling stations in one month, for one product.
public sealed record NationalSale(DateOnly Month, FuelProduct Product, decimal Litres);

// Litres sold in one county in one month. The county sheets report 95 and 98 together, so the fuel
// is "petrol" or "diesel" rather than a product.
public sealed record CountyFuelSale(DateOnly Month, string Fuel, string County, decimal Litres);

// Parser for the Tax and Customs Board workbook "Kütuse müügi koondandmed": monthly litres compiled
// from the sales reports every filling station has to file.
//
// Every sheet used here has a header row starting with "Aasta" (year) and "Kuu" (month). The year is
// only written on the first row of each year, and numbers may be stored as text. Columns are located
// by their header text, so an inserted column does not silently shift the values.
public static class EmtaSalesParser
{
    public const string NationalSheet = "Müük lõpptarbijale";
    public const string PetrolCountySheet = "B maakondlik";
    public const string DieselCountySheet = "DK maakondlik";

    public static IReadOnlyList<NationalSale> ParseNational(Stream workbook)
    {
        using var book = new XLWorkbook(workbook);
        var sheet = book.Worksheet(NationalSheet);
        var header = HeaderRow(sheet);

        var columns = new[]
        {
            (Product: FuelProduct.Euro95, Column: Column(header, "< 98", "jaemüük")),
            (Product: FuelProduct.Euro98, Column: Column(header, "≥ 98", "jaemüük")),
            (Product: FuelProduct.Diesel, Column: Column(header, "Diislikütuse", "jaemüük")),
        };

        return [.. from row in MonthRows(sheet, header)
                   from column in columns
                   let litres = Number(row.Row.Cell(column.Column))
                   where litres > 0
                   select new NationalSale(row.Month, column.Product, Math.Round(litres.Value, 2))];
    }

    public static IReadOnlyList<CountyFuelSale> ParseCounties(Stream workbook)
    {
        using var book = new XLWorkbook(workbook);
        var result = new List<CountyFuelSale>();

        foreach (var (name, fuel) in new[] { (PetrolCountySheet, "petrol"), (DieselCountySheet, "diesel") })
        {
            var sheet = book.Worksheet(name);
            var header = HeaderRow(sheet);
            var counties = header.CellsUsed()
                .Where(x => x.Address.ColumnNumber > 2)
                .Select(x => (Column: x.Address.ColumnNumber, County: x.GetString().Trim()))
                .ToList();

            foreach (var (month, row) in MonthRows(sheet, header))
            {
                foreach (var (column, county) in counties)
                {
                    if (Number(row.Cell(column)) is { } litres and > 0)
                    {
                        result.Add(new CountyFuelSale(month, fuel, county, Math.Round(litres, 2)));
                    }
                }
            }
        }

        return result;
    }

    private static IXLRow HeaderRow(IXLWorksheet sheet) =>
        sheet.RowsUsed().FirstOrDefault(x => x.Cell(1).GetString().Trim() == "Aasta")
        ?? throw new FormatException($"Header row 'Aasta' not found in sheet '{sheet.Name}'.");

    private static int Column(IXLRow header, string first, string second) =>
        header.CellsUsed()
            .FirstOrDefault(x => x.GetString().Contains(first) && x.GetString().Contains(second)
                && !x.GetString().Contains("Eriotstarbeli"))
            ?.Address.ColumnNumber
        ?? throw new FormatException($"Column '{first} ... {second}' not found in EMTA workbook.");

    // Data rows with their month, carrying the year down from the row that states it.
    private static IEnumerable<(DateOnly Month, IXLRow Row)> MonthRows(IXLWorksheet sheet, IXLRow header)
    {
        var year = 0;

        foreach (var row in sheet.RowsUsed().Where(x => x.RowNumber() > header.RowNumber()))
        {
            if (Number(row.Cell(1)) is { } stated)
            {
                year = (int)stated;
            }

            if (year == 0 || Number(row.Cell(2)) is not { } month || month is < 1 or > 12)
            {
                continue;
            }

            yield return (new DateOnly(year, (int)month, 1), row);
        }
    }

    private static decimal? Number(IXLCell cell)
    {
        if (cell.Value.IsNumber)
        {
            return (decimal)cell.Value.GetNumber();
        }

        return decimal.TryParse(cell.GetString().Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;
    }
}
