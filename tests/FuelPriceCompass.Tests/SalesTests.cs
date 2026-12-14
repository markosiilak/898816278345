using ClosedXML.Excel;
using FuelPriceCompass.Api.Data;
using FuelPriceCompass.Api.Ingestion;
using FuelPriceCompass.Api.Services;
using FuelPriceCompass.Shared;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FuelPriceCompass.Tests;

public sealed class SalesTests
{
    // Mirrors the EMTA layout: a group heading above the header row, the year stated once, numbers
    // stored as text and a trailing month without figures.
    private static MemoryStream Workbook()
    {
        using var book = new XLWorkbook();

        var national = book.AddWorksheet(EmtaSalesParser.NationalSheet);
        national.Cell("C1").Value = "Müük tanklatest";
        string[] headers =
        [
            "Aasta", "Kuu",
            "Bensiini oktaaniarvuga < 98 jaemüük (liitrites)",
            "Bensiini oktaaniarvuga ≥ 98 jaemüük (liitrites)",
            "Diislikütuse jaemüük (liitrites)",
            "Eriotstarbelise diislikütuse jaemüük (liitrites)",
        ];
        for (var i = 0; i < headers.Length; i++)
        {
            national.Cell(2, i + 1).Value = headers[i];
        }

        national.Cell("A3").Value = "2025";
        national.Cell("B3").Value = "12";
        national.Cell("C3").Value = "100.5";
        national.Cell("D3").Value = "50";
        national.Cell("E3").Value = 300;
        national.Cell("F3").Value = 7;
        national.Cell("A4").Value = "2026";
        national.Cell("B4").Value = "1";
        national.Cell("C4").Value = 110;
        national.Cell("B5").Value = "2";

        foreach (var name in new[] { EmtaSalesParser.PetrolCountySheet, EmtaSalesParser.DieselCountySheet })
        {
            var sheet = book.AddWorksheet(name);
            sheet.Cell("A2").Value = "Aasta";
            sheet.Cell("B2").Value = "Kuu";
            sheet.Cell("C2").Value = "Harjumaa";
            sheet.Cell("A3").Value = 2026;
            sheet.Cell("B3").Value = 1;
            sheet.Cell("C3").Value = "42";
        }

        var stream = new MemoryStream();
        book.SaveAs(stream);
        stream.Position = 0;
        return stream;
    }

    [Fact]
    public void Parses_monthly_station_sales_without_the_special_diesel()
    {
        var sales = EmtaSalesParser.ParseNational(Workbook());

        Assert.Equal(
            [
                new NationalSale(new DateOnly(2025, 12, 1), FuelProduct.Euro95, 100.5m),
                new NationalSale(new DateOnly(2025, 12, 1), FuelProduct.Euro98, 50m),
                new NationalSale(new DateOnly(2025, 12, 1), FuelProduct.Diesel, 300m),
                new NationalSale(new DateOnly(2026, 1, 1), FuelProduct.Euro95, 110m),
            ],
            sales);
    }

    [Fact]
    public void Parses_county_sales_for_both_fuels()
    {
        var sales = EmtaSalesParser.ParseCounties(Workbook());

        Assert.Equal(
            [
                new CountyFuelSale(new DateOnly(2026, 1, 1), "petrol", "Harjumaa", 42m),
                new CountyFuelSale(new DateOnly(2026, 1, 1), "diesel", "Harjumaa", 42m),
            ],
            sales);
    }

    private static AppDbContext OpenDb()
    {
        var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        db.Database.EnsureCreated();
        return db;
    }

    [Fact]
    public async Task Compares_the_last_twelve_months_with_the_twelve_before()
    {
        await using var db = OpenDb();
        for (var i = 0; i < 24; i++)
        {
            var month = new DateOnly(2025, 1, 1).AddMonths(i);
            db.Add(new FuelSale { Month = month, Product = FuelProduct.Euro95, Litres = 90 });
            db.Add(new FuelSale { Month = month, Product = FuelProduct.Euro98, Litres = 10 });
            db.Add(new FuelSale { Month = month, Product = FuelProduct.Diesel, Litres = i < 12 ? 200 : 220 });
        }
        await db.SaveChangesAsync();

        var result = await new SalesService(db).GetAsync(36, CancellationToken.None);

        Assert.Equal(24, result.Months.Count);
        Assert.Equal(1200m, result.Summary!.PetrolLitres);
        Assert.Equal(0m, result.Summary.PetrolChangePct);
        Assert.Equal(10m, result.Summary.DieselChangePct);
        Assert.Equal(10m, result.Summary.Share98Pct);
    }

    [Fact]
    public async Task Reports_no_change_when_the_earlier_year_is_incomplete()
    {
        await using var db = OpenDb();
        db.Add(new FuelSale { Month = new DateOnly(2026, 1, 1), Product = FuelProduct.Diesel, Litres = 5 });
        await db.SaveChangesAsync();

        var result = await new SalesService(db).GetAsync(36, CancellationToken.None);

        Assert.Null(result.Summary!.DieselChangePct);
    }

    [Fact]
    public async Task Creates_missing_tables_without_touching_existing_data()
    {
        await using var db = OpenDb();
        db.Add(new VatRate { ValidFrom = new DateOnly(2026, 1, 1), Percent = 24 });
        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlRawAsync("DROP TABLE FuelSales");

        db.CreateMissingTables();
        db.CreateMissingTables();

        Assert.Equal(0, await db.FuelSales.CountAsync());
        Assert.Equal(1, await db.VatRates.CountAsync());
    }
}
