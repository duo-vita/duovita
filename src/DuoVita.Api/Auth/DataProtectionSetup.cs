using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace DuoVita.Api.Auth;

/// <summary>
/// Data Protection key persistence for the synthetic session cookie. ASP.NET Core keeps the key ring in
/// the user profile by default, which is ephemeral inside a container (every API restart invalidates all
/// sessions and replicas can never share keys). Configuring DataProtection:KeyDirectory persists the
/// keys to that directory under a stable application name, so a restart or a second replica reuses them.
/// Without the setting the framework default is kept for F5 and tests.
/// </summary>
public static class DataProtectionSetup
{
    public const string SectionName = "DataProtection";

    /// <summary>Stable application discriminator so every replica derives the same protection purposes.</summary>
    public const string ApplicationName = "DuoVita";

    /// <summary>
    /// Registers Data Protection with a filesystem key ring when DataProtection:KeyDirectory is set,
    /// creating the directory if it does not exist yet. Nothing is registered when the setting is empty.
    /// </summary>
    public static IServiceCollection AddDataProtectionKeyPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        var keyDirectory = configuration[$"{SectionName}:KeyDirectory"];
        if (string.IsNullOrWhiteSpace(keyDirectory))
        {
            return services;
        }

        var directory = new DirectoryInfo(keyDirectory);
        directory.Create();

        services.AddDataProtection()
            .PersistKeysToFileSystem(directory)
            .SetApplicationName(ApplicationName);
        return services;
    }

    /// <summary>
    /// Makes the key-persistence posture explicit at startup: Information when keys are persisted,
    /// Warning when they are ephemeral and sessions reset on every restart.
    /// </summary>
    public static void LogDataProtectionState(this WebApplication app)
    {
        var keyDirectory = app.Configuration[$"{SectionName}:KeyDirectory"];
        if (string.IsNullOrWhiteSpace(keyDirectory))
        {
            app.Logger.LogWarning(
                "Data Protection keys are ephemeral (DataProtection:KeyDirectory is not configured): " +
                "every API restart invalidates all sessions and replicas cannot share keys.");
            return;
        }

        app.Logger.LogInformation(
            "Data Protection keys are persisted to {KeyDirectory} for application {ApplicationName}; " +
            "sessions survive restarts and replicas share the key ring.",
            keyDirectory,
            ApplicationName);
    }
}
