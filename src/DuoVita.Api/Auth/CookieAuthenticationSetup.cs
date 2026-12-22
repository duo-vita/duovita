using System.Security.Claims;
using System.Text.Json;
using DuoVita.Application;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace DuoVita.Api.Auth;

/// <summary>
/// Synthetic cookie authentication. No passwords and no real identities: the login endpoint issues a
/// DataProtection-encrypted cookie for one of the four seeded demo users, and only while synthetic
/// authentication is enabled (Development or Auth:AllowSyntheticAuth). API endpoints receive
/// ProblemDetails instead of redirects, every request re-validates the user against the directory and
/// the principal's roles are rebuilt from the directory so a demotion applies on the next request.
/// Outside Development the cookie is always Secure and forwarded headers are honored only from the
/// Docker private networks behind the TLS-terminating proxy.
/// </summary>
public static class CookieAuthenticationSetup
{
    public const string CookieName = "duovita.auth";

    /// <summary>Private ranges used by the compose networks; forwarded headers from anywhere else are ignored.</summary>
    public static readonly string[] DockerKnownNetworks = ["172.16.0.0/12", "10.0.0.0/8", "192.168.0.0/16"];

    public static IServiceCollection AddSyntheticCookieAuth(this IServiceCollection services, IHostEnvironment environment)
    {
        services.AddAuthorizationBuilder()
            .AddPolicy("Admin", policy => policy.RequireRole(SyntheticRoles.Admin))
            // Deny by default: an endpoint without authorization metadata still requires an authenticated user.
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        services
            .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(options =>
            {
                options.Cookie.Name = CookieName;
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.Cookie.SecurePolicy = SelectSecurePolicy(environment.IsDevelopment());
                options.ExpireTimeSpan = TimeSpan.FromHours(8);
                options.SlidingExpiration = true;
                options.Events.OnValidatePrincipal = OnValidatePrincipalAsync;
                options.Events.OnRedirectToLogin = context =>
                    ProblemDetailsWriter.WriteAsync(
                        context.HttpContext,
                        StatusCodes.Status401Unauthorized,
                        "Unauthorized",
                        "A synthetic demo session is required.");
                options.Events.OnRedirectToAccessDenied = context =>
                    ProblemDetailsWriter.WriteAsync(
                        context.HttpContext,
                        StatusCodes.Status403Forbidden,
                        "Forbidden",
                        "The authenticated synthetic user is not allowed to perform this action.");
            });

        services.ConfigureForwardedHeadersFromDockerNetworks();
        return services;
    }

    /// <summary>Development may run on plain HTTP; every other environment marks the cookie Secure unconditionally.</summary>
    public static CookieSecurePolicy SelectSecurePolicy(bool isDevelopment) =>
        isDevelopment ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;

    /// <summary>
    /// Honors X-Forwarded-For and X-Forwarded-Proto (so the TLS-terminating proxy's scheme reaches the
    /// auth cookie) only when the request comes from loopback or the Docker private networks.
    /// </summary>
    public static void ConfigureForwardedHeadersFromDockerNetworks(this IServiceCollection services) =>
        services.Configure<ForwardedHeadersOptions>(options => ConfigureForwardedHeaders(options, DockerKnownNetworks));

    public static void ConfigureForwardedHeaders(ForwardedHeadersOptions options, IEnumerable<string> knownNetworks)
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.ForwardLimit = 1;
        foreach (var network in knownNetworks)
        {
            options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
        }
    }

    /// <summary>Builds the principal exactly the same way at login and on every request validation.</summary>
    public static ClaimsPrincipal BuildPrincipal(SyntheticUser user)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.Name, user.UserName),
            new(ClaimTypes.NameIdentifier, user.UserName),
        };
        claims.AddRange(user.Roles.Select(role => new Claim(ClaimTypes.Role, role)));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
    }

    private static async Task OnValidatePrincipalAsync(CookieValidatePrincipalContext context)
    {
        var authOptions = context.HttpContext.RequestServices.GetRequiredService<IOptions<AuthOptions>>().Value;
        if (!authOptions.AllowSyntheticAuth)
        {
            // The operator switched synthetic authentication off: sessions issued before the change are
            // revoked immediately instead of staying valid until their cookie expires.
            context.RejectPrincipal();
            return;
        }

        var userName = context.Principal?.Identity?.Name;
        if (string.IsNullOrWhiteSpace(userName))
        {
            context.RejectPrincipal();
            return;
        }

        var directory = context.HttpContext.RequestServices.GetRequiredService<ISyntheticUserDirectory>();
        var user = await directory.FindAsync(userName, context.HttpContext.RequestAborted);
        if (user is null || (user.IsAdmin && !authOptions.AllowSyntheticAdminAuth))
        {
            // Revokes both removed identities and admin cookies issued before the independent admin
            // switch was disabled. Rebuilding roles alone would otherwise preserve admin presence.
            context.RejectPrincipal();
            return;
        }

        // Roles live in the directory, not in the cookie: a demoted admin loses admin on the next request.
        context.ReplacePrincipal(BuildPrincipal(user));
    }
}

public static class ProblemDetailsWriter
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static async Task WriteAsync(HttpContext httpContext, int statusCode, string title, string detail)
    {
        var response = httpContext.Response;
        response.StatusCode = statusCode;
        response.ContentType = "application/problem+json";
        var problem = new
        {
            type = $"https://duovita.invalid/problems/{title.ToLowerInvariant()}",
            title,
            status = statusCode,
            detail,
            traceId = httpContext.TraceIdentifier,
        };
        await response.WriteAsync(JsonSerializer.Serialize(problem, JsonOptions));
    }
}
