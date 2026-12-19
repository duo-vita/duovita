using DuoVita.Application;
using DuoVita.Infrastructure.Ai;
using DuoVita.Infrastructure.Events;
using DuoVita.Infrastructure.Identity;
using DuoVita.Infrastructure.Orleans;
using DuoVita.Infrastructure.Outbox;
using DuoVita.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace DuoVita.Infrastructure;

public static class InfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = OrleansSetup.ResolveConnectionString(configuration);

        services.AddDbContext<DuoVitaDbContext>(options => options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsAssembly("DuoVita.Migrations")));
        services.AddMemoryCache();

        services.AddScoped<IWorldStateStore, WorldStateStore>();
        services.AddScoped<IWorldReadModel, WorldReadModel>();
        services.AddScoped<IOutboxStore, OutboxStore>();
        services.AddScoped<IReconciliationStore, ReconciliationStore>();
        services.AddScoped<ISyntheticUserDirectory, SyntheticUserDirectory>();

        services.AddSingleton<IEventBus, InProcessEventBus>();
        services.AddSingleton<IWorldEventPublisher, EventBusWorldEventPublisher>();
        services.AddHostedService<OutboxProcessor>();

        services.AddSingleton<IChatClient>(serviceProvider =>
        {
            var options = serviceProvider.GetRequiredService<Microsoft.Extensions.Options.IOptions<AiOptions>>();
            return new DeterministicMockChatClient(options.Value.DefaultModelId);
        });
        services.AddSingleton<ILifeAgent, MicrosoftExtensionsAiLifeAgent>();
        services.AddSingleton<ITranslationService, AiTranslationService>();
        services.AddSingleton<IScenarioSchemaValidator, ScenarioSchemaValidator>();

        services.AddHealthChecks()
            .AddNpgSql(connectionString, name: "database", tags: ["ready"])
            .AddCheck<OrleansSiloHealthCheck>("orleans", tags: ["ready"]);

        return services;
    }
}
