using DuoVita.Application;
using DuoVita.Infrastructure;
using DuoVita.Infrastructure.Orleans;
using DuoVita.Infrastructure.Persistence;
using DuoVita.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Orleans;
using Orleans.Hosting;
using Orleans.TestingHost;
using Testcontainers.PostgreSql;
using Xunit;

namespace DuoVita.Grains.Tests;

public sealed class TestSiloConfigurator : ISiloConfigurator
{
    public static string ConnectionString { get; set; } = string.Empty;

    public void Configure(ISiloBuilder siloBuilder)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DuoVita"] = ConnectionString,
                ["World:ProposalTtl"] = "00:00:02",
                ["Orleans:ServiceId"] = "duovita-tests",
                ["Orleans:ClusterId"] = "duovita-tests",
            })
            .Build();

        siloBuilder.Configure<Orleans.Configuration.ClusterOptions>(options =>
        {
            options.ServiceId = "duovita-tests";
            options.ClusterId = "duovita-tests";
        });
        siloBuilder.AddDuoVitaSilo(configuration, typeof(DuoVita.Grains.WorldGrain).Assembly);
        siloBuilder.Services.AddApplicationCore(configuration);
        siloBuilder.Services.AddInfrastructure(configuration);
    }
}


public sealed class TestClientConfigurator : IClientBuilderConfigurator
{
    public void Configure(IConfiguration configuration, IClientBuilder clientBuilder)
    {
        clientBuilder.Configure<Orleans.Configuration.ClusterOptions>(options =>
        {
            options.ServiceId = "duovita-tests";
            options.ClusterId = "duovita-tests";
        });
    }
}
public sealed class OrleansFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17-alpine").Build();

    private TestCluster? _cluster;

    public string ConnectionString { get; private set; } = string.Empty;

    public TestCluster Cluster =>
        _cluster ?? throw new InvalidOperationException("Orleans fixture is not initialized.");

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        ConnectionString = _container.GetConnectionString();
        TestSiloConfigurator.ConnectionString = ConnectionString;

        await InitializeSchemaAsync(ConnectionString);
        _cluster = await StartClusterAsync();
    }

    public async Task<TestCluster> RestartAsync()
    {
        if (_cluster is not null)
        {
            await _cluster.StopAllSilosAsync();
            await _cluster.DisposeAsync();
        }

        _cluster = await StartClusterAsync();
        return _cluster;
    }

    public async Task DisposeAsync()
    {
        if (_cluster is not null)
        {
            await _cluster.StopAllSilosAsync();
            await _cluster.DisposeAsync();
        }

        await _container.DisposeAsync();
    }

    private static async Task InitializeSchemaAsync(string connectionString)
    {
        var options = new DbContextOptionsBuilder<DuoVitaDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsAssembly("DuoVita.Migrations"))
            .Options;

        await using var dbContext = new DuoVitaDbContext(options);
        await dbContext.Database.MigrateAsync();
        await OrleansSchemaInitializer.InitializeAsync(connectionString, CancellationToken.None);
    }

    private static async Task<TestCluster> StartClusterAsync()
    {
        var cluster = new TestClusterBuilder(1)
            .AddSiloBuilderConfigurator<TestSiloConfigurator>()
            .AddClientBuilderConfigurator<TestClientConfigurator>()
            .Build();

        await cluster.DeployAsync();
        return cluster;
    }
}
