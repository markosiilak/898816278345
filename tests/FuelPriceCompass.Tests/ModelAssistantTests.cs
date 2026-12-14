using System.Text.Json.Nodes;
using FuelPriceCompass.Api.Ai;
using FuelPriceCompass.Api.Data;
using FuelPriceCompass.Api.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace FuelPriceCompass.Tests;

// The Gemini client and the lookup functions are the only places where data leaves the server, so the request
// shape, the parsing, the "no key, no call" rule and what the functions can reach are checked here. The call
// to Google itself is not made in tests.
public sealed class ModelAssistantTests
{
    private static JsonArray Question(string text) =>
        [new JsonObject { ["role"] = "user", ["parts"] = new JsonArray(new JsonObject { ["text"] = text }) }];

    [Fact]
    public void Request_body_carries_instruction_question_and_functions()
    {
        var body = GeminiClient.BuildBody("be brief", Question("why naive?"), ModelTools.Declarations());

        Assert.Contains("systemInstruction", body);
        Assert.Contains("be brief", body);
        Assert.Contains("why naive?", body);
        Assert.Contains("functionDeclarations", body);
        Assert.Contains("get_price_history", body);
    }

    [Fact]
    public void Model_turn_is_split_into_text_and_function_calls()
    {
        const string json = """
            {"candidates":[{"content":{"role":"model","parts":[
              {"text":"Vaatan. "},
              {"functionCall":{"name":"get_sales","args":{"months":12}}}]}}]}
            """;

        var content = GeminiClient.ParseCandidateContent(json);
        Assert.NotNull(content);
        var (text, calls) = GeminiClient.ReadContent(content);

        Assert.Equal("Vaatan.", text);
        var call = Assert.Single(calls);
        Assert.Equal("get_sales", call.Name);
        Assert.Equal(12, call.Args!["months"]!.GetValue<int>());
    }

    [Theory]
    [InlineData("""{"promptFeedback":{"blockReason":"SAFETY"}}""")]
    [InlineData("""{"candidates":[]}""")]
    [InlineData("""{"candidates":[{"finishReason":"SAFETY"}]}""")]
    public void Blocked_or_empty_answer_has_no_content(string json)
    {
        Assert.Null(GeminiClient.ParseCandidateContent(json));
    }

    [Fact]
    public async Task Without_a_key_nothing_is_sent()
    {
        var handler = new CountingHandler();
        var client = new GeminiClient(
            new HttpClient(handler), new GeminiOptions { ApiKey = " " }, NullLogger<GeminiClient>.Instance);

        Assert.False(client.IsConfigured);
        Assert.Null(await client.GenerateAsync("system", Question("user"), null, CancellationToken.None));
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public void Functions_reach_market_data_and_models_only()
    {
        var names = ModelTools.Declarations().Select(x => x!["name"]!.GetValue<string>()).ToList();

        Assert.Equal(
            ["get_price_history", "get_price_forecast", "get_sales", "get_county_sales", "get_demand_forecast",
                "get_electricity", "get_data_status"],
            names);
        Assert.DoesNotContain(names, x => x.Contains("feedback", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Bad_calls_return_an_error_for_the_model_instead_of_throwing()
    {
        await using var db = await CreateDbAsync();
        var tools = CreateTools(db);

        var unknown = await tools.ExecuteAsync("drop_table", null, CancellationToken.None);
        var badProduct = await tools.ExecuteAsync(
            "get_price_history", new JsonObject { ["product"] = "Euro98" }, CancellationToken.None);
        var noDemand = await tools.ExecuteAsync(
            "get_demand_forecast", new JsonObject { ["product"] = "Lpg" }, CancellationToken.None);

        Assert.NotNull(unknown["error"]);
        Assert.NotNull(badProduct["error"]);
        Assert.NotNull(noDemand["error"]);
    }

    [Fact]
    public async Task Every_declared_function_has_a_handler()
    {
        await using var db = await CreateDbAsync();
        var tools = CreateTools(db);

        foreach (var declaration in ModelTools.Declarations())
        {
            var name = declaration!["name"]!.GetValue<string>();
            var result = await tools.ExecuteAsync(
                name, new JsonObject { ["product"] = "Diesel" }, CancellationToken.None);

            Assert.NotEqual("Unknown function.", result["error"]?.GetValue<string>());
        }
    }

    [Fact]
    public async Task Data_status_works_on_an_empty_database()
    {
        await using var db = await CreateDbAsync();

        var status = await CreateTools(db).ExecuteAsync("get_data_status", null, CancellationToken.None);

        Assert.Null(status["error"]);
        Assert.True(status.AsObject().ContainsKey("retailPricesUntil"));
    }

    private static async Task<AppDbContext> CreateDbAsync()
    {
        var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        return db;
    }

    private static ModelTools CreateTools(AppDbContext db)
    {
        var cache = new StampedCache(db, new MemoryCache(new MemoryCacheOptions()));
        var decomposition = new DecompositionService(db);
        return new ModelTools(
            decomposition, new SalesService(db), new ElectricityService(db),
            new ForecastService(db, decomposition, cache), new DemandForecastService(db, cache), db);
    }

    private sealed class CountingHandler : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK));
        }
    }
}
