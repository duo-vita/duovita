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
                ["Ai:JobLeaseSeconds"] = "1",
                ["Ai:MaxJobAttempts"] = "2",
                // The silo would otherwise run the outbox relay, whose 1 s tick can claim a freshly proposed
                // event before the test does (seen on a loaded CI runner); tests claim explicitly.
                ["Outbox:Enabled"] = "false",
                ["Orleans:ServiceId"] = "duovita-tests",
                ["Orleans:ClusterId"] = "duovita-tests",
            })
            .Build();

        siloBuilder.Configure<Orleans.Configuration.ClusterOptions>(options =>
        {
            options.ServiceId = "duovita-tests";
            options.ClusterId = "duovita-tests";
        });
        siloBuilder.AddDuoVitaSilo(configuration);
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

    /// <summary>Runs a statement against the test database, for simulating a concurrent durable writer.</summary>
    public async Task<int> ExecuteAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return await command.ExecuteNonQueryAsync();
    }

    /// <summary>Reads a single scalar from the test database.</summary>
    public async Task<object?> ScalarAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return await command.ExecuteScalarAsync();
    }

    public TestCluster Cluster =>
        _cluster ?? throw new InvalidOperationException("Orleans fixture is not initialized.");

    // TestingHost instantiates the configurators itself, so the connection string can only travel through a
    // static field. xUnit runs test classes (each with its own fixture, container and database) in parallel;
    // the gate makes sure the static is set and consumed by exactly one cluster deployment at a time.
    private static readonly SemaphoreSlim ClusterDeploymentGate = new(1, 1);

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        ConnectionString = _container.GetConnectionString();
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

    private async Task<TestCluster> StartClusterAsync()
    {
        await ClusterDeploymentGate.WaitAsync();
        try
        {
            TestSiloConfigurator.ConnectionString = ConnectionString;
            var cluster = new TestClusterBuilder(1)
                .AddSiloBuilderConfigurator<TestSiloConfigurator>()
                .AddClientBuilderConfigurator<TestClientConfigurator>()
                .Build();

            await cluster.DeployAsync();
            return cluster;
        }
        finally
        {
            ClusterDeploymentGate.Release();
        }
    }
}
