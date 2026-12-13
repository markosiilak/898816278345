using System.Globalization;
using FuelPriceCompass.Api.Data;
using FuelPriceCompass.Shared;
using Microsoft.EntityFrameworkCore;
using static FuelPriceCompass.Api.Ingestion.IngestHelpers;

namespace FuelPriceCompass.Api.Ingestion.Sources;

// EU Weekly Oil Bulletin: weekly pump prices, excise and VAT history from one workbook.
public sealed class OilBulletinSource(AppDbContext db, SourceDownloader downloader, SourceOptions options) : IDataSource
{
    public string Name => "eu-oil-bulletin";

    // Ingests prices, excise and VAT from the same workbook. The stream is copied into memory once
    // because a ClosedXML workbook consumes its stream and the file is parsed three times.
    public async Task<int> IngestAsync(CancellationToken ct)
    {
        await using var stream = await downloader.GetAsync(options.OilBulletinUrl, "oil-bulletin.xlsx", ct);
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, ct);

        buffer.Position = 0;
        var withTaxes = OilBulletinParser.ParsePrices(buffer, options.CountryCode, withTaxes: true);

        buffer.Position = 0;
        var exciseChanges = OilBulletinParser.ParseRateHistory(buffer, OilBulletinParser.ExciseSheet, options.CountryCode);

        buffer.Position = 0;
        var vatChanges = OilBulletinParser.ParseRateHistory(buffer, OilBulletinParser.VatSheet, options.CountryCode);

        var existingPrices = (await db.RetailPrices.Select(x => new { x.Week, x.Product, x.WithTaxes }).ToListAsync(ct))
            .Select(x => (x.Week, x.Product, x.WithTaxes))
            .ToHashSet();
        var added = AddMissing(
            withTaxes.SelectMany(week => MapProducts(week)
                .Where(x => x.Value is not null)
                .Select(x => (week.Week, x.Product, Price: x.Value!.Value))),
            existingPrices,
            x => (x.Week, x.Product, true),
            x => new RetailPrice { Week = x.Week, Product = x.Product, EurPerLitre = x.Price, WithTaxes = true },
            db.RetailPrices);

        var existingExcise = (await db.ExciseRates.Select(x => new { x.Product, x.ValidFrom }).ToListAsync(ct))
            .Select(x => (x.Product, x.ValidFrom))
            .ToHashSet();

        // Pre-euro excise values are in the national currency (EEK, per 1000 l) and would be off by
        // a factor of ~15.6 if divided by 1000 like the euro-era rows. The analysis window starts in
        // 2011, so everything before the euro changeover is dropped instead of guessed.
        var euroAdoption = new DateOnly(2011, 1, 1);

        added += AddMissing(
            exciseChanges.Where(x => x.Since >= euroAdoption).SelectMany(change => MapProducts(change)
                .Where(x => x.Value > 0)
                .Select(x => (x.Product, ValidFrom: change.Since, Rate: x.Value!.Value))),
            existingExcise,
            x => (x.Product, x.ValidFrom),
            x => new ExciseRate
            {
                Product = x.Product,
                ValidFrom = x.ValidFrom,
                EurPerLitre = Math.Round(x.Rate / 1000m, 4),
            },
            db.ExciseRates);

        // Estonia applies one standard VAT rate to all fuel products; the first column is enough.
        var existingVat = (await db.VatRates.Select(x => x.ValidFrom).ToListAsync(ct)).ToHashSet();
        added += AddMissing(
            vatChanges.Where(x => x.Euro95 > 0).Select(x => (x.Since, Percent: x.Euro95!.Value)),
            existingVat,
            x => x.Since,
            x => new VatRate { ValidFrom = x.Since, Percent = x.Percent },
            db.VatRates);

        await db.SaveChangesAsync(ct);
        return added;
    }

    // Flattens a parser row into (product, price) pairs so the insert loop stays product-agnostic.
    // Null entries mean "not reported for this country in this week".
    private static IEnumerable<(FuelProduct Product, decimal? Value)> MapProducts(WeeklyRetailPrices week) =>
    [
        (FuelProduct.Euro95, week.Euro95),
        (FuelProduct.Diesel, week.Diesel),
        (FuelProduct.HeatingOil, week.HeatingOil),
        (FuelProduct.Lpg, week.Lpg),
    ];

    private static IEnumerable<(FuelProduct Product, decimal? Value)> MapProducts(RateChange change) =>
    [
        (FuelProduct.Euro95, change.Euro95),
        (FuelProduct.Diesel, change.Diesel),
        (FuelProduct.HeatingOil, change.HeatingOil),
        (FuelProduct.Lpg, change.Lpg),
    ];
}
