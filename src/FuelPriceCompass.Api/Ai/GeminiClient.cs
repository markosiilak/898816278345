using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace FuelPriceCompass.Api.Ai;

// Settings of the optional question assistant on /ml. The key is a secret: it comes from the environment
// (Gemini__ApiKey, in .env locally or in the PM2 env on the server), never from appsettings.json. Without a
// key the assistant is switched off and the web app answers from its own rules instead.
public sealed class GeminiOptions
{
    public string? ApiKey { get; set; }

    // Model name as the Gemini API spells it. Names change over time, so it is a setting, not a constant.
    public string Model { get; set; } = "gemini-2.5-flash";

    public string BaseUrl { get; set; } = "https://generativelanguage.googleapis.com/v1beta";

    public int TimeoutSeconds { get; set; } = 20;
}

// Thin client for the Gemini generateContent endpoint (Google AI Studio API), with function calling.
//
// Upstream layout (JSON, v1beta):
//   request:  { "systemInstruction": { "parts": [ { "text": ... } ] },
//               "contents": [ { "role": "user" | "model", "parts": [ ... ] } ],
//               "tools": [ { "functionDeclarations": [ { "name", "description", "parameters" } ] } ],
//               "generationConfig": { "temperature": ..., "maxOutputTokens": ... } }
//   parts:    { "text": ... } | { "functionCall": { "name", "args" } } | { "functionResponse": { "name", "response" } }
//   response: { "candidates": [ { "content": { "role": "model", "parts": [ ... ] } } ],
//               "promptFeedback": { "blockReason": ... } }
// The key travels in the x-goog-api-key header, not in the URL, so it never ends up in a request log.
// The question text is never logged here.
public sealed class GeminiClient(HttpClient http, GeminiOptions options, ILogger<GeminiClient> logger)
{
    public bool IsConfigured => !string.IsNullOrWhiteSpace(options.ApiKey);

    // The model's next turn (the candidate "content"), or null when there is no key, the call fails, or
    // the answer is blocked or empty. A failure must not break the page: the caller falls back to its rules.
    public async Task<JsonNode?> GenerateAsync(
        string systemPrompt, JsonArray contents, JsonArray? tools, CancellationToken ct)
    {
        if (!IsConfigured)
        {
            return null;
        }

        var url = $"{options.BaseUrl.TrimEnd('/')}/models/{Uri.EscapeDataString(options.Model)}:generateContent";
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(BuildBody(systemPrompt, contents, tools), Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("x-goog-api-key", options.ApiKey);

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(options.TimeoutSeconds));
            using var response = await http.SendAsync(request, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Gemini answered {Status}", (int)response.StatusCode);
                return null;
            }

            return ParseCandidateContent(await response.Content.ReadAsStringAsync(timeout.Token));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            logger.LogWarning("Gemini call failed: {Error}", ex.GetType().Name);
            return null;
        }
    }

    internal static string BuildBody(string systemPrompt, JsonArray contents, JsonArray? tools)
    {
        var body = new JsonObject
        {
            ["systemInstruction"] = new JsonObject { ["parts"] = new JsonArray(new JsonObject { ["text"] = systemPrompt }) },
            ["contents"] = contents.DeepClone(),
            ["generationConfig"] = new JsonObject { ["temperature"] = 0.2, ["maxOutputTokens"] = 800 },
        };
        if (tools is { Count: > 0 })
        {
            body["tools"] = new JsonArray(new JsonObject { ["functionDeclarations"] = tools.DeepClone() });
        }

        return body.ToJsonString();
    }

    // The first candidate's content (the model turn), or null when the answer is blocked or missing.
    internal static JsonNode? ParseCandidateContent(string json)
    {
        var root = JsonNode.Parse(json);
        if (root?["candidates"] is not JsonArray { Count: > 0 } candidates)
        {
            return null;
        }

        return candidates[0]?["content"] is JsonObject { } content && content["parts"] is JsonArray ? content : null;
    }

    // Splits a model turn into its text and the functions it wants called.
    internal static (string? Text, IReadOnlyList<(string Name, JsonObject? Args)> Calls) ReadContent(JsonNode content)
    {
        var text = new StringBuilder();
        var calls = new List<(string, JsonObject?)>();

        foreach (var part in content["parts"]!.AsArray())
        {
            if (part?["functionCall"] is JsonObject call && call["name"]?.GetValue<string>() is { } name)
            {
                calls.Add((name, call["args"] as JsonObject));
            }
            else if (part?["text"]?.GetValue<string>() is { } chunk)
            {
                text.Append(chunk);
            }
        }

        var joined = text.ToString().Trim();
        return (joined.Length == 0 ? null : joined, calls);
    }
}
