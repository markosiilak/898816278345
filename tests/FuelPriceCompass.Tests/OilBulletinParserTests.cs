using ClosedXML.Excel;
using FuelPriceCompass.Api.Ingestion;

namespace FuelPriceCompass.Tests;

// Locks down the two assumptions the parser makes about the upstream XLSX layout: the country
// block is 8 columns wide with a fixed offset, and the block header shares its row with the first
// data row. A silent change there would shift or lose prices without any error.
public class OilBulletinParserTests
{
    // Builds a minimal workbook that mirrors the real layout: a title row, unit row, and a header
    // row that already contains the first week (2026-12-07) plus a second week below it.
    private static MemoryStream BuildPriceWorkbook()
    {
        var wb = new XLWorkbook();
        var ws = wb.AddWorksheet(OilBulletinParser.PricesWithTaxesSheet);

        ws.Cell(1, 1).Value = "Consumer prices of petroleum products inclusive of duties and taxes";
        ws.Cell(2, 3).Value = "Euro-super 95";
        ws.Cell(3, 1).Value = "Date";
        ws.Cell(3, 3).Value = "1000 l";

        // Row 4 is both the header row for country blocks and the first data row.
        // The EU block sits at column C so that the parser has to search for the EE block.
        ws.Cell(4, 1).Value = new DateTime(2026, 12, 7);
        ws.Cell(4, 3).Value = "EU_";
        ws.Cell(4, 4).Value = 1;
        ws.Cell(4, 5).Value = 1750;
        ws.Cell(4, 6).Value = 1900;

        ws.Cell(4, 9).Value = "EE_";
        ws.Cell(4, 10).Value = 1;
        ws.Cell(4, 11).Value = 1682;
        ws.Cell(4, 12).Value = 1955;
        ws.Cell(4, 13).Value = 1511;
        ws.Cell(4, 16).Value = 1042;

        // Second data week. The country block columns stay in place; the CTR cell is only on the first row.
        ws.Cell(5, 1).Value = new DateTime(2026, 11, 30);
        ws.Cell(5, 11).Value = 1645;
        ws.Cell(5, 12).Value = 1946;
        ws.Cell(5, 13).Value = 1594;
        ws.Cell(5, 16).Value = 1042;

        var stream = new MemoryStream();
        wb.SaveAs(stream);
        stream.Position = 0;
        return stream;
    }

    [Fact]
    public void ParsePrices_reads_estonian_block_including_the_first_data_row()
    {
        using var stream = BuildPriceWorkbook();

        var prices = OilBulletinParser.ParsePrices(stream, "EE");

        Assert.Equal(2, prices.Count);
        Assert.Equal(new DateOnly(2026, 11, 30), prices[0].Week);
        Assert.Equal(1.645m, prices[0].Euro95);
        Assert.Equal(new DateOnly(2026, 12, 7), prices[1].Week);
        // Values are stored per 1000 l upstream and must come out as €/litre.
        Assert.Equal(1.682m, prices[1].Euro95);
        Assert.Equal(1.955m, prices[1].Diesel);
        Assert.Equal(1.511m, prices[1].HeatingOil);
        Assert.Equal(1.042m, prices[1].Lpg);
    }

    [Fact]
    public void ParseRateHistory_attributes_rows_without_country_cell_to_previous_country()
    {
        var wb = new XLWorkbook();
        var ws = wb.AddWorksheet(OilBulletinParser.VatSheet);
        ws.Cell(2, 1).Value = "CTR";
        ws.Cell(3, 2).Value = "Since:";
        ws.Cell(4, 2).Value = "";
        ws.Cell(5, 1).Value = "AT_";
        ws.Cell(5, 2).Value = new DateTime(2024, 1, 1);
        ws.Cell(5, 3).Value = 20;
        ws.Cell(6, 1).Value = "EE_";
        ws.Cell(6, 2).Value = new DateTime(2024, 1, 1);
        ws.Cell(6, 3).Value = 22;
        // The follow-up row has no country label, exactly like a merged cell in the real file.
        ws.Cell(7, 1).Value = "";
        ws.Cell(7, 2).Value = new DateTime(2025, 7, 1);
        ws.Cell(7, 3).Value = 24;

        var stream = new MemoryStream();
        wb.SaveAs(stream);
        stream.Position = 0;

        var changes = OilBulletinParser.ParseRateHistory(stream, OilBulletinParser.VatSheet, "EE");

        Assert.Equal(2, changes.Count);
        Assert.Equal(new DateOnly(2024, 1, 1), changes[0].Since);
        Assert.Equal(22m, changes[0].Euro95);
        Assert.Equal(new DateOnly(2025, 7, 1), changes[1].Since);
        Assert.Equal(24m, changes[1].Euro95);
    }
}
