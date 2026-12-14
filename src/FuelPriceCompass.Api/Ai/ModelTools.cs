using System.Text.Json;
using System.Text.Json.Nodes;
using FuelPriceCompass.Api.Data;
using FuelPriceCompass.Api.Services;
using FuelPriceCompass.Shared;
using Microsoft.EntityFrameworkCore;

namespace FuelPriceCompass.Api.Ai;

// The functions Gemini may call to look things up in the application's data. This is the "search": the model
// asks for a series (prices, cost breakdown, sales, counties, forecasts, electricity, data freshness) and gets
// the same numbers the pages show. It never gets SQL access, and only these read-only functions exist.
//
// What is deliberately NOT reachable: the feedback table (it holds free-text comments), ingest run messages and
// anything else that is not public market data or a model result. Every result is capped in size.
public sealed class ModelTools(
    DecompositionService decomposition, SalesService sales, ElectricityService electricity,
    ForecastService forecast, DemandForecastService demand, AppDbContext db)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private const string ProductHelp = "One of Euro95, Diesel, HeatingOil, Lpg (Euro98 has no pump price).";

    // One entry per function: what Gemini is told (name, description, parameters) and the code that runs it.
    // They live in one list so that a function cannot be declared without a handler, or the other way round.
    // The handler takes the ModelTools instance because the list is static (the declarations are needed without
    // a database) while the services are injected.
    private sealed record Tool(
        string Name, string Description, (string Name, string Type, string Description)[] Parameters,
        string[] Required, Func<ModelTools, JsonObject?, CancellationToken, Task<JsonNode>> Run);

    private static readonly Tool[] Registry =
    [
        new("get_price_history",
            "Weekly Estonian pump price (EUR/l, with taxes) split into product cost, excise, VAT and the implied "
            + "spread (logistics, retail costs and profit), newest weeks last.",
            [("product", "string", ProductHelp), ("weeks", "integer", "How many recent weeks, 1-156. Default 26.")],
            ["product"], (t, args, ct) => t.PriceHistoryAsync(args, ct)),
        new("get_price_forecast",
            "Weekly price forecast with an 80% interval, the walk-forward backtest quality (MAPE, MAE, windows won) "
            + "and the current price signal (drop likely or not).",
            [("product", "string", ProductHelp)],
            ["product"], (t, args, ct) => t.PriceForecastAsync(args, ct)),
        new("get_sales",
            "Monthly national filling-station sales in litres (Euro95, Euro98, Diesel) with the average pump price, "
            + "plus the last-12-months summary and its change against the 12 months before.",
            [("months", "integer", "How many recent months, 1-60. Default 24.")],
            [], (t, args, ct) => t.SalesAsync(args, ct)),
        new("get_county_sales",
            "Fuel sales by county for the last 12 months (litres) and the change against the 12 months before.",
            [], [], (t, _, ct) => t.CountySalesAsync(ct)),
        new("get_demand_forecast",
            "Monthly national sales forecast in litres with an 80% band and the model quality.",
            [("product", "string", "Euro95 or Diesel.")],
            ["product"], (t, args, ct) => t.DemandForecastAsync(args, ct)),
        new("get_electricity",
            "Monthly average Estonian electricity spot price (Nord Pool EE, cents per kWh without VAT).",
            [("months", "integer", "How many recent months, 1-24. Default 12.")],
            [], (t, args, ct) => t.ElectricityAsync(args, ct)),
        new("get_data_status",
            "The newest date stored for each data series, to say how fresh the data is.",
            [], [], (t, _, ct) => t.DataStatusAsync(ct)),
    ];

    // The function declarations sent to Gemini. Built fresh on each call, because a JSON node can have one parent.
    public static JsonArray Declarations() =>
        new(Registry.Select(x => (JsonNode)Declare(x.Name, x.Description, Props(x.Parameters), x.Required)).ToArray());

    // Runs one function. Anything unexpected becomes an {"error": ...} result for the model, never an exception.
    public async Task<JsonNode> ExecuteAsync(string name, JsonObject? args, CancellationToken ct)
    {
        var tool = Registry.FirstOrDefault(x => x.Name == name);
        if (tool is null)
        {
            return Error("Unknown function.");
        }

        try
        {
            return await tool.Run(this, args, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Error("The data could not be read.");
        }
    }

    private async Task<JsonNode> PriceHistoryAsync(JsonObject? args, CancellationToken ct)
    {
        if (!TryProduct(args, out var product))
        {
            return Error($"Unknown product. {ProductHelp}");
        }

        var weeks = Clamp(args, "weeks", 26, 1, 156);
        var from = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-7 * (weeks + 2)));
        var result = await decomposition.GetAsync(product, from, ct);
        return ToNode(new
        {
            result.Product,
            unit = "EUR/l",
            points = result.Points.TakeLast(weeks),
        });
    }

    private async Task<JsonNode> PriceForecastAsync(JsonObject? args, CancellationToken ct)
    {
        if (!TryProduct(args, out var product))
        {
            return Error($"Unknown product. {ProductHelp}");
        }

        var price = await forecast.GetAsync(product, 4, ct);
        var signal = await forecast.RecommendAsync(product, 50, ct);
        return ToNode(new
        {
            price.Product,
            modelServed = price.ModelCode,
            price.Metrics,
            price.Points,
            signal = new
            {
                signal.Action,
                signal.CurrentPrice,
                signal.ExpectedPriceInTwoWeeks,
                signal.RationaleCode,
            },
        });
    }

    private async Task<JsonNode> SalesAsync(JsonObject? args, CancellationToken ct)
    {
        var months = Clamp(args, "months", 24, 1, 60);
        var result = await sales.GetAsync(months, ct);
        return ToNode(new { unit = "litres", result.Months, result.Summary });
    }

    private async Task<JsonNode> CountySalesAsync(CancellationToken ct) =>
        ToNode(new { unit = "litres, last 12 months", (await sales.GetAsync(12, ct)).Counties });

    private async Task<JsonNode> DemandForecastAsync(JsonObject? args, CancellationToken ct)
    {
        if (!TryProduct(args, out var product) || !DemandForecastService.Products.Contains(product))
        {
            return Error("The demand forecast exists for Euro95 and Diesel only.");
        }

        return ToNode(await demand.GetAsync(product, 6, ct));
    }

    private async Task<JsonNode> ElectricityAsync(JsonObject? args, CancellationToken ct)
    {
        var months = Clamp(args, "months", 12, 1, 24);
        var result = await electricity.GetAsync(Math.Max(months, 1), ct);
        return ToNode(new { unit = "cents per kWh, no VAT", months = result.Months.TakeLast(months) });
    }

    private async Task<JsonNode> DataStatusAsync(CancellationToken ct) => ToNode(new
    {
        retailPricesUntil = await db.RetailPrices.Where(x => x.WithTaxes).MaxAsync(x => (DateOnly?)x.Week, ct),
        crudeOilUntil = await db.CrudePrices.MaxAsync(x => (DateOnly?)x.Date, ct),
        productPricesUntil = await db.ProductPrices.MaxAsync(x => (DateOnly?)x.Date, ct),
        fxRatesUntil = await db.FxRates.MaxAsync(x => (DateOnly?)x.Date, ct),
        salesUntil = await db.FuelSales.MaxAsync(x => (DateOnly?)x.Month, ct),
        // SQLite cannot take Max of an instant, and the newest row has the highest Id.
        electricityUntil = await db.ElectricityPrices
            .OrderByDescending(x => x.Id).Select(x => (DateTimeOffset?)x.Start).FirstOrDefaultAsync(ct),
    });

    private static bool TryProduct(JsonObject? args, out FuelProduct product)
    {
        product = default;
        var text = args?["product"]?.GetValue<string>();
        return text is not null
            && Enum.TryParse(text, ignoreCase: true, out product)
            && FuelProducts.IsOffered(product);
    }

    private static int Clamp(JsonObject? args, string name, int fallback, int min, int max)
    {
        var value = args?[name] is JsonValue v && v.TryGetValue<int>(out var number) ? number : fallback;
        return Math.Clamp(value, min, max);
    }

    private static JsonNode ToNode(object value) => JsonSerializer.SerializeToNode(value, Json)!;

    private static JsonObject Error(string message) => new JsonObject { ["error"] = message };

    private static JsonObject Declare(string name, string description, JsonObject parameters, params string[] required)
    {
        if (required.Length > 0)
        {
            parameters["required"] = new JsonArray(required.Select(x => (JsonNode)x).ToArray());
        }

        return new JsonObject { ["name"] = name, ["description"] = description, ["parameters"] = parameters };
    }

    private static JsonObject Props(params (string Name, string Type, string Description)[] properties)
    {
        var props = new JsonObject();
        foreach (var (name, type, description) in properties)
        {
            props[name] = new JsonObject { ["type"] = type, ["description"] = description };
        }

        return new JsonObject { ["type"] = "object", ["properties"] = props };
    }
}
