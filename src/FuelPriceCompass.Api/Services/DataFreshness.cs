namespace FuelPriceCompass.Api.Services;

// Decides which stored series have stopped updating. A source can keep "succeeding" while its file
// stops changing (a moved or re-versioned URL that still answers), so the health check looks at the
// dates in the data itself, not only at the ingest log.
public static class DataFreshness
{
    // name: the series as the health response labels it.
    // asOf: the newest date stored for it, null when the table is empty.
    // maxAgeDays: how many days behind "today" the newest date may be before the series is stale.
    public sealed record Series(string Name, DateOnly? AsOf, int MaxAgeDays);

    public static IReadOnlyList<string> Stale(DateOnly today, IEnumerable<Series> series) =>
        series
            .Where(s => s.AsOf is not { } asOf || today.DayNumber - asOf.DayNumber > s.MaxAgeDays)
            .Select(s => s.Name)
            .ToList();
}
