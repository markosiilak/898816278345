using System.Security.Cryptography;
using System.Text;

namespace FuelPriceCompass.Api.Security;

// Decides whether a request may run a write operation (POST /api/refresh).
//
// Rules:
// - A configured key must match the X-Api-Key header. The comparison takes the same time whatever
//   the input, so the key cannot be guessed byte by byte from response timing.
// - With no key configured, writes are allowed only in Development, so a local `dotnet run` keeps
//   working. In any other environment a missing key means "refresh disabled", never "open".
public static class ApiKeyPolicy
{
    public const string HeaderName = "X-Api-Key";

    public static bool IsAllowed(string? configuredKey, string? providedKey, bool isDevelopment)
    {
        if (string.IsNullOrWhiteSpace(configuredKey))
        {
            return isDevelopment;
        }

        if (string.IsNullOrEmpty(providedKey))
        {
            return false;
        }

        var expected = Encoding.UTF8.GetBytes(configuredKey);
        var provided = Encoding.UTF8.GetBytes(providedKey);
        return CryptographicOperations.FixedTimeEquals(expected, provided);
    }
}
