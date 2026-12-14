using FuelPriceCompass.Api.Ingestion;
using FuelPriceCompass.Shared;

namespace FuelPriceCompass.Tests;

public sealed class ElectricityTests
{
    private static readonly TimeZoneInfo Tallinn = TimeZoneInfo.FindSystemTimeZoneById("Europe/Tallinn");

    // Two 15-minute intervals in the Elering layout: Unix seconds (UTC) and EUR/MWh without VAT.
    private const string Sample =
        """{"success":true,"data":{"ee":[{"timestamp":1796083200,"price":96.68},{"timestamp":1796084100,"price":84.05}]}}""";

    [Fact]
    public void Parse_reads_utc_start_and_price_per_interval()
    {
        var intervals = EleringPriceParser.Parse(Sample);

        Assert.Equal(2, intervals.Count);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1796083200), intervals[0].Start);
        Assert.Equal(TimeSpan.Zero, intervals[0].Start.Offset);
        Assert.Equal(84.05m, intervals[1].EurPerMwh);
    }

    [Fact]
    public void Parse_rejects_an_unsuccessful_response()
    {
        Assert.Throws<FormatException>(() =>
            EleringPriceParser.Parse("""{"success":false,"data":{}}"""));
    }

    [Fact]
    public void Parse_rejects_a_response_without_the_estonian_series()
    {
        Assert.Throws<FormatException>(() =>
            EleringPriceParser.Parse("""{"success":true,"data":{"fi":[]}}"""));
    }

    [Fact]
    public void Monthly_converts_eur_per_mwh_to_cents_per_kwh()
    {
        // 150 EUR/MWh = 15 c/kWh.
        var intervals = new[]
        {
            new ElectricityInterval(new DateTimeOffset(2026, 11, 10, 12, 0, 0, TimeSpan.Zero), 100m),
            new ElectricityInterval(new DateTimeOffset(2026, 11, 10, 12, 15, 0, TimeSpan.Zero), 200m),
        };

        var months = ElectricityAggregator.Monthly(intervals, Tallinn);

        var month = Assert.Single(months);
        Assert.Equal(new DateOnly(2026, 11, 1), month.Month);
        Assert.Equal(15m, month.AverageCentsPerKwh);
        Assert.Equal(2, month.Intervals);
    }

    [Fact]
    public void Monthly_starts_months_at_local_midnight_not_utc()
    {
        // 21:45 UTC on 31 Oct is 23:45 in Tallinn (still October); 22:00 UTC is 00:00 on 1 Nov.
        var intervals = new[]
        {
            new ElectricityInterval(new DateTimeOffset(2026, 10, 31, 21, 45, 0, TimeSpan.Zero), 10m),
            new ElectricityInterval(new DateTimeOffset(2026, 10, 31, 22, 0, 0, TimeSpan.Zero), 20m),
        };

        var months = ElectricityAggregator.Monthly(intervals, Tallinn);

        Assert.Equal(2, months.Count);
        Assert.Equal(new DateOnly(2026, 10, 1), months[0].Month);
        Assert.Equal(new DateOnly(2026, 11, 1), months[1].Month);
        Assert.Equal(1m, months[0].AverageCentsPerKwh);
        Assert.Equal(2m, months[1].AverageCentsPerKwh);
    }
}
