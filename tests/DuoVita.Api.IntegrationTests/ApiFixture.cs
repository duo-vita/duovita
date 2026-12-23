using DuoVita.Api;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Testcontainers.PostgreSql;
using Xunit;

namespace DuoVita.Api.IntegrationTests;

public sealed class ApiFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17-alpine").Build();

    private WebApplicationFactory<Program> _factory = null!;

    public string ConnectionString { get; private set; } = string.Empty;

    /// <summary>Host services of the Development factory (for example the identity cache used by auth tests).</summary>
    public IServiceProvider Services => _factory.Services;

    public Uri BaseAddress => _factory.Server.BaseAddress;

    public HttpMessageHandler CreateHandler() => _factory.Server.CreateHandler();

    public HttpClient CreateCookielessClient() =>
        _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = false,
        });

    /// <summary>
    /// Creates a derived factory with the same database but its own host. Used for Production-environment
    /// and configuration-flag scenarios; Orleans gets a separate cluster id and ports so the two hosts
    /// never share grains, and the outbox relay is disabled so the Development host keeps its events.
    /// </summary>
    public WebApplicationFactory<Program> CreateIsolatedFactory(Action<IWebHostBuilder>? configure = null) =>
        _factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Orleans:SiloPort", "12111");
            builder.UseSetting("Orleans:GatewayPort", "31000");
            builder.UseSetting("Orleans:ClusterId", "duovita-api-tests-isolated");
            builder.UseSetting("Orleans:ServiceId", "duovita-api-tests-isolated");
            builder.UseSetting("Orleans:AdvertisedHost", string.Empty);
            builder.UseSetting("Outbox:Enabled", "false");
            builder.UseSetting("Logging:LogLevel:Default", "Warning");
            configure?.Invoke(builder);
        });

    public HttpClient CreateClient() =>
        _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true,
        });

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        ConnectionString = _container.GetConnectionString();

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:DuoVita", ConnectionString);
            builder.UseSetting("Logging:LogLevel:Default", "Warning");
            // #53: the durable progression scanner is disabled so reminder deliveries stay fully
            // deterministic; grain-level scan behavior is covered by DuoVita.Grains.Tests.
            builder.UseSetting("Reminders:Enabled", "false");
            builder.UseEnvironment("Development");
        });

        using var client = CreateClient();
        await WaitUntilReadyAsync(client);
    }

    public async Task DisposeAsync()
    {
        await _factory.DisposeAsync();
        await _container.DisposeAsync();
    }

    private static async Task WaitUntilReadyAsync(HttpClient client)
    {
        var deadline = DateTime.UtcNow.AddSeconds(90);
        while (DateTime.UtcNow < deadline)
        {
            try
            {
                using var response = await client.GetAsync("/api/health/ready");
                if (response.IsSuccessStatusCode)
                {
                    return;
                }
            }
            catch (HttpRequestException)
            {
                // Host not accepting requests yet.
            }

            await Task.Delay(TimeSpan.FromSeconds(1));
        }

        throw new TimeoutException("The API did not become ready within 90 seconds.");
    }
}
