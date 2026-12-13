using FuelPriceCompass.Api.Configuration;

namespace FuelPriceCompass.Tests;

// A malformed line in the secret file must not stop the app from starting, and quotes must not end up
// inside the value - both are easy to get wrong and hard to notice, because the symptom is a rejected
// API key rather than a parse error.
public class DotEnvFileTests
{
    private static IReadOnlyDictionary<string, string> Read(string content)
    {
        var path = Path.Combine(Path.GetTempPath(), $"dotenv-{Guid.NewGuid():N}.env");
        File.WriteAllText(path, content);

        try
        {
            return DotEnvFile.Read(path);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Reads_pairs_and_ignores_comments_and_blank_lines()
    {
        var values = Read("""
            # a comment
            Sources__ApiKey=fk_live_abc

              Other__Key = spaced
            """);

        // The environment-variable spelling in the file becomes a configuration key.
        Assert.Equal("fk_live_abc", values["Sources:ApiKey"]);
        Assert.Equal("spaced", values["Other:Key"]);
        Assert.Equal(2, values.Count);
    }

    [Fact]
    public void Strips_surrounding_quotes()
    {
        var values = Read("""
            A="quoted value"
            B='single'
            C=unquoted
            """);

        Assert.Equal("quoted value", values["A"]);
        Assert.Equal("single", values["B"]);
        Assert.Equal("unquoted", values["C"]);
    }

    [Fact]
    public void Skips_malformed_lines_instead_of_failing()
    {
        var values = Read("""
            just-text-without-equals
            =no-key
            Empty=
            Good=1
            """);

        Assert.Equal(["Good"], values.Keys);
    }

    [Fact]
    public void Let_a_later_line_win_over_an_earlier_one()
    {
        var values = Read("""
            Key=first
            Key=second
            """);

        Assert.Equal("second", values["Key"]);
    }
}
