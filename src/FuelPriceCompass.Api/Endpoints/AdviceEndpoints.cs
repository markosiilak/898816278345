using FuelPriceCompass.Api.Ai;
using FuelPriceCompass.Api.Data;
using FuelPriceCompass.Shared;
using Microsoft.EntityFrameworkCore;
using static FuelPriceCompass.Api.Http.RequestValidation;

namespace FuelPriceCompass.Api.Endpoints;

// What readers say about the advice, and the free-text question about the models.
public static class AdviceEndpoints
{
    public static void MapAdviceEndpoints(this IEndpointRouteBuilder app)
    {
        // Readers' verdict on the fill-up advice. Only the answer and the advice are stored; the comment is
        // optional and length-limited.
        app.MapPost("/api/feedback", async (FeedbackRequest request, AppDbContext db, CancellationToken ct) =>
        {
            if (!TryParseProduct(request.Product ?? "", out var product))
            {
                return Results.BadRequest($"Tundmatu toode. Lubatud: {string.Join(", ", FuelProducts.Offered)}");
            }

            if (request.Action is not ("wait" or "fill-now"))
            {
                return Results.BadRequest("Action peab olema 'wait' või 'fill-now'.");
            }

            if (request.Comment?.Length > 500)
            {
                return Results.BadRequest("Kommentaar on liiga pikk (max 500 tähemärki).");
            }

            db.RecommendationFeedback.Add(new RecommendationFeedback
            {
                CreatedAt = DateTimeOffset.UtcNow,
                Product = product,
                Action = request.Action,
                Helpful = request.Helpful,
                Comment = string.IsNullOrWhiteSpace(request.Comment) ? null : request.Comment.Trim(),
            });
            await db.SaveChangesAsync(ct);
            return Results.Created("/api/feedback/summary", null);
        }).RequireRateLimiting("feedback").WithName("SubmitFeedback").Produces(StatusCodes.Status201Created).ProducesValidationProblem(StatusCodes.Status400BadRequest);


        // Counts of helpful and not-helpful answers per product, for monitoring the advice.
        app.MapGet("/api/feedback/summary", async (AppDbContext db, CancellationToken ct) =>
        {
            var rows = await db.RecommendationFeedback
                .GroupBy(x => new { x.Product, x.Helpful })
                .Select(g => new { g.Key.Product, g.Key.Helpful, Count = g.Count() })
                .ToListAsync(ct);

            return Results.Ok(rows.GroupBy(r => r.Product.ToString()).Select(g => new FeedbackSummary(
                g.Key,
                g.Where(x => x.Helpful).Sum(x => x.Count),
                g.Where(x => !x.Helpful).Sum(x => x.Count))));
        }).WithName("FeedbackSummary").Produces<IReadOnlyList<FeedbackSummary>>();


        // Free-text question about the models. The question and the model numbers go to Google Gemini when a key is
        // set; nothing else leaves the server and the question is not stored or logged. Source "unavailable" means
        // the web app should answer from its own rules.
        app.MapPost("/api/ask", async (AskRequest request, ModelAssistant assistant, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.Question))
            {
                return Results.BadRequest("Küsimus on kohustuslik.");
            }

            if (request.Question.Length > 300)
            {
                return Results.BadRequest("Küsimus on liiga pikk (max 300 tähemärki).");
            }

            if (!TryParseProduct(request.Product ?? "diesel", out var product))
            {
                return Results.BadRequest($"Tundmatu toode. Lubatud: {string.Join(", ", FuelProducts.Offered)}");
            }

            return Results.Ok(await assistant.AskAsync(request.Question.Trim(), product, request.Language, ct));
        }).RequireRateLimiting("ask").WithName("AskModels").Produces<AskResponse>().ProducesValidationProblem(StatusCodes.Status400BadRequest);

    }
}

// Request body of POST /api/feedback.
public sealed record FeedbackRequest(string? Product, string Action, bool Helpful, string? Comment);

// Counts per product for GET /api/feedback/summary.
public sealed record FeedbackSummary(string Product, int Helpful, int NotHelpful);
