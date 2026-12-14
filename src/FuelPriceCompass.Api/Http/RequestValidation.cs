using FuelPriceCompass.Shared;

namespace FuelPriceCompass.Api.Http;

// Checks every endpoint makes on its query parameters, in one place so that the wording of the Estonian error
// messages cannot drift between endpoints.
public static class RequestValidation
{
    // Enum.TryParse also accepts any number ("99"), so the value has to be a declared member too.
    public static bool TryParseProduct(string value, out FuelProduct product) =>
        Enum.TryParse(value, ignoreCase: true, out product) && FuelProducts.IsOffered(product);

    // The message only: every endpoint wraps it in Results.BadRequest, which sends it as a JSON string.
    public static string UnknownProduct(string value) =>
        $"Tundmatu toode '{value}'. Lubatud: {string.Join(", ", FuelProducts.Offered)}";

    // Null when value is within min..max, otherwise a 400 naming the parameter and the allowed range.
    //
    // unit: the unit of the range, e.g. "nädalat", appended to the message.
    public static IResult? Range(string name, int value, int min, int max, string? unit = null) =>
        value >= min && value <= max
            ? null
            : Results.BadRequest($"Parameeter {name} peab olema vahemikus {min}–{max}{(unit is null ? "" : " " + unit)}.");
}
