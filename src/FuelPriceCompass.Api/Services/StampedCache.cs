using System.Collections.Concurrent;
using FuelPriceCompass.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace FuelPriceCompass.Api.Services;

// A memory cache for results that are expensive to build (model fits, Gemini answers) and only change when
// new data arrives. Two rules, so that every caller gets them the same way:
//
// 1. The key carries the id of the newest successful ingest (the "stamp"). A refresh therefore invalidates
//    every answer by itself instead of waiting for a timer; the lifetime only bounds memory use.
// 2. One build per key at a time. The forecast panel asks /api/forecast and /api/recommendation at the same
//    moment, and without this both would run the same 53 fits before either writes the cache. The map holds
//    Lazy<Task>, not Task: GetOrAdd may run its factory twice for the same key under contention, which would
//    mean two full builds; Lazy publishes the task only once.
//
// The shared build outlives the request that started it, so the factory must not capture that request's
// cancellation token.
public sealed class StampedCache(AppDbContext db, IMemoryCache cache)
{
    private static readonly ConcurrentDictionary<string, Lazy<Task<object>>> InFlight = new();

    // The id of the newest successful ingest run, 0 for an empty database.
    public async Task<int> StampAsync(CancellationToken ct = default) =>
        await db.IngestRuns.Where(x => x.Success == true).MaxAsync(x => (int?)x.Id, ct) ?? 0;

    // Returns the cached value for key (at the current stamp) or builds it with factory.
    //
    // cacheWhen: decides whether a built value is worth keeping; a failed answer must not be served for hours.
    public async Task<T> GetOrCreateAsync<T>(
        string key, TimeSpan lifetime, Func<Task<T>> factory, Func<T, bool>? cacheWhen = null,
        CancellationToken ct = default)
        where T : class
    {
        var stampedKey = $"{key}:{await StampAsync(ct)}";
        if (cache.TryGetValue(stampedKey, out T? cached) && cached is not null)
        {
            return cached;
        }

        var shared = InFlight.GetOrAdd(stampedKey, _ => new Lazy<Task<object>>(
            () => BuildAsync(stampedKey, lifetime, factory, cacheWhen)));
        return (T)await shared.Value;
    }

    private async Task<object> BuildAsync<T>(
        string stampedKey, TimeSpan lifetime, Func<Task<T>> factory, Func<T, bool>? cacheWhen)
        where T : class
    {
        try
        {
            var value = await factory();
            if (cacheWhen is null || cacheWhen(value))
            {
                cache.Set(stampedKey, value, lifetime);
            }

            return value;
        }
        finally
        {
            InFlight.TryRemove(stampedKey, out _);
        }
    }
}
