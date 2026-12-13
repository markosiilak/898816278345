using FuelPriceCompass.Api.Ingestion;

namespace FuelPriceCompass.Tests;

// The Yahoo Finance response keeps timestamps and closes in two parallel arrays with nulls for
// days without a trade. Getting the zip wrong would shift the whole series by a day or a value,
// which is invisible in the API output but wrong in every chart.
public class YahooChartParserTests
{
    // Trimmed real response: two quotes, the middle day has no close.
    private const string ChartJson = """
        {
          "chart": {
            "result": [
              {
                "meta": { "currency": "USD", "symbol": "RB=F" },
                "timestamp": [1765440000, 1765526400, 1765612800],
                "indicators": { "quote": [{ "close": [2.34, null, 2.41] }] }
              }
            ],
            "error": null
          }
        }
        """;

    [Fact]
    public void Skips_null_closes_and_orders_oldest_first()
    {
        var series = YahooChartParser.ParseDailyCloses(ChartJson);

        Assert.Equal(
            new[] { (new DateOnly(2025, 12, 11), 2.34m), (new DateOnly(2025, 12, 13), 2.41m) },
            series);
    }

    [Fact]
    public void Throws_when_the_symbol_has_no_data()
    {
        const string delisted = """
            {"chart":{"result":null,"error":{"code":"Not Found","description":"No data found, symbol may be delisted"}}}
            """;

        var ex = Assert.Throws<InvalidOperationException>(() => YahooChartParser.ParseDailyCloses(delisted));
        Assert.Contains("Not Found", ex.Message);
    }

    [Fact]
    public void Returns_empty_for_a_response_without_series()
    {
        Assert.Empty(YahooChartParser.ParseDailyCloses("""{"chart":{"result":[],"error":null}}"""));
        Assert.Empty(YahooChartParser.ParseDailyCloses("""{"something":"else"}"""));
    }

    [Fact]
    public void Stops_at_the_shorter_of_the_two_arrays()
    {
        // A close array shorter than the timestamps must not read past its end.
        const string ragged = """
            {"chart":{"result":[{"timestamp":[1765440000,1765526400],"indicators":{"quote":[{"close":[2.34]}]}}]}}
            """;

        var series = YahooChartParser.ParseDailyCloses(ragged);
        Assert.Equal(new[] { (new DateOnly(2025, 12, 11), 2.34m) }, series);
    }
}
