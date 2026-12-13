using FuelPriceCompass.Api.Data;
using FuelPriceCompass.Api.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace FuelPriceCompass.Tests;

// The three expensive answers (price forecast, demand forecast, Gemini) share this cache, so its rules are
// tested once here: one build per key at a time, a new successful ingest invalidates, a rejected value is
// not kept.
public sealed class StampedCacheTests
{
    private static async Task<(AppDbContext Db, StampedCache Cache, SqliteConnection Connection)> CreateAsync()
    {
        var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        return (db, new StampedCache(db, new MemoryCache(new MemoryCacheOptions())), connection);
    }

    [Fact]
    public async Task Concurrent_requests_for_one_key_build_once()
    {
        var (db, cache, connection) = await CreateAsync();
        await using var _ = connection;
        await using var __ = db;
        var builds = 0;
        var gate = new TaskCompletionSource();

        async Task<string> Build()
        {
            Interlocked.Increment(ref builds);
            await gate.Task;
            return "answer";
        }

        var first = cache.GetOrCreateAsync("k-concurrent", TimeSpan.FromMinutes(1), Build);
        var second = cache.GetOrCreateAsync("k-concurrent", TimeSpan.FromMinutes(1), Build);
        await Task.Delay(50);
        gate.SetResult();

        Assert.Same(await first, await second);
        Assert.Equal(1, builds);
    }

    [Fact]
    public async Task A_new_successful_ingest_invalidates_the_answer()
    {
        var (db, cache, connection) = await CreateAsync();
        await using var _ = connection;
        await using var __ = db;

        var first = await cache.GetOrCreateAsync("k-stamp", TimeSpan.FromMinutes(1), () => Task.FromResult(new object()));
        var again = await cache.GetOrCreateAsync("k-stamp", TimeSpan.FromMinutes(1), () => Task.FromResult(new object()));
        Assert.Same(first, again);

        db.IngestRuns.Add(new IngestRun { Source = "test", StartedAt = DateTimeOffset.UtcNow, Success = true });
        await db.SaveChangesAsync();

        var afterIngest = await cache.GetOrCreateAsync("k-stamp", TimeSpan.FromMinutes(1), () => Task.FromResult(new object()));
        Assert.NotSame(first, afterIngest);
    }

    [Fact]
    public async Task A_value_rejected_by_cacheWhen_is_built_again_next_time()
    {
        var (db, cache, connection) = await CreateAsync();
        await using var _ = connection;
        await using var __ = db;
        var builds = 0;

        Task<string> Build() => Task.FromResult($"failed {Interlocked.Increment(ref builds)}");

        await cache.GetOrCreateAsync("k-reject", TimeSpan.FromMinutes(1), Build, cacheWhen: _ => false);
        await cache.GetOrCreateAsync("k-reject", TimeSpan.FromMinutes(1), Build, cacheWhen: _ => false);

        Assert.Equal(2, builds);
    }

    [Fact]
    public async Task A_failed_build_does_not_poison_the_key()
    {
        var (db, cache, connection) = await CreateAsync();
        await using var _ = connection;
        await using var __ = db;

        await Assert.ThrowsAsync<InvalidOperationException>(() => cache.GetOrCreateAsync<string>(
            "k-fail", TimeSpan.FromMinutes(1), () => throw new InvalidOperationException()));

        Assert.Equal("ok", await cache.GetOrCreateAsync("k-fail", TimeSpan.FromMinutes(1), () => Task.FromResult("ok")));
    }
}
