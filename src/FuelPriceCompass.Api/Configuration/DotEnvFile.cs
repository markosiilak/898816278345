namespace FuelPriceCompass.Api.Configuration;

// Minimal reader for a .env file, so local secrets live in one ignored file instead of user secrets
// or the shell profile. Deliberately dependency-free: the supported format is one KEY=VALUE per line.
public static class DotEnvFile
{
    // Reads the KEY=VALUE pairs of a .env file.
    //
    // Keys keep the environment-variable spelling ("Sources__ApiKey"), because that is what a
    // deployment sets too - a double underscore maps to configuration nesting - so the same file can
    // be moved between the two without renaming anything.
    //
    // path: Absolute path of the file.
    // Configuration keys ("Sources:ApiKey"); a later occurrence of a key wins. The double
    // underscore is translated here because only the environment-variable provider does that on its
    // own - a key added to configuration in memory would otherwise stay literal and never bind.
    public static IReadOnlyDictionary<string, string> Read(string path)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var line in File.ReadAllLines(path))
        {
            var trimmed = line.Trim();

            // Blank lines and comments are structure, not data.
            if (trimmed.Length == 0 || trimmed.StartsWith('#'))
            {
                continue;
            }

            var separator = trimmed.IndexOf('=');

            // A line without "=" or with an empty key is a typo, not a value; skipping it keeps one
            // bad line from preventing the app from starting.
            if (separator <= 0)
            {
                continue;
            }

            var key = trimmed[..separator].Trim().Replace("__", ":");
            var value = trimmed[(separator + 1)..].Trim();

            // Quotes appear in most .env examples and are not part of the value itself.
            if (value.Length >= 2 &&
                ((value[0] == '"' && value[^1] == '"') || (value[0] == '\'' && value[^1] == '\'')))
            {
                value = value[1..^1];
            }

            if (key.Length > 0 && value.Length > 0)
            {
                result[key] = value;
            }
        }

        return result;
    }
}
