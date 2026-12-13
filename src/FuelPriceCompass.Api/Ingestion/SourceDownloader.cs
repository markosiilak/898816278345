using System.Net.Http.Headers;

namespace FuelPriceCompass.Api.Ingestion;

// Downloads source files into SourceOptions.RawDataPath and hands back a readable
// stream. Files are cached on disk, which also keeps a copy of the raw input for debugging.
public sealed class SourceDownloader(HttpClient http, SourceOptions options, ILogger<SourceDownloader> logger)
{
    // Returns the content of url, downloading it first unless a cached copy is
    // present and SourceOptions.UseCachedFiles is enabled.
    //
    // url: Absolute URL of the source file.
    // fileName: Local file name inside SourceOptions.RawDataPath.
    // ct: Cancellation token.
    // bearerToken: Optional API key, sent as "Authorization: Bearer".
    // A read-only file stream owned by the caller.
    public async Task<Stream> GetAsync(
        string url, string fileName, CancellationToken ct, string? bearerToken = null)
    {
        Directory.CreateDirectory(options.RawDataPath);
        var path = Path.Combine(options.RawDataPath, fileName);

        if (options.UseCachedFiles && File.Exists(path))
        {
            logger.LogInformation("Using cached {File}", path);
            return File.OpenRead(path);
        }

        logger.LogInformation("Downloading {Url}", url);

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (!string.IsNullOrWhiteSpace(bearerToken))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
        }

        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);

        // The body is the useful part: upstreams explain themselves there ("no_data", rate limits).
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            throw new HttpRequestException(
                $"{(int)response.StatusCode} {response.ReasonPhrase} for {url}: {body}",
                inner: null,
                statusCode: response.StatusCode);
        }

        // Download to disk first: parsers may need to seek (XLSX) and the file is reused on retry.
        await using (var remote = await response.Content.ReadAsStreamAsync(ct))
        await using (var file = File.Create(path))
        {
            await remote.CopyToAsync(file, ct);
        }

        return File.OpenRead(path);
    }
}
