using FuelPriceCompass.Api.Data;
using FuelPriceCompass.Api.Services;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;

namespace FuelPriceCompass.Api.Hosting;

public static class ApplicationBuilderExtensions
{
    // EnsureCreated instead of migrations: the schema is small and the file can always be re-ingested.
    public static WebApplication EnsureDatabase(this WebApplication app)
    {
        // EnsureCreated instead of migrations: the schema is small and the file can always be re-ingested.
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Database.EnsureCreated();
            db.CreateMissingTables();
        }

        return app;
    }

    // The middleware and the static web app. Returns the file options for the SPA fallback, or null when there
    // is no wwwroot (local development: the API runs alone and the Vite dev server serves the page).
    public static StaticFileOptions? UseFuelPriceCompassPipeline(this WebApplication app)
    {
        app.UseCors();
        app.UseRateLimiter();

        app.UseResponseCompression();

        // The data changes at most weekly and the browser already keeps it for a minute (React Query), so GET
        // answers may be reused for a minute by the browser. The health report and the feedback summary are always read fresh.
        app.Use(async (context, next) =>
        {
            var path = context.Request.Path;
            if (HttpMethods.IsGet(context.Request.Method) && path.StartsWithSegments("/api")
                && !path.StartsWithSegments("/api/health") && !path.StartsWithSegments("/api/feedback"))
            {
                context.Response.OnStarting(() =>
                {
                    if (context.Response.StatusCode == StatusCodes.Status200OK
                        && !context.Response.Headers.ContainsKey("Cache-Control"))
                    {
                        context.Response.Headers.CacheControl = "public, max-age=60";
                    }

                    return Task.CompletedTask;
                });
            }

            await next();
        });

        // Every request gets an id: the caller's X-Request-Id when it is sane, otherwise a new one. It is
        // echoed in the response and attached to every log line written while the request is running.
        app.Use(async (context, next) =>
        {
            var incoming = context.Request.Headers["X-Request-Id"].ToString();
            var requestId = incoming.Length is > 0 and <= 64 && incoming.All(c => char.IsLetterOrDigit(c) || c is '-' or '_')
                ? incoming
                : Guid.NewGuid().ToString("N");

            context.Response.Headers["X-Request-Id"] = requestId;
            using (app.Logger.BeginScope(new Dictionary<string, object> { ["RequestId"] = requestId }))
            {
                await next();
            }
        });

        // The React build is copied into wwwroot by deploy/deploy-zone.sh, so one process serves both the page and the API.
        // Without that folder (local development) the API runs alone and the Vite dev server serves the page.
        var serveWebApp = Directory.Exists(Path.Combine(app.Environment.ContentRootPath, "wwwroot"));
        // Static files are served only for known extensions, and .geojson (the county map in public/) is not
        // one of them, so without this mapping the map file answers 404 in the deployed app.
        var contentTypes = new FileExtensionContentTypeProvider();
        contentTypes.Mappings[".geojson"] = "application/geo+json";

        // Vite puts a content hash in every file name under /assets, so those files never change and can be kept
        // for a year. index.html names the current hashes and must be revalidated on each visit (the ETag makes
        // that a cheap 304); the other public files change rarely, so a day is enough.
        var webFiles = new StaticFileOptions
        {
            ContentTypeProvider = contentTypes,
            OnPrepareResponse = context =>
            {
                var path = context.Context.Request.Path;
                context.Context.Response.Headers.CacheControl =
                    path.StartsWithSegments("/assets") ? "public, max-age=31536000, immutable"
                    : context.File.Name == "index.html" ? "no-cache"
                    : "public, max-age=86400";
            },
        };

        if (serveWebApp)
        {
            app.UseDefaultFiles();
            app.UseStaticFiles(webFiles);
        }

        return serveWebApp ? webFiles : null;
    }

    // Warms the forecast cache in the background once the app is up.
    public static WebApplication WarmForecastsOnStart(this WebApplication app)
    {
        // The forecast costs a few seconds of model fits on a cold cache, which the first visitor would
        // otherwise wait for; warm every product in the background once the app is up and skip an empty
        // database, whose "no history" answer is not worth caching.
        app.Lifetime.ApplicationStarted.Register(() =>
        {
            _ = Task.Run(async () =>
            {
                using var scope = app.Services.CreateScope();
                try
                {
                    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                    if (!await db.RetailPrices.AnyAsync())
                    {
                        return;
                    }

                    await scope.ServiceProvider.GetRequiredService<ForecastService>()
                        .WarmAsync(CancellationToken.None);
                }
                catch
                {
                    // A failed warm-up only means the first request computes the forecast itself.
                }
            });
        });

        return app;
    }
}
