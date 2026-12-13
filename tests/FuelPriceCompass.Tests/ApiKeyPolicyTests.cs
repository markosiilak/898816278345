using FuelPriceCompass.Api.Security;

namespace FuelPriceCompass.Tests;

public class ApiKeyPolicyTests
{
    [Fact]
    public void Matching_key_is_allowed()
    {
        Assert.True(ApiKeyPolicy.IsAllowed("s3cret", "s3cret", isDevelopment: false));
    }

    [Fact]
    public void Wrong_or_missing_key_is_refused_outside_development()
    {
        Assert.False(ApiKeyPolicy.IsAllowed("s3cret", "s3cre", isDevelopment: false));
        Assert.False(ApiKeyPolicy.IsAllowed("s3cret", "", isDevelopment: false));
        Assert.False(ApiKeyPolicy.IsAllowed("s3cret", null, isDevelopment: true));
    }

    [Fact]
    public void Without_a_configured_key_only_development_may_write()
    {
        Assert.True(ApiKeyPolicy.IsAllowed(null, null, isDevelopment: true));
        Assert.False(ApiKeyPolicy.IsAllowed("", "anything", isDevelopment: false));
        Assert.False(ApiKeyPolicy.IsAllowed(null, null, isDevelopment: false));
    }
}
