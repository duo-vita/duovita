using DuoVita.Infrastructure.Persistence;
using DuoVita.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

// Idempotent entry point for the MIGRATIONS_IMAGE container. Re-running applies only pending
// EF migrations and verifies the official Orleans ADO.NET schema; both checks are no-ops when
// the database is already up to date.
var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DuoVita")
    ?? Environment.GetEnvironmentVariable("ConnectionStrings__Dating")
    ?? Environment.GetEnvironmentVariable("ConnectionStrings__Default")
    ?? throw new InvalidOperationException("ConnectionStrings__DuoVita is required for the migrations image.");

var configuration = new ConfigurationBuilder()
    .AddEnvironmentVariables()
    .Build();

var services = new ServiceCollection();
services.AddSingleton<IConfiguration>(configuration);
services.AddLogging(logging => logging.AddConsole().SetMinimumLevel(LogLevel.Information));
services.AddDbContext<DuoVitaDbContext>(options =>
    options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsAssembly("DuoVita.Migrations")));
services.AddMigrations();

await using var provider = services.BuildServiceProvider();
var initializer = provider.GetRequiredService<DatabaseInitializer>();
await initializer.StartAsync(CancellationToken.None);
await initializer.StopAsync(CancellationToken.None);