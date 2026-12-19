using DuoVita.Infrastructure.Orleans;
using DuoVita.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace DuoVita.Migrations;

/// <summary>
/// Startup runner. Applies EF Core migrations idempotently (via the migration history table) and
/// installs the official Orleans ADO.NET schema when its tables are missing. Safe to run from both
/// the API and the worker; the checks are idempotent.
/// </summary>
public sealed class DatabaseInitializer(
    IServiceScopeFactory serviceScopeFactory,
    IConfiguration configuration,
    ILogger<DatabaseInitializer> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var scope = serviceScopeFactory.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<DuoVitaDbContext>();
        await dbContext.Database.MigrateAsync(cancellationToken);

        var connectionString = OrleansSetup.ResolveConnectionString(configuration);
        await OrleansSchemaInitializer.InitializeAsync(connectionString, cancellationToken, logger);

        logger.LogInformation(
            "DuoVita schema is ready: EF migrations applied and Orleans ADO.NET tables verified");
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

public static class MigrationsServiceCollectionExtensions
{
    public static IServiceCollection AddMigrations(this IServiceCollection services)
    {
        services.AddSingleton<DatabaseInitializer>();
        services.AddHostedService(serviceProvider => serviceProvider.GetRequiredService<DatabaseInitializer>());
        return services;
    }
}
