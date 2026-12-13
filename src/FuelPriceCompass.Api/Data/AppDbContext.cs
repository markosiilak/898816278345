using Microsoft.EntityFrameworkCore;

namespace FuelPriceCompass.Api.Data;

// EF Core context over a single SQLite file. The schema is created with EnsureCreated
// (no migrations) because the database is a local, derivable cache: it can always be rebuilt
// from the public sources with POST /api/refresh.
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    // Weekly pump prices, one row per product, week and tax variant.
    public DbSet<RetailPrice> RetailPrices => Set<RetailPrice>();

    // Excise duty history per product.
    public DbSet<ExciseRate> ExciseRates => Set<ExciseRate>();

    // VAT rate history.
    public DbSet<VatRate> VatRates => Set<VatRate>();

    // Daily Brent quotes.
    public DbSet<CrudePrice> CrudePrices => Set<CrudePrice>();

    // Daily refined product benchmark quotes.
    public DbSet<ProductPrice> ProductPrices => Set<ProductPrice>();

    // Daily EUR/USD reference rates.
    public DbSet<FxRate> FxRates => Set<FxRate>();

    // Monthly demand signal.
    public DbSet<FuelDemand> FuelDemands => Set<FuelDemand>();

    // Monthly litres sold from filling stations (Tax and Customs Board).
    public DbSet<FuelSale> FuelSales => Set<FuelSale>();

    // The same per county, petrol and diesel.
    public DbSet<CountySale> CountySales => Set<CountySale>();

    // Audit log of ingestion attempts, exposed via GET /api/health.
    public DbSet<IngestRun> IngestRuns => Set<IngestRun>();

    // Readers' answers to the fill-up advice.
    public DbSet<RecommendationFeedback> RecommendationFeedback => Set<RecommendationFeedback>();

    // 15-minute Estonian day-ahead electricity prices (Elering).
    public DbSet<ElectricityPrice> ElectricityPrices => Set<ElectricityPrice>();

    // Declares the unique indexes that make ingestion idempotent and the price precision.
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Every unique index below is what makes ingestion idempotent: a repeated refresh can
        // safely insert the same source rows again and the database rejects duplicates.
        modelBuilder.Entity<RetailPrice>(e =>
        {
            e.HasIndex(x => new { x.Week, x.Product, x.WithTaxes }).IsUnique();
            e.Property(x => x.EurPerLitre).HasPrecision(9, 4);
        });
        modelBuilder.Entity<ExciseRate>(e => e.HasIndex(x => new { x.Product, x.ValidFrom }).IsUnique());
        modelBuilder.Entity<VatRate>(e => e.HasIndex(x => x.ValidFrom).IsUnique());
        modelBuilder.Entity<CrudePrice>(e => e.HasIndex(x => x.Date).IsUnique());
        modelBuilder.Entity<ProductPrice>(e =>
        {
            e.HasIndex(x => new { x.Date, x.Product }).IsUnique();
            e.Property(x => x.UsdPerGallon).HasPrecision(9, 4);
        });
        modelBuilder.Entity<FxRate>(e => e.HasIndex(x => x.Date).IsUnique());
        modelBuilder.Entity<FuelDemand>(e => e.HasIndex(x => new { x.Month, x.Product }).IsUnique());
        modelBuilder.Entity<FuelSale>(e => e.HasIndex(x => new { x.Month, x.Product }).IsUnique());
        modelBuilder.Entity<CountySale>(e => e.HasIndex(x => new { x.Month, x.Fuel, x.County }).IsUnique());
        modelBuilder.Entity<ElectricityPrice>(e =>
        {
            e.HasIndex(x => x.Start).IsUnique();
            e.Property(x => x.EurPerMwh).HasPrecision(9, 2);
        });
    }
}
