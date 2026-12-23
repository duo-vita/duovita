using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DuoVita.Api.Auth;
using DuoVita.Application;
using DuoVita.Contracts;
using DuoVita.Domain;
using Microsoft.AspNetCore.Mvc;

namespace DuoVita.Api.Endpoints;

/// <summary>Feature 002 actor-scoped chapter transport. Every mutation is versioned and idempotent.</summary>
public static class ChapterEndpoints
{
		private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

		public static RouteGroupBuilder MapChapterEndpoints(this RouteGroupBuilder api)
		{
				api.MapGet("/chapters/{chapterId}", async (
						string chapterId,
						WorldService worldService,
						HttpContext httpContext,
						CancellationToken cancellationToken) =>
				{
						var read = await worldService.GetChapterAsync<ChapterReadView>(
								chapterId,
								SessionContextFactory.Create(httpContext),
								cancellationToken);
						return Results.Json(ToView(read));
				})
				.RequireAuthorization()
				.WithTags("chapters")
				.Produces<ChapterView>(StatusCodes.Status200OK)
				.Produces<ProblemDetails>(StatusCodes.Status401Unauthorized)
				.Produces<ProblemDetails>(StatusCodes.Status403Forbidden)
				.Produces<ProblemDetails>(StatusCodes.Status404NotFound);

				api.MapPut("/chapters/{chapterId}/wishes", async (
						string chapterId,
						[FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
						[FromBody] SubmitChapterWishesRequest request,
						WorldService worldService,
						HttpContext httpContext,
						CancellationToken cancellationToken) =>
				{
						var version = await worldService.SubmitWishesAsync(
								chapterId,
								request.SelectionIds ?? [],
								request.ReserveBudget,
								ParseReasons(request.Reasons),
								request.ExpectedVersion,
								request.DraftVersion,
								SessionContextFactory.Create(httpContext),
								idempotencyKey,
								cancellationToken);
						return Results.Json(new ChapterMutationView(version));
				})
				.RequireAuthorization()
				.WithTags("chapters")
				.Produces<ChapterMutationView>(StatusCodes.Status200OK)
				.Produces<ProblemDetails>(StatusCodes.Status400BadRequest)
				.Produces<ProblemDetails>(StatusCodes.Status401Unauthorized)
				.Produces<ProblemDetails>(StatusCodes.Status403Forbidden)
				.Produces<ProblemDetails>(StatusCodes.Status404NotFound)
				.Produces<ProblemDetails>(StatusCodes.Status409Conflict);

				api.MapDelete("/chapters/{chapterId}/wishes", async (
						string chapterId,
						[FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
						[FromBody] ChapterVersionRequest request,
						WorldService worldService,
						HttpContext httpContext,
						CancellationToken cancellationToken) =>
				{
						var version = await worldService.WithdrawWishesAsync(
								chapterId,
								request.ExpectedVersion,
								SessionContextFactory.Create(httpContext),
								idempotencyKey,
								cancellationToken);
						return Results.Json(new ChapterMutationView(version));
				})
				.RequireAuthorization()
				.WithTags("chapters")
				.Produces<ChapterMutationView>(StatusCodes.Status200OK)
				.ProducesChapterCommandErrors();

				api.MapPost("/chapters/{chapterId}/proposals", async (
						string chapterId,
						[FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
						[FromBody] ProposeChapterPurchaseRequest request,
						WorldService worldService,
						HttpContext httpContext,
						CancellationToken cancellationToken) =>
				{
						if (request.Quantity != 1)
						{
								throw new DomainException(DomainErrorCode.Validation, "First-home proposals require quantity one.");
						}

						var session = SessionContextFactory.Create(httpContext);
						var proposalId = StableGuid(chapterId, session.RequireUserName(), "proposal", RequireKey(idempotencyKey));
						var version = await worldService.ProposeChapterPurchaseAsync(
								chapterId,
								proposalId,
								request.ItemId,
								request.ExpectedVersion,
								session,
								idempotencyKey,
								cancellationToken);
						return Results.Json(new ChapterMutationView(version), statusCode: StatusCodes.Status201Created);
				})
				.RequireAuthorization()
				.WithTags("chapters")
				.Produces<ChapterMutationView>(StatusCodes.Status201Created)
				.ProducesChapterCommandErrors();

				MapProposalDecision(api, "confirm", (worldService, chapterId, proposalId, expectedVersion, session, key, cancellationToken) =>
						worldService.ConfirmChapterProposalAsync(chapterId, proposalId, expectedVersion, session, key, cancellationToken));
				MapProposalDecision(api, "decline", (worldService, chapterId, proposalId, expectedVersion, session, key, cancellationToken) =>
						worldService.DeclineChapterProposalAsync(chapterId, proposalId, expectedVersion, session, key, cancellationToken));
				MapProposalDecision(api, "withdraw", (worldService, chapterId, proposalId, expectedVersion, session, key, cancellationToken) =>
						worldService.WithdrawChapterProposalAsync(chapterId, proposalId, expectedVersion, session, key, cancellationToken));
				MapProposalDecision(api, "suggest-alternative", (worldService, chapterId, proposalId, expectedVersion, session, key, cancellationToken) =>
						worldService.SuggestChapterAlternativeAsync(chapterId, proposalId, expectedVersion, session, key, cancellationToken));

				api.MapPost("/chapters/{chapterId}/finish/request", async (
						string chapterId,
						[FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
						[FromBody] ChapterVersionRequest request,
						WorldService worldService,
						HttpContext httpContext,
						CancellationToken cancellationToken) =>
				{
						var session = SessionContextFactory.Create(httpContext);
						var finishRequestId = StableGuid(chapterId, session.RequireUserName(), "finish-request", RequireKey(idempotencyKey));
						var version = await worldService.RequestChapterFinishAsync(
								chapterId,
								finishRequestId,
								request.ExpectedVersion,
								session,
								idempotencyKey,
								cancellationToken);
						return Results.Json(new ChapterMutationView(version), statusCode: StatusCodes.Status201Created);
				})
				.RequireAuthorization()
				.WithTags("chapters")
				.Produces<ChapterMutationView>(StatusCodes.Status201Created)
				.ProducesChapterCommandErrors();

				api.MapPost("/chapters/{chapterId}/finish/agree", async (
						string chapterId,
						[FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
						[FromBody] ChapterVersionRequest request,
						WorldService worldService,
						HttpContext httpContext,
						CancellationToken cancellationToken) =>
				{
						var session = SessionContextFactory.Create(httpContext);
						var finishRequestId = await RequireFinishRequestIdAsync(worldService, chapterId, session, cancellationToken);
						var version = await worldService.AgreeChapterFinishAsync(
								chapterId,
								finishRequestId,
								request.ExpectedVersion,
								session,
								idempotencyKey,
								cancellationToken);
						return Results.Json(new ChapterMutationView(version));
				})
				.RequireAuthorization()
				.WithTags("chapters")
				.Produces<ChapterMutationView>(StatusCodes.Status200OK)
				.ProducesChapterCommandErrors();

				api.MapDelete("/chapters/{chapterId}/finish", async (
						string chapterId,
						[FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
						[FromBody] ChapterVersionRequest request,
						WorldService worldService,
						HttpContext httpContext,
						CancellationToken cancellationToken) =>
				{
						var session = SessionContextFactory.Create(httpContext);
						var finishRequestId = await RequireFinishRequestIdAsync(worldService, chapterId, session, cancellationToken);
						var version = await worldService.WithdrawChapterFinishAsync(
								chapterId,
								finishRequestId,
								request.ExpectedVersion,
								session,
								idempotencyKey,
								cancellationToken);
						return Results.Json(new ChapterMutationView(version));
				})
				.RequireAuthorization()
				.WithTags("chapters")
				.Produces<ChapterMutationView>(StatusCodes.Status200OK)
				.ProducesChapterCommandErrors();

				api.MapPost("/chapters/{chapterId}/exit", async (
						string chapterId,
						[FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
						[FromBody] ChapterVersionRequest request,
						WorldService worldService,
						HttpContext httpContext,
						CancellationToken cancellationToken) =>
				{
						var version = await worldService.ExitChapterAsync(
								chapterId,
								request.ExpectedVersion,
								SessionContextFactory.Create(httpContext),
								idempotencyKey,
								cancellationToken);
						return Results.Json(new ChapterMutationView(version));
				})
				.RequireAuthorization()
				.WithTags("chapters")
				.Produces<ChapterMutationView>(StatusCodes.Status200OK)
				.ProducesChapterCommandErrors();

				api.MapPost("/chapters/{chapterId}/block", async (
						string chapterId,
						[FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
						[FromBody] ChapterVersionRequest request,
						WorldService worldService,
						HttpContext httpContext,
						CancellationToken cancellationToken) =>
				{
						var version = await worldService.BlockChapterAsync(
								chapterId,
								request.ExpectedVersion,
								SessionContextFactory.Create(httpContext),
								idempotencyKey,
								cancellationToken);
						return Results.Json(new ChapterMutationView(version));
				})
				.RequireAuthorization()
				.WithTags("chapters")
				.Produces<ChapterMutationView>(StatusCodes.Status200OK)
				.ProducesChapterCommandErrors();

				api.MapPost("/chapters/{chapterId}/messages", async (
						string chapterId,
						[FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
						[FromBody] SendChapterMessageRequest request,
						WorldService worldService,
						HttpContext httpContext,
						CancellationToken cancellationToken) =>
				{
						var message = await worldService.SendChapterMessageAsync(
								chapterId,
								request.Body,
								SessionContextFactory.Create(httpContext),
								idempotencyKey,
								cancellationToken);
						return Results.Json(message, statusCode: StatusCodes.Status201Created);
				})
				.RequireAuthorization()
				.WithTags("chapters")
				.Produces<ChapterMessageView>(StatusCodes.Status201Created)
				.Produces<ProblemDetails>(StatusCodes.Status400BadRequest)
				.Produces<ProblemDetails>(StatusCodes.Status401Unauthorized)
				.Produces<ProblemDetails>(StatusCodes.Status403Forbidden)
				.Produces<ProblemDetails>(StatusCodes.Status404NotFound)
				.Produces<ProblemDetails>(StatusCodes.Status409Conflict);

				api.MapGet("/chapters/{chapterId}/messages", async (
						string chapterId,
						[FromQuery] long? afterSeq,
						[FromQuery] int? take,
						WorldService worldService,
						HttpContext httpContext,
						CancellationToken cancellationToken) =>
				{
						var page = await worldService.ListChapterMessagesAsync(
								chapterId,
								afterSeq ?? 0,
								take ?? 100,
								SessionContextFactory.Create(httpContext),
								cancellationToken);
						// Outsiders, stale-consent members, exited and blocked participants all receive the
						// same definitive 403: no information about chapter state is revealed.
						return page is null
								? Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Forbidden", detail: "Chapter communication is not available.")
								: Results.Json(page);
				})
				.RequireAuthorization()
				.WithTags("chapters")
				.Produces<ChapterMessagesView>(StatusCodes.Status200OK)
				.Produces<ProblemDetails>(StatusCodes.Status401Unauthorized)
				.Produces<ProblemDetails>(StatusCodes.Status403Forbidden)
				.Produces<ProblemDetails>(StatusCodes.Status404NotFound);

				api.MapPost("/chapters/{chapterId}/reports", async (
						string chapterId,
						[FromBody] FileChapterReportRequest request,
						ChapterReportService reports,
						HttpContext httpContext,
						CancellationToken cancellationToken) =>
				{
						var ack = await reports.FileAsync(
								chapterId,
								request.ReasonCode,
								request.MessageIds,
								SessionContextFactory.Create(httpContext),
								cancellationToken);
						return Results.Json(ack, statusCode: StatusCodes.Status201Created);
				})
				.RequireAuthorization()
				.WithTags("chapters")
				.Produces<ChapterReportAckView>(StatusCodes.Status201Created)
				.Produces<ProblemDetails>(StatusCodes.Status400BadRequest)
				.Produces<ProblemDetails>(StatusCodes.Status401Unauthorized)
				.Produces<ProblemDetails>(StatusCodes.Status403Forbidden)
				.Produces<ProblemDetails>(StatusCodes.Status404NotFound)
				.Produces<ProblemDetails>(StatusCodes.Status409Conflict);

				api.MapPut("/chapters/{chapterId}/feedback", async (
						string chapterId,
						[FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
						[FromBody] SubmitChapterFeedbackRequest request,
						WorldService worldService,
						HttpContext httpContext,
						CancellationToken cancellationToken) =>
				{
						// #54 (FR-301/302): optional, private, non-blocking. The ack echoes only the
						// caller's own answer state; no endpoint ever returns the partner's answer.
						var ack = await worldService.SubmitChapterFeedbackAsync(
								chapterId,
								request.Choice,
								SessionContextFactory.Create(httpContext),
								idempotencyKey,
								cancellationToken);
						return Results.Json(ack);
				})
				.RequireAuthorization()
				.WithTags("chapters")
				.Produces<ChapterFeedbackAckView>(StatusCodes.Status200OK)
				.Produces<ProblemDetails>(StatusCodes.Status400BadRequest)
				.Produces<ProblemDetails>(StatusCodes.Status401Unauthorized)
				.Produces<ProblemDetails>(StatusCodes.Status403Forbidden)
				.Produces<ProblemDetails>(StatusCodes.Status404NotFound)
				.Produces<ProblemDetails>(StatusCodes.Status409Conflict);

				return api;
		}

		private static void MapProposalDecision(
				RouteGroupBuilder api,
				string decision,
				Func<WorldService, string, Guid, long, SessionContext, string?, CancellationToken, Task<long>> execute)
		{
				api.MapPost($"/chapters/{{chapterId}}/proposals/{{proposalId:guid}}/{decision}", async (
						string chapterId,
						Guid proposalId,
						[FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
						[FromBody] ChapterVersionRequest request,
						WorldService worldService,
						HttpContext httpContext,
						CancellationToken cancellationToken) =>
				{
						var version = await execute(
								worldService,
								chapterId,
								proposalId,
								request.ExpectedVersion,
								SessionContextFactory.Create(httpContext),
								idempotencyKey,
								cancellationToken);
						return Results.Json(new ChapterMutationView(version));
				})
				.RequireAuthorization()
				.WithTags("chapters")
				.Produces<ChapterMutationView>(StatusCodes.Status200OK)
				.ProducesChapterCommandErrors();
		}

		private static RouteHandlerBuilder ProducesChapterCommandErrors(this RouteHandlerBuilder builder) => builder
				.Produces<ProblemDetails>(StatusCodes.Status400BadRequest)
				.Produces<ProblemDetails>(StatusCodes.Status401Unauthorized)
				.Produces<ProblemDetails>(StatusCodes.Status403Forbidden)
				.Produces<ProblemDetails>(StatusCodes.Status404NotFound)
				.Produces<ProblemDetails>(StatusCodes.Status409Conflict);

		private static async Task<Guid> RequireFinishRequestIdAsync(
				WorldService worldService,
				string chapterId,
				SessionContext session,
				CancellationToken cancellationToken)
		{
				var chapter = await worldService.GetChapterAsync<ChapterReadView>(chapterId, session, cancellationToken);
				return chapter.FinishRequest?.FinishRequestId
						?? throw new DomainException(DomainErrorCode.Conflict, "The chapter has no current finish request.");
		}

		private static ChapterView ToView(ChapterReadView read)
		{
				var catalog = ParseCatalog(read.ScenarioSnapshotJson);
				return new ChapterView(
						read.ChapterId,
						read.ScenarioDefinitionId,
						read.ScenarioDefinitionVersion,
						read.ScenarioSnapshotHash,
						read.Version,
						read.Lifecycle,
						read.Balance,
						read.Currency,
						read.CreatedAtUtc,
						read.CompletedAtUtc,
						read.EndedAtUtc,
						new ChapterActorView(
								read.Self.UserName,
								read.Self.ParticipantId,
								read.Self.Wish is null ? null : ToWishView(read.Self.Wish),
								ValidActions(read)),
						read.Partner is null
								? null
								: new ChapterPartnerView(
										read.Partner.UserName,
										read.Partner.ParticipantId,
										read.Partner.WishStatus,
										read.Partner.HasSubmittedWishes),
						read.Participants.Select(participant => new ChapterParticipantDetailView(
								participant.UserName,
								participant.ParticipantId,
								participant.DisplayName,
								participant.Order)).ToList(),
						read.Inventory,
						catalog,
						read.RevealedWishes.Select(ToWishView).ToList(),
						read.Proposals.Select(proposal => new ChapterProposalView(
								proposal.ProposalId,
								proposal.ItemId,
								proposal.Quantity,
								proposal.UnitPrice,
								proposal.TotalCost,
								proposal.ProposedBy,
								proposal.ExpectedWorldVersion,
								proposal.Status,
								proposal.ResolvedBy,
								proposal.CreatedAtUtc,
								proposal.ResolvedAtUtc)).ToList(),
						read.FinishRequest is null
								? null
								: new ChapterFinishRequestView(
										read.FinishRequest.FinishRequestId,
										read.FinishRequest.RecapVersion,
										read.FinishRequest.RecapHash,
										read.FinishRequest.RequestedByParticipantId,
										read.FinishRequest.SecondAgreedByParticipantId,
										read.FinishRequest.Status,
										read.FinishRequest.RequestedAtUtc,
										read.FinishRequest.ResolvedAtUtc),
						read.Keepsake is null
								? null
								: new ChapterKeepsakeView(
										read.Keepsake.KeepsakeId,
										read.Keepsake.FinalVersion,
										read.Keepsake.FinalStateHash,
										read.Keepsake.Balance,
										read.Keepsake.Inventory,
										read.Keepsake.Title,
										read.Keepsake.ThumbnailReference,
										read.Keepsake.CreatedAtUtc));
		}

		private static ChapterWishView ToWishView(ChapterWishReadView wish) => new(
				wish.ParticipantId,
				wish.SelectionIds,
				wish.ReserveBudget,
				wish.Reasons,
				wish.Status,
				wish.DraftVersion,
				wish.SubmittedAtUtc,
				wish.RevealedAtUtc);

		private static List<string> ValidActions(ChapterReadView chapter)
		{
				var actions = new List<string>();
				if (chapter.Lifecycle is "completed" or "ended")
				{
						return actions;
				}

				actions.Add(ChapterActionNames.Exit);
				actions.Add(ChapterActionNames.Block);
				var pendingProposal = chapter.Proposals.FirstOrDefault(proposal => proposal.Status == "pending");
				var pendingFinish = chapter.FinishRequest?.Status == "pending";
				if (chapter.Lifecycle is "arrival" or "wishes" && chapter.Self.Wish?.Status != "submitted")
				{
						actions.Add(ChapterActionNames.SubmitWishes);
				}
				else if (chapter.Lifecycle == "wishes" && chapter.Self.Wish?.Status == "submitted")
				{
						actions.Add(ChapterActionNames.WithdrawWishes);
				}
				else if (chapter.Lifecycle == "decisions" && pendingProposal is null && !pendingFinish)
				{
						actions.Add(ChapterActionNames.Propose);
						actions.Add(ChapterActionNames.RequestFinish);
				}

				if (pendingProposal is not null && !pendingFinish)
				{
						if (pendingProposal.ProposedBy == chapter.Self.UserName)
						{
								actions.Add(ChapterActionNames.WithdrawProposal);
						}
						else
						{
								actions.Add(ChapterActionNames.ConfirmProposal);
								actions.Add(ChapterActionNames.DeclineProposal);
								actions.Add(ChapterActionNames.SuggestAlternative);
						}
				}

				if (pendingFinish && chapter.FinishRequest is not null)
				{
						actions.Add(chapter.FinishRequest.RequestedByParticipantId == chapter.Self.ParticipantId
								? ChapterActionNames.WithdrawFinish
								: ChapterActionNames.AgreeFinish);
				}

				return actions;
		}

		private static List<ChapterCatalogItemView> ParseCatalog(string snapshotJson)
		{
				using var document = JsonDocument.Parse(snapshotJson);
				var items = document.RootElement.GetProperty("items")
						.EnumerateArray()
						.Select(ParseCatalogItem)
						.ToList();
				if (document.RootElement.TryGetProperty("reserve", out var reserve))
				{
						items.Add(ParseCatalogItem(reserve));
				}

				return items;
		}

		private static ChapterCatalogItemView ParseCatalogItem(JsonElement item)
		{
				var name = item.GetProperty("name");
				var description = item.GetProperty("description");
				return new ChapterCatalogItemView(
						item.GetProperty("itemId").GetString()!,
						item.GetProperty("price").GetInt64(),
						new LocalizedName(name.GetProperty("ru").GetString()!, name.GetProperty("en").GetString()!),
						new LocalizedName(description.GetProperty("ru").GetString()!, description.GetProperty("en").GetString()!),
						item.TryGetProperty("scenePosition", out var scenePosition) ? scenePosition.GetString() : null,
						item.GetProperty("ordering").GetInt32());
		}

		private static Dictionary<string, WishReason> ParseReasons(
				IReadOnlyDictionary<string, string>? values)
		{
				var reasons = new Dictionary<string, WishReason>(StringComparer.Ordinal);
				foreach (var (itemId, value) in values ?? new Dictionary<string, string>(StringComparer.Ordinal))
				{
						var normalized = value?.Trim().ToLowerInvariant() switch
						{
								"comfort" => WishReason.Comfort,
								"fun-together" => WishReason.FunTogether,
								"practical" => WishReason.Practical,
								"i-like-it" => WishReason.ILikeIt,
								"save-for-later" => WishReason.SaveForLater,
								_ => throw new DomainException(DomainErrorCode.Validation, "Unknown wish reason."),
						};
						reasons[itemId] = normalized;
				}

				return reasons;
		}

		private static string RequireKey(string? idempotencyKey)
		{
				if (string.IsNullOrWhiteSpace(idempotencyKey))
				{
						throw new DomainException(DomainErrorCode.Validation, "Idempotency-Key is required.");
				}

				return idempotencyKey;
		}

		private static Guid StableGuid(params string[] values)
		{
				var hash = SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', values)));
				return new Guid(hash.AsSpan(0, 16));
		}
}
