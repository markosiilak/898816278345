using FuelPriceCompass.Shared;

namespace FuelPriceCompass.Api.Data;

// Weekly pump price of one product in one country. Prices are stored per litre so that the
// decomposition math never has to deal with the bulletin's "per 1000 litres" convention.
public sealed class RetailPrice
{
    // Primary key.
    public int Id { get; set; }

    // Week the price was observed (the bulletin reports Mondays).
    public DateOnly Week { get; set; }

    // Product this price belongs to.
    public FuelProduct Product { get; set; }

    // Pump price in €/litre; whether taxes are included is given by WithTaxes.
    public decimal EurPerLitre { get; set; }

    // Only the tax-inclusive rows are ingested today; the flag keeps the column open for the
    // bulletin's "Prices wo taxes" sheet.
    public bool WithTaxes { get; set; }
}

// Excise duty level that became valid on ValidFrom; it stays valid until the next
// row for the same product supersedes it. Rates are stored in €/litre.
public sealed class ExciseRate
{
    // Primary key.
    public int Id { get; set; }

    // Product the duty applies to; each product has its own rate history.
    public FuelProduct Product { get; set; }

    // First day the rate applied, as reported in the bulletin's "Since:" column.
    public DateOnly ValidFrom { get; set; }

    // Duty in €/litre (the bulletin reports national currency per 1000 l).
    public decimal EurPerLitre { get; set; }
}

// Standard VAT percentage valid from ValidFrom onwards.
public sealed class VatRate
{
    // Primary key.
    public int Id { get; set; }

    // First day the standard rate applied.
    public DateOnly ValidFrom { get; set; }

    // Percentage, e.g. 24 for Estonia's 24% rate since July 2025.
    public decimal Percent { get; set; }
}

// Daily Brent spot price. Days without a quote (weekends, holidays) simply have no row.
public sealed class CrudePrice
{
    // Primary key.
    public int Id { get; set; }

    // Trading day of the quote.
    public DateOnly Date { get; set; }

    // US dollars per barrel (158.987 litres).
    public decimal UsdPerBarrel { get; set; }
}

// Daily quote of a refined petroleum product benchmark. Unlike the crude price this already
// contains refining, so it is what the decomposition uses as the product cost whenever available.
public sealed class ProductPrice
{
    // Primary key.
    public int Id { get; set; }

    // Trading day of the quote.
    public DateOnly Date { get; set; }

    // Product the benchmark is used as a proxy for.
    public FuelProduct Product { get; set; }

    // US dollars per gallon (NYMEX convention, 1 gallon = 3.785411784 litres).
    public decimal UsdPerGallon { get; set; }
}

// Daily ECB euro reference rate.
public sealed class FxRate
{
    // Primary key.
    public int Id { get; set; }

    // Publication date of the ECB reference rate.
    public DateOnly Date { get; set; }

    // US dollars per euro, i.e. 1 EUR = UsdPerEur USD.
    public decimal UsdPerEur { get; set; }
}

// Monthly demand signal: gross inland deliveries of a product, used as the target of the
// demand model. The month is always the first day of the month.
public sealed class FuelDemand
{
    // Primary key.
    public int Id { get; set; }

    // First day of the month the figure refers to.
    public DateOnly Month { get; set; }

    // Product the delivery figure belongs to.
    public FuelProduct Product { get; set; }

    // Thousand tonnes per month (Eurostat THS_T).
    public decimal ThousandTonnes { get; set; }
}

// Litres sold from filling stations in one month, as reported to the Tax and Customs Board.
public sealed class FuelSale
{
    public int Id { get; set; }

    // First day of the month.
    public DateOnly Month { get; set; }

    public FuelProduct Product { get; set; }

    public decimal Litres { get; set; }
}

// Monthly station sales of one county. The source reports 95 and 98 together.
public sealed class CountySale
{
    public int Id { get; set; }

    public DateOnly Month { get; set; }

    // "petrol" or "diesel".
    public string Fuel { get; set; } = "";

    public string County { get; set; } = "";

    public decimal Litres { get; set; }
}

// Audit trail of one ingestion attempt per source. Failures are recorded, not thrown, so a
// single unavailable upstream does not break the whole refresh.
public sealed class IngestRun
{
    // Primary key.
    public int Id { get; set; }

    // Stable source identifier, e.g. "eu-oil-bulletin".
    public string Source { get; set; } = "";

    // When the attempt started (UTC); the row is written before any work begins.
    public DateTimeOffset StartedAt { get; set; }

    // When the attempt finished, or null if the process died mid-run.
    public DateTimeOffset? FinishedAt { get; set; }

    // Number of rows inserted by this run; 0 on a repeat run because ingestion is idempotent.
    public int Rows { get; set; }

    // Null while the run is still in progress.
    public bool? Success { get; set; }

    // Exception message when Success is false.
    public string? Message { get; set; }
}

// A reader's answer to "was this recommendation useful?". Stores no identity: no IP, no user id.
// Stored only as the product, the advice that was shown and the yes/no answer, plus an optional short
// comment, so the answers can be counted without tracing anyone.
public sealed class RecommendationFeedback
{
    public int Id { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public FuelProduct Product { get; set; }

    // "wait" or "fill-now": the advice the reader saw.
    public string Action { get; set; } = "";

    public bool Helpful { get; set; }

    public string? Comment { get; set; }
}

// One 15-minute day-ahead spot price for Estonia, as published by Elering (Nord Pool data).
public sealed class ElectricityPrice
{
    // Primary key.
    public int Id { get; set; }

    // Start of the 15-minute interval (UTC). Unique, so a repeated ingest adds nothing.
    public DateTimeOffset Start { get; set; }

    // EUR per MWh, exclusive of VAT, as published.
    public decimal EurPerMwh { get; set; }
}

