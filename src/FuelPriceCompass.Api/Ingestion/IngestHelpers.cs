using Microsoft.EntityFrameworkCore;

namespace FuelPriceCompass.Api.Ingestion;

// What every source needs when it writes rows or reads a file.
public static class IngestHelpers
{
    // The only place that decides "already stored": a row is inserted when its key is not in `known`, and the
    // key is added at once, so a repeated row inside one batch is skipped like a row from an earlier run.
    // Together with the unique indexes this keeps every ingest idempotent. Returns the number inserted.
    public static int AddMissing<TRow, TKey, TEntity>(
        IEnumerable<TRow> rows, HashSet<TKey> known, Func<TRow, TKey> key, Func<TRow, TEntity> create,
        DbSet<TEntity> set)
        where TEntity : class
    {
        var added = 0;
        foreach (var row in rows)
        {
            if (!known.Add(key(row)))
            {
                continue;
            }

            set.Add(create(row));
            added++;
        }

        return added;
    }

    // Downloads (or reuses the cached copy of) a text source and returns its content.
    public static async Task<string> ReadTextAsync(
        this SourceDownloader downloader, string url, string fileName, CancellationToken ct)
    {
        await using var stream = await downloader.GetAsync(url, fileName, ct);
        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync(ct);
    }
}
