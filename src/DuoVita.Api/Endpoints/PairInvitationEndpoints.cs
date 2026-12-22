using DuoVita.Api.Auth;
using DuoVita.Application;
using DuoVita.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace DuoVita.Api.Endpoints;

/// <summary>Internal synthetic participant pairing. Raw invitation tokens are returned only at creation.</summary>
public static class PairInvitationEndpoints
{
		public static RouteGroupBuilder MapPairInvitationEndpoints(this RouteGroupBuilder api)
		{
				api.MapPost("/pair-invitations", async (
						[FromBody] PairInvitationCreateRequest request,
						PairInvitationService invitations,
						HttpContext httpContext,
						CancellationToken cancellationToken) =>
				{
						var created = await invitations.CreateAsync(
								SessionContextFactory.Create(httpContext),
								new CreatePairInvitationRequest(
										request.InviteeUserName,
										request.AdultConfirmed,
										request.PrivacyAcknowledged,
										request.PrivacyVersion,
										request.Locale),
								cancellationToken);

						return TypedResults.Json(new PairInvitationCreateView(
								created.InvitationId,
								created.Token,
								created.InviteeUserName,
								created.InviteeDisplayNameRu,
								created.InviteeDisplayNameEn,
								created.ExpiresAtUtc,
								created.Status), statusCode: StatusCodes.Status201Created);
				})
				.RequireAuthorization()
				.WithTags("pair-invitations")
				.Produces<PairInvitationCreateView>(StatusCodes.Status201Created)
				.Produces<ProblemDetails>(StatusCodes.Status400BadRequest)
				.Produces<ProblemDetails>(StatusCodes.Status401Unauthorized)
				.Produces<ProblemDetails>(StatusCodes.Status403Forbidden)
				.Produces<ProblemDetails>(StatusCodes.Status409Conflict);

				api.MapPost("/pair-invitations/{invitationId:guid}/accept", async (
						Guid invitationId,
						[FromBody] PairInvitationAcceptRequest request,
						PairInvitationService invitations,
						HttpContext httpContext,
						CancellationToken cancellationToken) =>
				{
						var accepted = await invitations.AcceptAsync(
								invitationId,
								SessionContextFactory.Create(httpContext),
								new AcceptPairInvitationRequest(
										request.Token,
										request.AdultConfirmed,
										request.PrivacyAcknowledged,
										request.PrivacyVersion,
										request.Locale),
								cancellationToken);

						return Results.Json(new PairInvitationAcceptView(
								accepted.InvitationId,
								accepted.ChapterId,
								accepted.Status,
								accepted.AcceptedAtUtc));
				})
				.RequireAuthorization()
				.WithTags("pair-invitations")
				.Produces<PairInvitationAcceptView>(StatusCodes.Status200OK)
				.Produces<ProblemDetails>(StatusCodes.Status400BadRequest)
				.Produces<ProblemDetails>(StatusCodes.Status401Unauthorized)
				.Produces<ProblemDetails>(StatusCodes.Status403Forbidden)
				.Produces<ProblemDetails>(StatusCodes.Status404NotFound)
				.Produces<ProblemDetails>(StatusCodes.Status409Conflict);

				api.MapPost("/pair-invitations/{invitationId:guid}/decline", async (
						Guid invitationId,
						PairInvitationService invitations,
						HttpContext httpContext,
						CancellationToken cancellationToken) =>
				{
						await invitations.DeclineAsync(invitationId, SessionContextFactory.Create(httpContext), cancellationToken);
						return Results.NoContent();
				})
				.RequireAuthorization()
				.WithTags("pair-invitations")
				.Produces(StatusCodes.Status204NoContent)
				.Produces<ProblemDetails>(StatusCodes.Status401Unauthorized)
				.Produces<ProblemDetails>(StatusCodes.Status403Forbidden)
				.Produces<ProblemDetails>(StatusCodes.Status404NotFound)
				.Produces<ProblemDetails>(StatusCodes.Status409Conflict);

				api.MapPost("/pair-invitations/{invitationId:guid}/revoke", async (
						Guid invitationId,
						PairInvitationService invitations,
						HttpContext httpContext,
						CancellationToken cancellationToken) =>
				{
						await invitations.RevokeAsync(invitationId, SessionContextFactory.Create(httpContext), cancellationToken);
						return Results.NoContent();
				})
				.RequireAuthorization()
				.WithTags("pair-invitations")
				.Produces(StatusCodes.Status204NoContent)
				.Produces<ProblemDetails>(StatusCodes.Status401Unauthorized)
				.Produces<ProblemDetails>(StatusCodes.Status403Forbidden)
				.Produces<ProblemDetails>(StatusCodes.Status404NotFound)
				.Produces<ProblemDetails>(StatusCodes.Status409Conflict);

				return api;
		}
}
