using DuoVita.Application;
using DuoVita.Infrastructure;
using DuoVita.Infrastructure.Ai;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DuoVita.Grains.Tests;

/// <summary>
/// Ai:Provider selection (code-review medium): the option must actually choose the chat client. "Mock"
/// is the offline default, "MicrosoftExtensionsAI" requires a host-registered IChatClient, and anything
/// else fails fast instead of silently falling back.
/// </summary>
public sealed class AiProviderSelectionTests
{
    [Fact]
    public void MockProvider_IsTheOfflineDefault()
    {
        using var provider = BuildProvider(provider: null);

        var client = provider.GetRequiredService<IChatClient>();
        Assert.IsType<DeterministicMockChatClient>(client);
        Assert.Equal("Mock", provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<AiOptions>>().Value.Provider);
    }

    [Fact]
    public void MicrosoftExtensionsAiProvider_UsesTheChatClientRegisteredByTheHost()
    {
        var services = new ServiceCollection();
        var hostClient = new DeterministicMockChatClient("host-model");
        services.AddSingleton<IChatClient>(hostClient);
        using var provider = BuildProvider("MicrosoftExtensionsAI", services);

        Assert.Same(hostClient, provider.GetRequiredService<IChatClient>());
    }

    [Fact]
    public void MicrosoftExtensionsAiProvider_WithoutAHostClient_FailsFast()
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => BuildProvider("MicrosoftExtensionsAI", new ServiceCollection(), validate: false));

        Assert.Contains("MicrosoftExtensionsAI", error.Message, StringComparison.Ordinal);
        Assert.Contains("IChatClient", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("mock")]
    [InlineData("Mock")]
    public void MockProviderName_IsCaseInsensitive(string providerName)
    {
        using var provider = BuildProvider(providerName);

        Assert.IsType<DeterministicMockChatClient>(provider.GetRequiredService<IChatClient>());
    }

    [Theory]
    [InlineData("microsoftextensionsai")]
    [InlineData("MicrosoftExtensionsAI")]
    public void MicrosoftExtensionsAiProviderName_IsCaseInsensitive(string providerName)
    {
        var hostClient = new DeterministicMockChatClient("host-model");
        var services = new ServiceCollection();
        services.AddSingleton<IChatClient>(hostClient);
        using var provider = BuildProvider(providerName, services);

        Assert.Same(hostClient, provider.GetRequiredService<IChatClient>());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void BlankProvider_FallsBackToTheMockDefault(string providerName)
    {
        using var provider = BuildProvider(providerName);

        Assert.IsType<DeterministicMockChatClient>(provider.GetRequiredService<IChatClient>());
    }

    [Fact]
    public void UnknownProvider_FailsFast()
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => BuildProvider("SomeOtherVendor", new ServiceCollection(), validate: false));

        Assert.Contains("SomeOtherVendor", error.Message, StringComparison.Ordinal);
    }

    private static ServiceProvider BuildProvider(
        string? provider,
        IServiceCollection? services = null,
        bool validate = true)
    {
        services ??= new ServiceCollection();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DuoVita"] = "Host=127.0.0.1;Port=5432;Database=duovita;Username=duovita;Password=synthetic",
                [AiOptions.SectionName + ":Provider"] = provider,
            })
            .Build();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddLogging();
        services.AddApplicationCore(configuration);
        services.AddInfrastructure(configuration);
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = validate, ValidateScopes = validate });
    }
}
