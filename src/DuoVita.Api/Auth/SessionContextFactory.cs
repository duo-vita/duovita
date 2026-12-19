using System.Security.Claims;
using DuoVita.Application;

namespace DuoVita.Api.Auth;

/// <summary>Builds the application session snapshot from the cookie-authenticated principal.</summary>
public static class SessionContextFactory
{
    public static SessionContext Create(ClaimsPrincipal? principal)
    {
        if (principal?.Identity?.IsAuthenticated != true)
        {
            return SessionContext.Anonymous;
        }

        var userName = principal.Identity.Name
            ?? principal.FindFirstValue(ClaimTypes.Name)
            ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrWhiteSpace(userName))
        {
            return SessionContext.Anonymous;
        }

        var isAdmin = principal.IsInRole("admin");
        return new SessionContext(userName, true, isAdmin);
    }

    public static SessionContext Create(HttpContext httpContext) => Create(httpContext.User);

    public static IReadOnlyList<string> Roles(ClaimsPrincipal? principal) =>
        principal?.FindAll(ClaimTypes.Role).Select(claim => claim.Value).ToList() ?? [];
}
