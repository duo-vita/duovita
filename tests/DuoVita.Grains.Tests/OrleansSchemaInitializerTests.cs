using DuoVita.Infrastructure.Orleans;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace DuoVita.Grains.Tests;

/// <summary>
/// Regression test for the reported startup failure: the official PostgreSQL-Main.sql must run
/// before any Clustering/Persistence/Reminders script, and the whole initializer must be idempotent.
/// </summary>
public sealed class OrleansSchemaInitializerTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17-alpine").Build();

    public Task InitializeAsync() => _container.StartAsync();

    public async Task DisposeAsync() => await _container.DisposeAsync();

    [Fact]
    public async Task InitializeTwice_CreatesAllOfficialOrleansTablesAndIsIdempotent()
    {
        var connectionString = _container.GetConnectionString();

        await OrleansSchemaInitializer.InitializeAsync(connectionString, CancellationToken.None);
        await OrleansSchemaInitializer.InitializeAsync(connectionString, CancellationToken.None);

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();

        foreach (var table in new[]
                 {
                     "OrleansQuery",
                     "OrleansMembershipVersionTable",
                     "OrleansMembershipTable",
                     "OrleansStorage",
                     "OrleansRemindersTable",
                 })
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT to_regclass(@table) IS NOT NULL";
            command.Parameters.AddWithValue("table", $"public.{table}");
            var exists = await command.ExecuteScalarAsync();
            Assert.True(exists is true, $"Expected Orleans table {table} to exist.");
        }
    }
}
