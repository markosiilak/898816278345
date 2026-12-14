using FuelPriceCompass.Api.Data;
using FuelPriceCompass.Api.Services;
using FuelPriceCompass.Shared;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace FuelPriceCompass.Tests;

// The demand forecast fits models, so the answer is cached per ingest stamp: a repeated request must
// not recompute, and a new successful ingest must.
public sealed class DemandForecastCacheTests
{
    [Fact]
    public async Task Repeated_request_is_served_from_cache_until_a_new_ingest()
    {
        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();

        using var cache = new MemoryCache(new MemoryCacheOptions());
        var service = new DemandForecastService(db, new StampedCache(db, cache));

        var first = await service.GetAsync(FuelProduct.Diesel, 6, CancellationToken.None);
        var second = await service.GetAsync(FuelProduct.Diesel, 6, CancellationToken.None);
        Assert.Same(first, second);

        db.IngestRuns.Add(new IngestRun { Source = "emta-sales", StartedAt = DateTimeOffset.UtcNow, Success = true });
        await db.SaveChangesAsync();

        var third = await service.GetAsync(FuelProduct.Diesel, 6, CancellationToken.None);
        Assert.NotSame(first, third);
    }
}
