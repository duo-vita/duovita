using System.Security.Claims;
using System.Text.Json;
using DuoVita.Api.Auth;
using DuoVita.Application;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace DuoVita.Api.Auth;

/// <summary>
/// Synthetic cookie authentication. No passwords and no real identities: the login endpoint issues a
/// DataProtection-encrypted cookie for one of the four seeded demo users. API endpoints receive
/// ProblemDetails instead of redirects, and every request re-validates the user against the directory.
/// </summary>
public static class CookieAuthenticationSetup
{
    public const string CookieName = "duovita.auth";

    public static AuthenticationBuilder AddSyntheticCookieAuth(this IServiceCollection services)
    {
        services.AddAuthorizationBuilder().AddPolicy("Admin", policy => policy.RequireRole("admin"));

        return services
            .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(options =>
            {
                options.Cookie.Name = CookieName;
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
                options.ExpireTimeSpan = TimeSpan.FromHours(8);
                options.SlidingExpiration = true;
                options.Events.OnValidatePrincipal = OnValidatePrincipalAsync;
                options.Events.OnRedirectToLogin = context =>
                    ProblemDetailsWriter.WriteAsync(
                        context.Response,
                        StatusCodes.Status401Unauthorized,
                        "Unauthorized",
                        "A synthetic demo session is required.");
                options.Events.OnRedirectToAccessDenied = context =>
                    ProblemDetailsWriter.WriteAsync(
                        context.Response,
                        StatusCodes.Status403Forbidden,
                        "Forbidden",
                        "The authenticated synthetic user is not allowed to perform this action.");
            });
    }

    private static async Task OnValidatePrincipalAsync(CookieValidatePrincipalContext context)
    {
        var userName = context.Principal?.Identity?.Name;
        if (string.IsNullOrWhiteSpace(userName))
        {
            context.RejectPrincipal();
            return;
        }

        var directory = context.HttpContext.RequestServices.GetRequiredService<ISyntheticUserDirectory>();
        var user = await directory.FindAsync(userName, context.HttpContext.RequestAborted);
        if (user is null)
        {
            context.RejectPrincipal();
        }
    }
}

public static class ProblemDetailsWriter
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static async Task WriteAsync(HttpResponse response, int statusCode, string title, string detail)
    {
        response.StatusCode = statusCode;
        response.ContentType = "application/problem+json";
        var problem = new
        {
            type = $"https://duovita.invalid/problems/{title.ToLowerInvariant()}",
            title,
            status = statusCode,
            detail,
            traceId = string.Empty,
        };
        await response.WriteAsync(JsonSerializer.Serialize(problem, JsonOptions));
    }
}
