using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;
using Orleans;
using Orleans.Hosting;

namespace DuoVita.Infrastructure.Orleans;

/// <summary>
/// Orleans ADO.NET PostgreSQL setup. Clustering, storage and reminders use the official Orleans
/// SQL scripts from tag v10.4.2, committed as embedded resources under OrleansSql/.
/// </summary>
public static class OrleansSetup
{
    public const string ConnectionName = "DuoVita";
    public const string Invariant = "Npgsql";
    public const string JobStoreProvider = "job-store";

    public static string ResolveConnectionString(IConfiguration configuration) =>
        configuration.GetConnectionString(ConnectionName)
        ?? configuration.GetConnectionString("Dating")
        ?? configuration.GetConnectionString("Default")
        ?? throw new InvalidOperationException(
            $"Connection string '{ConnectionName}' (or 'Dating'/'Default') is required.");

    public static ISiloBuilder AddDuoVitaSilo(
        this ISiloBuilder builder,
        IConfiguration configuration,
        params System.Reflection.Assembly[] applicationParts)
    {
        var connectionString = ResolveConnectionString(configuration);

        if (int.TryParse(configuration["Orleans:SiloPort"], out var siloPort)
            && int.TryParse(configuration["Orleans:GatewayPort"], out var gatewayPort)
            && siloPort > 0
            && gatewayPort > 0)
        {
            var advertisedHost = configuration["Orleans:AdvertisedHost"];
            if (string.IsNullOrWhiteSpace(advertisedHost))
            {
                builder.ConfigureEndpoints(System.Net.IPAddress.Loopback, siloPort, gatewayPort);
            }
            else
            {
                // Container deployments advertise the service hostname so other containers
                // (the worker) can resolve the gateway through Docker DNS.
                builder.ConfigureEndpoints(
                    advertisedHost,
                    siloPort,
                    gatewayPort,
                    System.Net.Sockets.AddressFamily.InterNetwork,
                    listenOnAnyHostAddress: true);
            }
        }
        builder.Configure<global::Orleans.Configuration.ClusterOptions>(options =>
        {
            options.ServiceId = configuration["Orleans:ServiceId"] ?? "duovita";
            options.ClusterId = configuration["Orleans:ClusterId"] ?? "duovita";
        });
        builder.UseAdoNetClustering(options =>
        {
            options.ConnectionString = connectionString;
            options.Invariant = Invariant;
        });

        builder.AddAdoNetGrainStorage(JobStoreProvider, options =>
        {
            options.ConnectionString = connectionString;
            options.Invariant = Invariant;
        });

        builder.UseAdoNetReminderService(options =>
        {
            options.ConnectionString = connectionString;
            options.Invariant = Invariant;
        });


        return builder;
    }

    public static IClientBuilder AddDuoVitaClient(
        this IClientBuilder builder,
        IConfiguration configuration,
        params System.Reflection.Assembly[] applicationParts)
    {
        var connectionString = ResolveConnectionString(configuration);

        builder.Configure<global::Orleans.Configuration.ClusterOptions>(options =>
        {
            options.ServiceId = configuration["Orleans:ServiceId"] ?? "duovita";
            options.ClusterId = configuration["Orleans:ClusterId"] ?? "duovita";
        });
        builder.UseAdoNetClustering(options =>
        {
            options.ConnectionString = connectionString;
            options.Invariant = Invariant;
        });


        return builder;
    }
}

/// <summary>
/// Applies the official Orleans provider scripts idempotently. Each script is guarded by a table
/// existence check because the upstream scripts use CREATE TABLE without IF NOT EXISTS.
/// </summary>
public static class OrleansSchemaInitializer
{
    private static readonly (string Table, string Resource)[] Scripts =
    [
        ("OrleansQuery", "DuoVita.Infrastructure.OrleansSql.PostgreSQL-Main.sql"),
        ("OrleansMembershipVersionTable", "DuoVita.Infrastructure.OrleansSql.PostgreSQL-Clustering.sql"),
        ("OrleansStorage", "DuoVita.Infrastructure.OrleansSql.PostgreSQL-Persistence.sql"),
        ("OrleansRemindersTable", "DuoVita.Infrastructure.OrleansSql.PostgreSQL-Reminders.sql"),
    ];

    public static async Task InitializeAsync(
        string connectionString,
        CancellationToken cancellationToken,
        ILogger? logger = null)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);

        foreach (var (table, resource) in Scripts)
        {
            if (await TableExistsAsync(connection, table, cancellationToken))
            {
                logger?.LogInformation("Orleans schema for {Table} already present; skipping {Script}", table, resource);
                continue;
            }

            var sql = await ReadEmbeddedScriptAsync(resource, cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.CommandTimeout = 120;
            await command.ExecuteNonQueryAsync(cancellationToken);
            logger?.LogInformation("Applied official Orleans script {Script} (creates {Table})", resource, table);
        }
    }

    private static async Task<bool> TableExistsAsync(
        NpgsqlConnection connection,
        string table,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT to_regclass(@table) IS NOT NULL";
        command.Parameters.AddWithValue("table", $"public.{table}");
        var result = await command.ExecuteScalarAsync(cancellationToken);
        return result is true;
    }

    private static async Task<string> ReadEmbeddedScriptAsync(string resource, CancellationToken cancellationToken)
    {
        var assembly = typeof(OrleansSchemaInitializer).Assembly;
        await using var stream = assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"Embedded Orleans script {resource} was not found.");
        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync(cancellationToken);
    }
}