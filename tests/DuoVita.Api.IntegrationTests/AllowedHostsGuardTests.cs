using DuoVita.Api.Hosting;
using Xunit;

namespace DuoVita.Api.IntegrationTests;

public sealed class AllowedHostsGuardTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("*")]
    [InlineData(" * ")]
    public void IsUnrestricted_TrueForEmptyOrWildcard(string? allowedHosts)
    {
        Assert.True(AllowedHostsGuard.IsUnrestricted(allowedHosts));
    }

    [Theory]
    [InlineData("duovita.example.com")]
    [InlineData("duovita.example.com:443")]
    [InlineData("duovita.example.com,www.duovita.example.com")]
    public void IsUnrestricted_FalseForConcreteHosts(string allowedHosts)
    {
        Assert.False(AllowedHostsGuard.IsUnrestricted(allowedHosts));
    }
}
