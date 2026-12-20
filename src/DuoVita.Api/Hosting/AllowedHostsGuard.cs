using Microsoft.AspNetCore.Builder;

namespace DuoVita.Api.Hosting;

/// <summary>
/// Startup posture for host filtering. The base appsettings allow every host for F5 and tests; the
/// production candidate restricts it through compose (AllowedHosts=${DUOVITA_DOMAIN}). A production
/// host that still accepts every host is called out loudly instead of failing, so an operator who
/// deliberately fronts the API differently can start it.
/// </summary>
public static class AllowedHostsGuard
{
    /// <summary>True when the configured AllowedHosts value accepts every host (empty or "*").</summary>
    public static bool IsUnrestricted(string? allowedHosts)
    {
        var trimmed = allowedHosts?.Trim();
        return string.IsNullOrEmpty(trimmed) || trimmed == "*";
    }

    /// <summary>Logs a warning in Production when AllowedHosts still accepts every host.</summary>
    public static void LogAllowedHostsState(this WebApplication app)
    {
        if (!app.Environment.IsProduction())
        {
            return;
        }

        var allowedHosts = app.Configuration["AllowedHosts"];
        if (IsUnrestricted(allowedHosts))
        {
            app.Logger.LogWarning(
                "AllowedHosts is unrestricted in Production (AllowedHosts={AllowedHosts}). " +
                "Set it to the public host; compose.prod.yaml sets it from DUOVITA_DOMAIN.",
                allowedHosts ?? "<unset>");
            return;
        }

        app.Logger.LogInformation("AllowedHosts restricts the API to {AllowedHosts}.", allowedHosts);
    }
}
