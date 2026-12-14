using FuelPriceCompass.Api.Data;
using FuelPriceCompass.Api.Services;
using FuelPriceCompass.Shared;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FuelPriceCompass.Tests;

// Verifies the accounting identity behind the decomposition
// (retail = product + excise + VAT + spread) and the rate selection, which is the part that
// silently goes wrong when a new excise or VAT row is added.
public sealed class DecompositionServiceTests
{
    // Creates an isolated in-memory SQLite database. SQLite is used instead of the InMemory
    // provider because the queries rely on real relational behaviour (DateOnly ordering, projections).
    private static async Task<AppDbContext> CreateDbAsync(params object[] entities)
    {
        var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();

        foreach (var entity in entities)
        {
            db.Add(entity);
        }

        await db.SaveChangesAsync();
        return db;
    }

    [Fact]
    public async Task Splits_pump_price_into_crude_excise_vat_and_spread()
    {
        await using var db = await CreateDbAsync(
            new CrudePrice { Date = new DateOnly(2026, 12, 1), UsdPerBarrel = 80m },
            new FxRate { Date = new DateOnly(2026, 12, 1), UsdPerEur = 1.10m },
            new ExciseRate { Product = FuelProduct.Diesel, ValidFrom = new DateOnly(2026, 1, 1), EurPerLitre = 0.50m },
            new VatRate { ValidFrom = new DateOnly(2026, 1, 1), Percent = 20m },
            new RetailPrice
            {
                Week = new DateOnly(2026, 12, 7),
                Product = FuelProduct.Diesel,
                EurPerLitre = 2.00m,
                WithTaxes = true,
            });

        var service = new DecompositionService(db);

        var result = await service.GetAsync(FuelProduct.Diesel, null, CancellationToken.None);

        var point = Assert.Single(result.Points);
        Assert.Equal(2.00m, point.Retail);
        // 80 USD/bbl / 158.987 l / 1.10 USD per EUR.
        Assert.Equal(0.4574m, point.ProductCost, precision: 3);
        Assert.Equal(0.50m, point.Excise);
        Assert.Equal(0.3333m, point.Vat, precision: 3);
        Assert.Equal(0.7092m, point.ImpliedSpread, precision: 3);
        // The components must add up to the pump price - this is the contract the UI relies on.
        Assert.Equal(point.Retail, point.ProductCost + point.Excise + point.Vat + point.ImpliedSpread, precision: 3);
    }

    [Fact]
    public async Task Pages_the_series_newest_first_for_the_timeline()
    {
        await using var db = await CreateDbAsync(
            new CrudePrice { Date = new DateOnly(2026, 11, 20), UsdPerBarrel = 80m },
            new FxRate { Date = new DateOnly(2026, 11, 20), UsdPerEur = 1.10m },
            new ExciseRate { Product = FuelProduct.Diesel, ValidFrom = new DateOnly(2026, 1, 1), EurPerLitre = 0.50m },
            new VatRate { ValidFrom = new DateOnly(2026, 1, 1), Percent = 20m },
            new RetailPrice { Week = new DateOnly(2026, 11, 23), Product = FuelProduct.Diesel, EurPerLitre = 2.00m, WithTaxes = true },
            new RetailPrice { Week = new DateOnly(2026, 11, 30), Product = FuelProduct.Diesel, EurPerLitre = 2.01m, WithTaxes = true },
            new RetailPrice { Week = new DateOnly(2026, 12, 7), Product = FuelProduct.Diesel, EurPerLitre = 2.02m, WithTaxes = true });

        var service = new DecompositionService(db);

        var firstPage = await service.GetAsync(
            FuelProduct.Diesel, null, CancellationToken.None, take: 2, offset: 0, newestFirst: true);
        Assert.Equal(
            [new DateOnly(2026, 12, 7), new DateOnly(2026, 11, 30)],
            firstPage.Points.Select(x => x.Week));

        // The last page is allowed to be shorter than `take` - that is how the UI knows it is done.
        var lastPage = await service.GetAsync(
            FuelProduct.Diesel, null, CancellationToken.None, take: 2, offset: 2, newestFirst: true);
        Assert.Equal([new DateOnly(2026, 11, 23)], lastPage.Points.Select(x => x.Week));

        var beyond = await service.GetAsync(
            FuelProduct.Diesel, null, CancellationToken.None, take: 2, offset: 4, newestFirst: true);
        Assert.Empty(beyond.Points);
    }

    [Fact]
    public async Task Prefers_the_refined_product_quote_over_crude_oil()
    {
        await using var db = await CreateDbAsync(
            new CrudePrice { Date = new DateOnly(2026, 12, 1), UsdPerBarrel = 80m },
            new ProductPrice { Date = new DateOnly(2026, 12, 1), Product = FuelProduct.Diesel, UsdPerGallon = 3.20m },
            new FxRate { Date = new DateOnly(2026, 12, 1), UsdPerEur = 1.10m },
            new ExciseRate { Product = FuelProduct.Diesel, ValidFrom = new DateOnly(2026, 1, 1), EurPerLitre = 0.50m },
            new VatRate { ValidFrom = new DateOnly(2026, 1, 1), Percent = 20m },
            new RetailPrice
            {
                Week = new DateOnly(2026, 12, 7),
                Product = FuelProduct.Diesel,
                EurPerLitre = 2.00m,
                WithTaxes = true,
            });

        var point = Assert.Single((await new DecompositionService(db)
            .GetAsync(FuelProduct.Diesel, null, CancellationToken.None)).Points);

        // 3.20 USD/gal / 3.785411784 l/gal / 1.10 USD per EUR, not the 0.4574 €/l crude would give.
        Assert.Equal(Math.Round(3.20m / 3.785411784m / 1.10m, 4), point.ProductCost);
        Assert.Equal(point.Retail, point.ProductCost + point.Excise + point.Vat + point.ImpliedSpread, precision: 3);
    }

    [Fact]
    public async Task Uses_the_rate_that_is_valid_at_the_price_week()
    {
        // Two excise rows and a VAT change after the 2020 rate: the newest applicable rows must win.
        await using var db = await CreateDbAsync(
            new CrudePrice { Date = new DateOnly(2026, 12, 1), UsdPerBarrel = 80m },
            new FxRate { Date = new DateOnly(2026, 12, 1), UsdPerEur = 1.10m },
            new ExciseRate { Product = FuelProduct.Diesel, ValidFrom = new DateOnly(2020, 5, 1), EurPerLitre = 0.372m },
            new ExciseRate { Product = FuelProduct.Diesel, ValidFrom = new DateOnly(2025, 5, 1), EurPerLitre = 0.428m },
            new VatRate { ValidFrom = new DateOnly(2025, 7, 1), Percent = 24m },
            new RetailPrice
            {
                Week = new DateOnly(2026, 12, 7),
                Product = FuelProduct.Diesel,
                EurPerLitre = 1.955m,
                WithTaxes = true,
            });

        var result = await new DecompositionService(db)
            .GetAsync(FuelProduct.Diesel, null, CancellationToken.None);

        var point = Assert.Single(result.Points);
        Assert.Equal(0.428m, point.Excise);
        Assert.Equal(Math.Round(1.955m - 1.955m / 1.24m, 4), point.Vat);
    }
}
