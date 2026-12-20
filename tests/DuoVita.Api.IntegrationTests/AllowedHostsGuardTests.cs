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
    [InlineData(";")]
    [InlineData(";;")]
    [InlineData("*;")]
    [InlineData("duovita.example.com;*")]
    [InlineData("0.0.0.0")]
    [InlineData("[::]")]
    [InlineData("duovita.example.com;0.0.0.0")]
    public void IsUnrestricted_TrueWhenAnyEntryAllowsEveryHost(string? allowedHosts)
    {
        Assert.True(AllowedHostsGuard.IsUnrestricted(allowedHosts));
    }

    [Theory]
    [InlineData("duovita.example.com")]
    [InlineData("duovita.example.com:443")]
    [InlineData("duovita.example.com;www.duovita.example.com")]
    // Commas are not separators for the middleware: this is one literal (non-matching) host, i.e. fail-closed.
    [InlineData("duovita.example.com,*")]
    public void IsUnrestricted_FalseForConcreteHosts(string allowedHosts)
    {
        Assert.False(AllowedHostsGuard.IsUnrestricted(allowedHosts));
    }
}
