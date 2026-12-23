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
        services.AddScoped<IChapterMembership>(provider => provider.GetRequiredService<IWorldReadModel>());
        services.AddScoped<IOutboxStore, OutboxStore>();
        services.AddScoped<IReconciliationStore, ReconciliationStore>();
        services.AddScoped<ISyntheticUserDirectory, SyntheticUserDirectory>();
        services.AddScoped<IChapterMembership, PairInvitationStore>();
        services.AddScoped<IOperatorAuditStore, OperatorAuditStore>();
        services.AddScoped<IChapterCommunicationRetention, Retention.ChapterCommunicationRetentionService>();
        services.AddScoped<IMeasurementStore, MeasurementStore>();
        services.AddScoped<IProductEventIngest, Outbox.OutboxProductEventIngest>();
        services.AddScoped<Retention.IMeasurementRetention, Retention.MeasurementRetentionService>();
        services.AddScoped<IProgressionStore, ProgressionStore>();
        services.AddScoped<IProgressionReadModel, ProgressionReadModel>();
        services.AddHostedService<Retention.RetentionSweepHostedService>();
        services.AddHostedService<Retention.MeasurementRetentionSweepHostedService>();

        services.AddSingleton<IEventBus, InProcessEventBus>();
        services.AddSingleton<IWorldEventPublisher, EventBusWorldEventPublisher>();
        services.AddHostedService<OutboxProcessor>();

        services.AddOptions<IdentityOptions>().Bind(configuration.GetSection(IdentityOptions.SectionName));
        AddAiChatClient(services, configuration);
        services.AddSingleton<ILifeAgent, MicrosoftExtensionsAiLifeAgent>();
        services.AddSingleton<ITranslationService, AiTranslationService>();
        services.AddSingleton<IScenarioSchemaValidator, ScenarioSchemaValidator>();

        services.AddHealthChecks()
            .AddNpgSql(connectionString, name: "database", tags: ["ready"])
            .AddCheck<OrleansSiloHealthCheck>("orleans", tags: ["ready"]);

        return services;
    }

    /// <summary>
    /// Ai:Provider selects the chat client: "Mock" (default) registers the deterministic offline client;
    /// "MicrosoftExtensionsAI" expects the host to have registered an IChatClient (any
    /// Microsoft.Extensions.AI provider) before AddInfrastructure. Anything else fails fast at startup.
    /// </summary>
    private static void AddAiChatClient(IServiceCollection services, IConfiguration configuration)
    {
        // The selection is made at registration time so a misconfigured host fails fast; the default comes
        // from AiOptions itself so the option and the registered client can never disagree.
        var configuredProvider = configuration[$"{AiOptions.SectionName}:Provider"];
        var provider = string.IsNullOrWhiteSpace(configuredProvider) ? new AiOptions().Provider : configuredProvider.Trim();
        if (string.Equals(provider, "Mock", StringComparison.OrdinalIgnoreCase))
        {
            services.AddSingleton<IChatClient>(serviceProvider =>
            {
                var options = serviceProvider.GetRequiredService<Microsoft.Extensions.Options.IOptions<AiOptions>>();
                return new DeterministicMockChatClient(options.Value.DefaultModelId);
            });
            return;
        }

        if (string.Equals(provider, "MicrosoftExtensionsAI", StringComparison.OrdinalIgnoreCase))
        {
            if (services.All(descriptor => descriptor.ServiceType != typeof(IChatClient)))
            {
                throw new InvalidOperationException(
                    "Ai:Provider=MicrosoftExtensionsAI requires the host to register an IChatClient (a Microsoft.Extensions.AI provider) before AddInfrastructure.");
            }

            return;
        }

        throw new InvalidOperationException($"Unknown Ai:Provider '{provider}'; expected 'Mock' or 'MicrosoftExtensionsAI'.");
    }
}
