using FluentValidation;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DuoVita.Application;

public static class ApplicationServiceCollectionExtensions
{
    /// <summary>
    /// Options and validators shared by every host (API, worker, silo). Registers nothing that needs
    /// a request pipeline or an <see cref="IWorldGateway"/>.
    /// </summary>
    public static IServiceCollection AddApplicationCore(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<WorldOptions>().Bind(configuration.GetSection(WorldOptions.SectionName));
        services.AddOptions<OutboxOptions>().Bind(configuration.GetSection(OutboxOptions.SectionName));
services.AddOptions<AiOptions>().Bind(configuration.GetSection(AiOptions.SectionName));
        // Keep the option consistent with the client selected at registration time (blank means default).
        services.PostConfigure<AiOptions>(options =>
        {
            if (string.IsNullOrWhiteSpace(options.Provider))
            {
                options.Provider = new AiOptions().Provider;
            }
            else
            {
                options.Provider = options.Provider.Trim();
            }
        });
        services.AddOptions<AuthOptions>().Bind(configuration.GetSection(AuthOptions.SectionName));
        services.AddOptions<PairInvitationOptions>().Bind(configuration.GetSection(PairInvitationOptions.SectionName));
        services.TryAddSingleton(TimeProvider.System);

        services.AddValidatorsFromAssembly(typeof(LoginRequestValidator).Assembly);

        return services;
    }

    /// <summary>
    /// Request-scoped application services used by the API only. <see cref="WorldService"/> needs an
    /// <see cref="IWorldGateway"/> (the Orleans client in the API process); background hosts must
    /// register <see cref="AddApplicationCore"/> instead so their service graph validates cleanly.
    /// </summary>
    public static IServiceCollection AddApiApplication(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddApplicationCore(configuration);

        services.AddScoped<WorldService>();
        services.AddScoped<AdminService>();
        services.AddScoped<SyntheticUserService>();
        services.AddScoped<PairInvitationService>();

        return services;
    }
}
