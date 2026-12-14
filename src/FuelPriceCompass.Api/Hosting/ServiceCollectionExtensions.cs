using System.Threading.RateLimiting;
using FuelPriceCompass.Api.Ai;
using FuelPriceCompass.Api.Configuration;
using FuelPriceCompass.Api.Data;
using FuelPriceCompass.Api.Ingestion;
using FuelPriceCompass.Api.Services;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;

namespace FuelPriceCompass.Api.Hosting;

public static class ServiceCollectionExtensions
{
    // Registers everything the application needs: logging, configuration, the SQLite database, the data
    // sources and the ingestion pipeline, the forecasts, the optional Gemini assistant, rate limiting and CORS.
    public static WebApplicationBuilder AddFuelPriceCompass(this WebApplicationBuilder builder)
    {
        // Production logs are one JSON object per line, so a log collector can filter by source, status or
        // request id without parsing text. Development keeps the readable console format.
        if (!builder.Environment.IsDevelopment())
        {
            builder.Logging.ClearProviders();
            builder.Logging.AddJsonConsole(o =>
            {
                o.IncludeScopes = true;
                o.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffK ";
            });
        }

        // Local secrets live in .env next to the project (gitignored) instead of user secrets or the shell.
        // The file is only consulted for keys that nothing else provides, so a deployment that sets
        // Sources__ApiKey as a real environment variable keeps winning over a stale file on disk.
        var dotEnvPath = Path.Combine(builder.Environment.ContentRootPath, ".env");
        if (File.Exists(dotEnvPath))
        {
            var fromFile = DotEnvFile.Read(dotEnvPath)
                .Where(x => builder.Configuration[x.Key] is null)
                .ToDictionary(x => x.Key, x => (string?)x.Value);

            if (fromFile.Count > 0)
            {
                builder.Configuration.AddInMemoryCollection(fromFile);
            }
        }

        // The database is a derivable cache of public sources, so a file path is enough - no server to run.
        var connectionString = builder.Configuration.GetConnectionString("Default")
            ?? "Data Source=App_Data/fuelpricecompass.db";
        var databasePath = connectionString.Replace("Data Source=", "").Split(';')[0];
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(databasePath))!);

        builder.Services.AddDbContext<AppDbContext>(options => options.UseSqlite(connectionString));

        // Source URLs live in appsettings.json so a mirror can be swapped without a rebuild.
        var sources = builder.Configuration.GetSection("Sources").Get<SourceOptions>() ?? new SourceOptions();
        builder.Services.AddSingleton(sources);

        // Yahoo Finance answers with 429 unless a User-Agent is sent; the other sources ignore it.
        builder.Services.AddHttpClient<SourceDownloader>(client =>
            client.DefaultRequestHeaders.UserAgent.ParseAdd("FuelPriceCompass/1.0"));

        builder.Services.AddDataSources();
        builder.Services.AddScoped<DecompositionService>();
        builder.Services.AddScoped<SalesService>();
        builder.Services.AddScoped<ElectricityService>();
        builder.Services.AddMemoryCache();
        builder.Services.AddScoped<StampedCache>();
        // The JS, CSS, JSON and the county GeoJSON are text, so Brotli/gzip cuts the transfer a lot. Compression is
        // also on for HTTPS; the API returns public data only, so the BREACH caveat does not apply.
        // Measured on the front page of a production-shaped run: cold transfer 1524 kB -> 729 kB with compression and
        // the smaller county file, a reload 35 kB -> about 1 kB with the cache headers set below.
        builder.Services.AddResponseCompression(options =>
        {
            options.EnableForHttps = true;
            options.MimeTypes = Microsoft.AspNetCore.ResponseCompression.ResponseCompressionDefaults.MimeTypes
                .Concat(["application/geo+json", "image/svg+xml"]);
        });
        // Numbers are sent as JSON numbers. The default generator also allows a string for every number, which
        // makes generated clients accept (and type) values the API never sends, so that option is removed here.
        builder.Services.AddOpenApi(options => options.AddSchemaTransformer((schema, _, _) =>
        {
            var type = schema.Type;
            if (type is { } t && t.HasFlag(JsonSchemaType.String)
                && (t.HasFlag(JsonSchemaType.Integer) || t.HasFlag(JsonSchemaType.Number)))
            {
                schema.Type = t & ~JsonSchemaType.String;
                schema.Pattern = null;
            }
            return Task.CompletedTask;
        }));

        // Feedback is open to the public, so it is rate limited per client address to keep it from being spammed.
        builder.Services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.AddPolicy("feedback", context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
            // Every question can cost a model call, so it is limited harder than feedback.
            o.AddPolicy("ask", context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
        });
        builder.Services.AddHealthChecks()
            .AddCheck<DatabaseHealthCheck>("database")
            .AddCheck<IngestHealthCheck>("ingest");
        builder.Services.AddScoped<ForecastService>();
        builder.Services.AddScoped<DemandForecastService>();

        // Optional question assistant on /ml. Without Gemini__ApiKey it is off and the web app uses its own rules.
        var gemini = builder.Configuration.GetSection("Gemini").Get<GeminiOptions>() ?? new GeminiOptions();
        builder.Services.AddSingleton(gemini);
        builder.Services.AddHttpClient<GeminiClient>();
        builder.Services.AddScoped<ModelTools>();
        builder.Services.AddScoped<ModelAssistant>();

        // The app fills itself in: the pipeline runs on a timer (twice a day by default), which is only
        // safe because every source is idempotent.
        var schedule = builder.Configuration.GetSection("Ingestion").Get<IngestionScheduleOptions>()
            ?? new IngestionScheduleOptions();
        builder.Services.AddSingleton(schedule);
        builder.Services.AddHostedService<IngestionBackgroundService>();

        // The React UI runs on the Vite dev server (port 7100); in production Caddy serves both the
        // static bundle and /api under one origin, so this policy only matters for local development.
        builder.Services.AddCors(o => o.AddDefaultPolicy(p =>
            p.WithOrigins("http://localhost:7100", "https://localhost:7100", "https://localhost:7101")
                .AllowAnyHeader().AllowAnyMethod()));

        return builder;
    }
}
