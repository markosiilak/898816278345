namespace FuelPriceCompass.Api.Ingestion;

// Endpoints and paths of the upstream data sources, bound from the "Sources" configuration section.
// Keeping them in configuration means the source can be swapped (or pointed to a mirror) without
// recompiling.
public sealed class SourceOptions
{
    // Weekly Oil Bulletin workbook (XLSX) with prices, VAT, excise and consumption.
    public string OilBulletinUrl { get; set; } = "";

    // Daily Brent spot price CSV ("Date,Price").
    public string BrentUrl { get; set; } = "";

    // Yahoo Finance chart endpoint; "{0}" is replaced with the symbol. Returns JSON and needs no
    // key, which is why it replaced the static workbook for the refined product layer.
    public string ProductPriceUrlTemplate { get; set; } = "";

    // Refined product benchmarks per product, e.g. Euro95 -> "RB=F" (RBOB gasoline) and
    // Diesel -> "HO=F" (NYMEX heating oil, the distillate benchmark). Products without an entry
    // keep using crude oil as their cost.
    public Dictionary<string, string> ProductPriceSymbols { get; set; } = [];

    // ECB data portal CSV export of the daily EUR/USD reference rate.
    public string EurUsdUrl { get; set; } = "";

    // Eurostat JSON-stat2 URL pre-filtered to one demand series.
    public string EurostatDemandUrl { get; set; } = "";

    // Tax and Customs Board workbook with monthly filling station sales in litres.
    public string EmtaSalesUrl { get; set; } = "";

    // Elering NPS price API; the query takes start and end (UTC) and returns the Estonian series.
    public string EleringPriceUrl { get; set; } = "";

    // First month of electricity prices to load on the first run, e.g. "2025-08-01". Later runs
    // start from the newest stored interval.
    public string ElectricityFrom { get; set; } = "2025-08-01";

    // Country whose rows are ingested from the Oil Bulletin, e.g. "EE".
    public string CountryCode { get; set; } = "EE";

    // Directory for the downloaded originals. Outside Data/ to avoid clashing with
    // the namespace folder on case-insensitive file systems (macOS, Windows).
    public string RawDataPath { get; set; } = "App_Data/raw";

    // When true, an already downloaded file is reused instead of hitting the network. Useful for
    // offline development and for reproducing a bug against the exact file that caused it.
    public bool UseCachedFiles { get; set; }
}
