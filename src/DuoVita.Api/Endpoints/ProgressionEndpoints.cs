using DuoVita.Api.Auth;
using DuoVita.Api.Validation;
using DuoVita.Application;
using DuoVita.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace DuoVita.Api.Endpoints;

/// <summary>
/// #53 progression and reminder endpoints. All reads and writes enforce the same strict
/// membership predicate as the chapter surface (active membership, current consent-v1/privacy-v1,
/// adult confirmation, privacy acknowledgement, participant id, joined-at, not exited); admins
/// never gain pair access. Reminders are in-app only (persisted item + SignalR invalidation); the
/// API returns localization keys.
/// </summary>
public static class ProgressionEndpoints
{
		public static RouteGroupBuilder MapProgressionEndpoints(this RouteGroupBuilder api)
		{
				api.MapGet("/progress", async (
								ProgressionService progressionService,
								HttpContext httpContext,
								CancellationToken cancellationToken) =>
						{
								var session = SessionContextFactory.Create(httpContext);
								var progress = await progressionService.GetProgressAsync(
										session.RequireUserName(),
										cancellationToken);
								return progress is null
										? Results.Problem(
												statusCode: StatusCodes.Status404NotFound,
												title: "Not Found",
												detail: "No live pair chapter was found for this session.")
										: Results.Json(progress);
						})
						.RequireAuthorization()
						.WithTags("progression")
						.Produces<ProgressView>(StatusCodes.Status200OK)
						.Produces<ProblemDetails>(StatusCodes.Status401Unauthorized)
						.Produces<ProblemDetails>(StatusCodes.Status404NotFound);

				api.MapGet("/reminders/settings", async (
								ProgressionService progressionService,
								HttpContext httpContext,
								CancellationToken cancellationToken) =>
						{
								var settings = await progressionService.GetReminderSettingsAsync(
										SessionContextFactory.Create(httpContext).RequireUserName(),
										cancellationToken);
								return Results.Json(ToView(settings));
						})
						.RequireAuthorization()
						.WithTags("reminders")
						.Produces<ReminderSettingsView>(StatusCodes.Status200OK)
						.Produces<ProblemDetails>(StatusCodes.Status401Unauthorized);

				api.MapPut("/reminders/settings", async (
								[FromBody] SaveReminderSettingsRequest request,
								ProgressionService progressionService,
								HttpContext httpContext,
								CancellationToken cancellationToken) =>
						{
								var settings = await progressionService.SaveReminderSettingsAsync(
										SessionContextFactory.Create(httpContext).RequireUserName(),
										request.OptIn,
										request.IanaTimeZone,
										request.QuietStart,
										request.QuietEnd,
										cancellationToken);
								return Results.Json(ToView(settings));
						})
						.RequireAuthorization()
						.WithTags("reminders")
						.AddValidationFilter<SaveReminderSettingsRequest>()
						.Produces<ReminderSettingsView>(StatusCodes.Status200OK)
						.Produces<ProblemDetails>(StatusCodes.Status400BadRequest)
						.Produces<ProblemDetails>(StatusCodes.Status401Unauthorized);

				api.MapGet("/reminders", async (
								ProgressionService progressionService,
								HttpContext httpContext,
								CancellationToken cancellationToken) =>
						{
								var items = await progressionService.ListReminderDeliveriesAsync(
										SessionContextFactory.Create(httpContext).RequireUserName(),
										take: 50,
										cancellationToken);
								return Results.Json(items
										.Select(item => new ReminderItemView(
												item.DeliveryId,
												item.Kind,
												item.MessageKey,
												item.ChapterId,
												item.PendingItemId,
												item.CreatedAtUtc))
										.ToList());
						})
						.RequireAuthorization()
						.WithTags("reminders")
						.Produces<IReadOnlyList<ReminderItemView>>(StatusCodes.Status200OK)
						.Produces<ProblemDetails>(StatusCodes.Status401Unauthorized);

				return api;
		}

		private static ReminderSettingsView ToView(ReminderSettingsRecord settings) => new(
				settings.OptIn,
				settings.IanaTimeZone,
				settings.QuietStartMinutes is null ? null : QuietHours.FormatWallClock(settings.QuietStartMinutes.Value),
				settings.QuietEndMinutes is null ? null : QuietHours.FormatWallClock(settings.QuietEndMinutes.Value),
				settings.CapPerPendingItem);
}
