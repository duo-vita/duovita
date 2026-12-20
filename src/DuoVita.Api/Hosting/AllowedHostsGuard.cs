using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace DuoVita.Api.Hosting;

/// <summary>
/// Startup posture for host filtering. The base appsettings allow every host for F5 and tests; the
/// production candidate restricts it through compose (AllowedHosts=${DUOVITA_DOMAIN}). A production
/// host that still accepts every host is called out loudly instead of failing, so an operator who
/// deliberately fronts the API differently can start it.
/// </summary>
public static class AllowedHostsGuard
{
    private static readonly string[] AnyHostLiterals = ["*", "[::]", "0.0.0.0"];

    /// <summary>
    /// True when the configured AllowedHosts value lets every non-empty Host header through, following
    /// the HostFiltering middleware: entries are separated by ";" (commas are not separators), empty
    /// entries are dropped, and a missing list or any "*", "[::]" or "0.0.0.0" entry allows any host.
    /// </summary>
    public static bool IsUnrestricted(string? allowedHosts)
    {
        if (string.IsNullOrWhiteSpace(allowedHosts))
        {
            return true;
        }

        var entries = allowedHosts.Split(';', StringSplitOptions.RemoveEmptyEntries);
        if (entries.Length == 0)
        {
            return true;
        }

        return entries.Any(entry => AnyHostLiterals.Contains(Normalize(entry), StringComparer.OrdinalIgnoreCase));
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

    private static string Normalize(string entry)
    {
        var trimmed = entry.Trim();
        try
        {
            return new HostString(trimmed).ToUriComponent();
        }
        catch (InvalidOperationException)
        {
            return trimmed;
        }
    }
}
