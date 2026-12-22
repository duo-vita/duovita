using System.Security.Claims;
using DuoVita.Api.Auth;
using DuoVita.Api.Validation;
using DuoVita.Application;
using DuoVita.Contracts;
using DuoVita.Domain;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;

namespace DuoVita.Api.Endpoints;

public static class ApiEndpoints
{
    public static IEndpointRouteBuilder MapApiEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api");

        MapAuth(api);
        MapCatalog(api);
        MapWorlds(api);
        api.MapPairInvitationEndpoints();
        api.MapChapterEndpoints();
        MapAdmin(api);

        return app;
    }

    private static void MapAuth(RouteGroupBuilder api)
    {
        api.MapPost("/auth/login", async (
            [FromBody] LoginRequest request,
            SyntheticUserService users,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var user = await users.RequireAsync(request.UserName, cancellationToken);
            // Same principal shape on every request: OnValidatePrincipal rebuilds it from the directory.
            await httpContext.SignInAsync(CookieAuthenticationSetup.BuildPrincipal(user));
            return Results.NoContent();
        })
        .AllowAnonymous()
        .WithTags("auth")
        .AddValidationFilter<LoginRequest>()
        .Produces(StatusCodes.Status204NoContent)
        .Produces<ProblemDetails>(StatusCodes.Status400BadRequest)
        .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized);

        api.MapPost("/auth/logout", async (HttpContext httpContext) =>
        {
            await httpContext.SignOutAsync();
            return Results.NoContent();
        })
        .AllowAnonymous()
        .WithTags("auth")
        .Produces(StatusCodes.Status204NoContent);

        api.MapGet("/auth/me", (HttpContext httpContext) =>
        {
            var session = SessionContextFactory.Create(httpContext);
            if (!session.IsAuthenticated)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status401Unauthorized,
                    title: "Unauthorized",
                    detail: "A synthetic demo session is required.");
            }

            return Results.Json(new SessionInfo(
                session.UserName!,
                IsAuthenticated: true,
                SessionContextFactory.Roles(httpContext.User)));
        })
        // The contract lets /api/auth/me inherit the global cookieAuth requirement; the explicit 401 above
        // stays as defence in depth for any caller that reaches the handler without a session.
        .RequireAuthorization()
        .WithTags("auth")
        .Produces<SessionInfo>(StatusCodes.Status200OK)
        .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized);
    }

    private static void MapCatalog(RouteGroupBuilder api)
    {
        api.MapGet("/catalog", () => Results.Json(new CatalogResponse(
            Catalog.Items
                .Select(item => new CatalogItemView(
                    item.ItemId,
                    item.Cost,
                    new LocalizedName(item.NameRu, item.NameEn)))
                .ToList())))
        .AllowAnonymous()
        .WithTags("worlds")
        .Produces<CatalogResponse>(StatusCodes.Status200OK);
    }

    private static void MapWorlds(RouteGroupBuilder api)
    {
        api.MapGet("/worlds", async (
            WorldService worldService,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var worlds = await worldService.ListWorldsAsync(
                SessionContextFactory.Create(httpContext),
                cancellationToken);
            return Results.Json(worlds);
        })
        .RequireAuthorization()
        .WithTags("worlds")
        .Produces<IReadOnlyList<WorldView>>(StatusCodes.Status200OK)
        .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized);

        api.MapGet("/worlds/{worldId}", async (
            string worldId,
            WorldService worldService,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var world = await worldService.GetWorldAsync(
                worldId,
                SessionContextFactory.Create(httpContext),
                cancellationToken);
            return Results.Json(world);
        })
        .RequireAuthorization()
        .WithTags("worlds")
        .Produces<WorldView>(StatusCodes.Status200OK)
        .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized)
        .Produces<ProblemDetails>(StatusCodes.Status403Forbidden)
        .Produces<ProblemDetails>(StatusCodes.Status404NotFound);

        api.MapGet("/worlds/{worldId}/purchases", async (
            string worldId,
            WorldService worldService,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var purchases = await worldService.ListPurchasesAsync(
                worldId,
                SessionContextFactory.Create(httpContext),
                cancellationToken);
            return Results.Json(purchases);
        })
        .RequireAuthorization()
        .WithTags("worlds")
        .Produces<IReadOnlyList<PurchaseView>>(StatusCodes.Status200OK)
        .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized)
        .Produces<ProblemDetails>(StatusCodes.Status403Forbidden)
        .Produces<ProblemDetails>(StatusCodes.Status404NotFound);

        api.MapPost("/worlds/{worldId}/purchases", async (
            string worldId,
            [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
            [FromBody] ProposePurchaseRequest request,
            WorldService worldService,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var purchase = await worldService.ProposeAsync(
                worldId,
                request,
                SessionContextFactory.Create(httpContext),
                idempotencyKey,
                cancellationToken);
            return Results.Json(purchase, statusCode: StatusCodes.Status201Created);
        })
        .RequireAuthorization()
        .WithTags("worlds")
        .AddValidationFilter<ProposePurchaseRequest>()
        .Produces<PurchaseView>(StatusCodes.Status201Created)
        .Produces<ProblemDetails>(StatusCodes.Status400BadRequest)
        .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized)
        .Produces<ProblemDetails>(StatusCodes.Status403Forbidden)
        .Produces<ProblemDetails>(StatusCodes.Status404NotFound)
        .Produces<ProblemDetails>(StatusCodes.Status409Conflict);

        api.MapPost("/worlds/{worldId}/purchases/{purchaseId}/confirm", async (
            string worldId,
            Guid purchaseId,
            [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
            [FromBody] ConfirmPurchaseRequest? request,
            WorldService worldService,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var purchase = await worldService.ConfirmAsync(
                worldId,
                purchaseId,
                SessionContextFactory.Create(httpContext),
                idempotencyKey,
                cancellationToken);
            return Results.Json(purchase);
        })
        .RequireAuthorization()
        .WithTags("worlds")
        .Produces<PurchaseView>(StatusCodes.Status200OK)
        .Produces<ProblemDetails>(StatusCodes.Status400BadRequest)
        .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized)
        .Produces<ProblemDetails>(StatusCodes.Status403Forbidden)
        .Produces<ProblemDetails>(StatusCodes.Status404NotFound)
        .Produces<ProblemDetails>(StatusCodes.Status409Conflict);
    }

    private static void MapAdmin(RouteGroupBuilder api)
    {
        api.MapGet("/admin/worlds", async (
            AdminService adminService,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var worlds = await adminService.ListWorldsAsync(
                SessionContextFactory.Create(httpContext),
                cancellationToken);
            return Results.Json(worlds);
        })
        .RequireAuthorization("Admin")
        .WithTags("admin")
        .Produces<IReadOnlyList<AdminWorldView>>(StatusCodes.Status200OK)
        .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized)
        .Produces<ProblemDetails>(StatusCodes.Status403Forbidden);
    }
}
