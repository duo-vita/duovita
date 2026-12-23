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
        services.AddOptions<ChapterCommunicationOptions>().Bind(configuration.GetSection(ChapterCommunicationOptions.SectionName));
        services.AddOptions<ProgressionOptions>().Bind(configuration.GetSection(ProgressionOptions.SectionName));
        services.AddOptions<MeasurementOptions>().Bind(configuration.GetSection(MeasurementOptions.SectionName))
            .Validate(options => options.FeedbackRetentionDays >= 0, "Measurement:FeedbackRetentionDays must not be negative.")
            .Validate(options => options.EventRetentionDays >= 0, "Measurement:EventRetentionDays must not be negative.")
            .Validate(options => options.MinimumCohortSize >= 1, "Measurement:MinimumCohortSize must be at least 1.")
            .Validate(options => options.ReportWindowDays >= 1, "Measurement:ReportWindowDays must be positive.")
            .Validate(options => options.RetentionSweepIntervalHours >= 1, "Measurement:RetentionSweepIntervalHours must be positive.")
            .ValidateOnStart();
        services.AddOptions<ReminderOptions>().Bind(configuration.GetSection(ReminderOptions.SectionName))
            .Validate(options => options.ScanInterval > TimeSpan.Zero, "Reminders:ScanInterval must be positive.")
            .Validate(options => options.CapPerPendingItem >= 1, "Reminders:CapPerPendingItem must be at least 1.")
            .Validate(options => options.BatchSize > 0, "Reminders:BatchSize must be positive.")
            .ValidateOnStart();
        services.PostConfigure<ChapterCommunicationOptions>(options =>
        {
            // MaxMessageLength is enforced by the ChapterMessages.Body column (600) as well; a larger
            // configured value would fail at insert time instead of validating at the boundary.
            if (options.MaxMessageLength is < 1 or > 600)
            {
                throw new InvalidOperationException(
                    "ChapterCommunication:MaxMessageLength must be between 1 and 600 (the ChapterMessages.Body column limit).");
            }

            if (options.MaxHistoryPageSize < 1 ||
                options.ReportRateLimit < 1 ||
                options.ReportRateLimitWindowHours < 1 ||
                options.MaxReportMessageReferences < 1 ||
                options.MessageRetentionDays < 1 ||
                options.ResolvedReportEvidenceDays < 1 ||
                options.OperatorAuditRetentionDays < 1 ||
                options.RetentionSweepIntervalHours < 1)
            {
                throw new InvalidOperationException(
                    "ChapterCommunication numeric limits must be positive.");
            }

            // A class without a stable pattern id or patterns would silently disable a safety filter.
            if (options.FilterClasses.Any(candidate =>
                    string.IsNullOrWhiteSpace(candidate.PatternId) || candidate.Patterns.Count == 0))
            {
                throw new InvalidOperationException(
                    "ChapterCommunication:FilterClasses entries require a PatternId and at least one pattern.");
            }
        });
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
        services.AddScoped<ChapterReportService>();
        services.AddScoped<AdminModerationService>();
        services.AddScoped<ProgressionService>();
        services.AddScoped<PilotReportService>();

        return services;
    }
}
