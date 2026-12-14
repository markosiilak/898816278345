using FuelPriceCompass.Api.Endpoints;
using FuelPriceCompass.Api.Hosting;

// Composition root of the API. The wiring lives in Hosting/, the endpoints in Endpoints/ (one file per group),
// the shared request checks in Http/. Top-level statements cannot carry XML documentation, so each piece is
// documented where it is defined.

var builder = WebApplication.CreateBuilder(args).AddFuelPriceCompass();
var app = builder.Build().EnsureDatabase();

var webFiles = app.UseFuelPriceCompassPipeline();

app.MapOpenApi("/openapi/{documentName}.json");
app.MapHealthChecks("/healthz");
app.WarmForecastsOnStart();

app.MapAdminEndpoints();
app.MapPriceEndpoints();
app.MapMarketEndpoints();
app.MapAdviceEndpoints();

// Unknown API routes must stay 404 instead of returning the SPA page.
app.MapGet("/api/{*rest}", () => Results.NotFound()).ExcludeFromDescription();

if (webFiles is not null)
{
    app.MapFallbackToFile("index.html", webFiles);
}

app.Run();
