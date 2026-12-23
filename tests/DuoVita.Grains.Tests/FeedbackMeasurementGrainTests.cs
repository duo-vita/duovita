using DuoVita.Application;
using DuoVita.Contracts;
using DuoVita.GrainInterfaces;
using DuoVita.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Orleans;
using Xunit;

namespace DuoVita.Grains.Tests;

/// <summary>
/// #54 feedback rules enforced by the single durable writer (T004/T007): choice-set validation,
/// skip stores nothing, latest answer wins atomically across ≥ 30 resubmissions (SC-302),
/// key replays collapse, retention close and terminal contact prevention reject (FR-301/302/307).
/// </summary>
public sealed class FeedbackMeasurementGrainTests : IClassFixture<OrleansFixture>
{
		private const string ChapterId = "first-home-alice-bob";

		private readonly OrleansFixture _fixture;

		public FeedbackMeasurementGrainTests(OrleansFixture fixture) => _fixture = fixture;

		private IWorldGrain Grain => _fixture.Cluster.Client.GetGrain<IWorldGrain>(ChapterId);

		[Fact]
		public async Task Feedback_EnforcesChoiceSetSkipAtomicityRetentionAndContactPrevention()
		{
				// Before completion: feedback is rejected even for active members.
				var tooEarly = await Grain.SubmitChapterFeedbackAsync(
						new GrainInterfaces.SubmitChapterFeedbackCommand("alice", "p-alice", ChapterFeedbackChoices.AnotherChapter, NewKey()),
						CancellationToken.None);
				Assert.False(tooEarly.Succeeded);
				Assert.Equal(400, tooEarly.StatusCode);

				// Unknown choices are rejected before anything is persisted.
				foreach (var invalidChoice in new[] { "", "maybe", "ANOTHER_CHAPTER_LATER", "another chapter" })
				{
						var invalid = await Grain.SubmitChapterFeedbackAsync(
								new GrainInterfaces.SubmitChapterFeedbackCommand("alice", "p-alice", invalidChoice, NewKey()),
								CancellationToken.None);
						Assert.False(invalid.Succeeded);
						Assert.Equal(400, invalid.StatusCode);
				}

				await CompleteChapterAsync();

				// Skip is a first-class outcome: success, no answer row, no event.
				var skip = await Grain.SubmitChapterFeedbackAsync(
						new GrainInterfaces.SubmitChapterFeedbackCommand("alice", "p-alice", ChapterFeedbackChoices.Skip, NewKey()),
						CancellationToken.None);
				Assert.True(skip.Succeeded, skip.ErrorMessage);
				Assert.Equal(ChapterFeedbackChoices.Skip, skip.FeedbackChoice);
				Assert.Null(skip.FeedbackSubmittedAtUtcTicks);
				Assert.Equal(0, await ActiveAnswerCountAsync());
				Assert.Equal(0, await EventCountAsync(ProductEventNames.FeedbackSubmitted));

				// Both participants answer; the choices are independent and recorded once each.
				var alice = await Grain.SubmitChapterFeedbackAsync(
						new GrainInterfaces.SubmitChapterFeedbackCommand("alice", "p-alice", ChapterFeedbackChoices.AnotherChapter, NewKey()),
						CancellationToken.None);
				Assert.True(alice.Succeeded, alice.ErrorMessage);
				Assert.False(alice.FeedbackSupersededPrevious!.Value);
				var bob = await Grain.SubmitChapterFeedbackAsync(
						new GrainInterfaces.SubmitChapterFeedbackCommand("bob", "p-bob", ChapterFeedbackChoices.NotNow, NewKey()),
						CancellationToken.None);
				Assert.True(bob.Succeeded, bob.ErrorMessage);
				Assert.Equal(2, await ActiveAnswerCountAsync());

				// ≥ 30 resubmissions: the latest answer wins, exactly one active answer remains (SC-302).
				for (var iteration = 0; iteration < 30; iteration++)
				{
						var choice = iteration % 2 == 0
								? ChapterFeedbackChoices.AnotherChapter
								: ChapterFeedbackChoices.NotNow;
						var resubmitted = await Grain.SubmitChapterFeedbackAsync(
								new GrainInterfaces.SubmitChapterFeedbackCommand("alice", "p-alice", choice, NewKey()),
								CancellationToken.None);
						Assert.True(resubmitted.Succeeded, resubmitted.ErrorMessage);
						Assert.True(resubmitted.FeedbackSupersededPrevious!.Value);
				}

				Assert.Equal(1, await ActiveAnswerCountAsync("alice"));
				Assert.Equal(1, await ActiveAnswerCountAsync("bob"));
				Assert.Equal(ChapterFeedbackChoices.NotNow, await ActiveChoiceAsync("alice"));

				// A retried submission with its original key replays the stored answer: no new row.
				var replayKey = NewKey();
				var first = await Grain.SubmitChapterFeedbackAsync(
						new GrainInterfaces.SubmitChapterFeedbackCommand("alice", "p-alice", ChapterFeedbackChoices.AnotherChapter, replayKey),
						CancellationToken.None);
				Assert.True(first.Succeeded, first.ErrorMessage);
				var replay = await Grain.SubmitChapterFeedbackAsync(
						new GrainInterfaces.SubmitChapterFeedbackCommand("alice", "p-alice", ChapterFeedbackChoices.AnotherChapter, replayKey),
						CancellationToken.None);
				Assert.True(replay.Succeeded, replay.ErrorMessage);
				// The stored timestamp round-trips through PostgreSQL (microsecond precision).
				Assert.True(
								Math.Abs(replay.FeedbackSubmittedAtUtcTicks!.Value - first.FeedbackSubmittedAtUtcTicks!.Value) <= 10,
								"The replay must return the stored submission time, not a new one.");
				Assert.Equal(1, await ActiveAnswerCountAsync("alice"));

				// Outsiders never answer feedback.
				var outsider = await Grain.SubmitChapterFeedbackAsync(
						new GrainInterfaces.SubmitChapterFeedbackCommand("mallory", "p-mallory", ChapterFeedbackChoices.AnotherChapter, NewKey()),
						CancellationToken.None);
				Assert.False(outsider.Succeeded);
				Assert.Equal(403, outsider.StatusCode);

				// Retention close: age the completion beyond the configured window, submission rejects.
				await _fixture.ExecuteAsync(
						"UPDATE \"Worlds\" SET \"CompletedAtUtc\" = now() - interval '31 days' WHERE \"WorldId\" = @world",
						("world", ChapterId));
				var closed = await Grain.SubmitChapterFeedbackAsync(
						new GrainInterfaces.SubmitChapterFeedbackCommand("bob", "p-bob", ChapterFeedbackChoices.AnotherChapter, NewKey()),
						CancellationToken.None);
				Assert.False(closed.Succeeded);
				Assert.Equal(409, closed.StatusCode);

				// Terminal contact prevention closes feedback for both participants.
				await _fixture.ExecuteAsync(
						"UPDATE \"WorldParticipants\" SET \"MembershipStatus\" = 'exited', \"ExitedAtUtc\" = now() WHERE \"WorldId\" = @world AND \"UserName\" = 'bob'",
						("world", ChapterId));
				await _fixture.ExecuteAsync(
						"DELETE FROM \"ChapterKeepsakes\" WHERE \"WorldId\" = @world",
						("world", ChapterId));
				await _fixture.ExecuteAsync(
						"UPDATE \"Worlds\" SET \"Lifecycle\" = 'ended', \"EndedAtUtc\" = now(), \"EndedByParticipantId\" = 'participant-bob', \"CompletedAtUtc\" = NULL WHERE \"WorldId\" = @world",
						("world", ChapterId));
				foreach (var actor in new[] { "alice", "bob" })
				{
						var prevented = await Grain.SubmitChapterFeedbackAsync(
								new GrainInterfaces.SubmitChapterFeedbackCommand(actor, $"p-{actor}", ChapterFeedbackChoices.AnotherChapter, NewKey()),
								CancellationToken.None);
						Assert.True(
								prevented.Succeeded == false && prevented.StatusCode == 403,
								$"expected 403 for {actor}, got {(int)prevented.StatusCode} {prevented.ErrorCode}: {prevented.ErrorMessage}");
				}
		}

		[Fact]
		public async Task Feedback_EventsCarryOnlyPseudonymousApprovedFields()
		{
				// Isolation from the sibling test in this shared fixture database.
				await _fixture.ExecuteAsync(
						"DELETE FROM \"ProductEvents\" WHERE \"ChapterId\" = @world",
						("world", ChapterId));
				await _fixture.ExecuteAsync(
						"DELETE FROM \"ChapterFeedbackAnswers\" WHERE \"ChapterId\" = @world",
						("world", ChapterId));

				await CompleteChapterAsync();
				await Grain.SubmitChapterFeedbackAsync(
						new GrainInterfaces.SubmitChapterFeedbackCommand("alice", "p-alice", ChapterFeedbackChoices.AnotherChapter, NewKey()),
						CancellationToken.None);

				await using var dbContext = CreateContext();
				var answer = await dbContext.ChapterFeedbackAnswers.SingleAsync();
				Assert.DoesNotContain("alice", answer.ParticipantRef, StringComparison.Ordinal);

				var productEvent = await dbContext.ProductEvents.SingleAsync(productEvent =>
						productEvent.EventName == ProductEventNames.FeedbackSubmitted &&
						productEvent.ChapterId == ChapterId);
				Assert.True(ProductEventVocabulary.PayloadIsApproved(
						ProductEventNames.FeedbackSubmitted,
						productEvent.PayloadJson));

				// Value-level privacy: the payload carries exactly the approved structural fields and no
				// identity — "first-home-alice-bob" contains "alice", so compare parsed values.
				using var document = System.Text.Json.JsonDocument.Parse(productEvent.PayloadJson);
				var values = document.RootElement
						.EnumerateObject()
						.Select(property => (property.Name, property.Value.GetString()))
						.ToDictionary(pair => pair.Name, pair => pair.Item2, StringComparer.Ordinal);
				Assert.Equal(
						new Dictionary<string, string?>(StringComparer.Ordinal)
						{
								["chapterId"] = ChapterId,
								["participantRef"] = PseudonymousParticipantRef.For("alice"),
								["choice"] = ChapterFeedbackChoices.AnotherChapter,
						},
						values);
				Assert.Equal(PseudonymousParticipantRef.For("alice"), productEvent.ParticipantRef);
		}

		private async Task CompleteChapterAsync()
		{
				// Reset any earlier lifecycle mutation from previous phases, then play the seeded chapter
				// to a REAL completion through the grain (wishes → reveal → proposal → confirm → finish).
				await _fixture.ExecuteAsync(
						"""
						UPDATE "Worlds"
						SET "Lifecycle" = 'arrival',
								"CompletedAtUtc" = NULL,
								"EndedAtUtc" = NULL,
								"ContactPreventedAtUtc" = NULL
						WHERE "WorldId" = @world
						""",
						("world", ChapterId));
				await _fixture.ExecuteAsync(
						"""
						UPDATE "WorldParticipants"
						SET "MembershipStatus" = 'active',
								"ExitedAtUtc" = NULL,
								"ActiveConsentVersion" = @consent,
								"PrivacyVersion" = @privacy
						WHERE "WorldId" = @world AND "UserName" IN ('alice', 'bob')
						""",
						("consent", PairInvitationService.ActiveConsentVersion),
						("privacy", PairInvitationService.CurrentPrivacyVersion),
						("world", ChapterId));
				// A previously completed chapter keeps its durable artifacts; clear them so the play-through
				// starts from the arrival state the grain expects.
				await _fixture.ExecuteAsync(
						"""
						DELETE FROM "ChapterFinishRequests" WHERE "WorldId" = @world;
						DELETE FROM "ChapterKeepsakes" WHERE "WorldId" = @world;
						DELETE FROM "Purchases" WHERE "WorldId" = @world;
						DELETE FROM "WorldInventory" WHERE "WorldId" = @world;
						DELETE FROM "WorldWishes" WHERE "WorldId" = @world;
						""",
						("world", ChapterId));
				await _fixture.ExecuteAsync(
						"UPDATE \"Worlds\" SET \"Version\" = 1 WHERE \"WorldId\" = @world",
						("world", ChapterId));
				await _fixture.ExecuteAsync(
						"DELETE FROM \"IdempotencyKeys\" WHERE \"WorldId\" = @world",
						("world", ChapterId));

				long version = await VersionAsync();
				var aliceWish = await Grain.SubmitWishesAsync(
						new GrainInterfaces.SubmitWishesCommand(
								"alice",
								["bed"],
								false,
								new Dictionary<string, string>(StringComparer.Ordinal) { ["bed"] = "comfort" },
								1,
								version,
								NewKey()),
						CancellationToken.None);
				Assert.True(aliceWish.Succeeded, aliceWish.ErrorMessage);

				var bobWish = await Grain.SubmitWishesAsync(
						new GrainInterfaces.SubmitWishesCommand(
								"bob", [], true, new Dictionary<string, string>(), 1, version + 1, NewKey()),
						CancellationToken.None);
				Assert.True(bobWish.Succeeded, bobWish.ErrorMessage);

				var proposalId = Guid.NewGuid();
				var proposal = await Grain.ProposeChapterPurchaseAsync(
						new GrainInterfaces.ProposeChapterPurchaseCommand(
								proposalId, "table-kitchen", 1, "alice", version + 2, NewKey()),
						CancellationToken.None);
				Assert.True(proposal.Succeeded, proposal.ErrorMessage);

				var confirm = await Grain.ConfirmChapterPurchaseAsync(
						new GrainInterfaces.ConfirmChapterPurchaseCommand(proposalId, "bob", version + 3, NewKey()),
						CancellationToken.None);
				Assert.True(confirm.Succeeded, confirm.ErrorMessage);

				var finishRequestId = Guid.NewGuid();
				var request = await Grain.RequestFinishAsync(
						new GrainInterfaces.RequestFinishCommand(
								finishRequestId, "alice", version + 3, string.Empty, version + 4, NewKey()),
						CancellationToken.None);
				Assert.True(request.Succeeded, request.ErrorMessage);

				var agree = await Grain.AgreeFinishAsync(
						new GrainInterfaces.AgreeFinishCommand(
								finishRequestId, "bob", version + 3, string.Empty, version + 5, NewKey()),
						CancellationToken.None);
				Assert.True(agree.Succeeded, agree.ErrorMessage);
		}

		private async Task<long> VersionAsync() => Convert.ToInt64(
						await _fixture.ScalarAsync(
								"SELECT \"Version\" FROM \"Worlds\" WHERE \"WorldId\" = @world",
								("world", ChapterId)),
						System.Globalization.CultureInfo.InvariantCulture);

		private async Task<long> ActiveAnswerCountAsync(string? userName = null)
		{
				var participantFilter = userName is null
						? string.Empty
						: " AND \"ParticipantRef\" = @ref";
				return Convert.ToInt64(
						await _fixture.ScalarAsync(
								$"""
								SELECT COUNT(*) FROM "ChapterFeedbackAnswers"
								WHERE "ChapterId" = @world{participantFilter}
									AND "SupersededAtUtc" IS NULL
								""",
								("world", ChapterId),
								("ref", userName is null ? DBNull.Value : PseudonymousParticipantRef.For(userName))),
						System.Globalization.CultureInfo.InvariantCulture);
		}

		private async Task<long> EventCountAsync(string eventName) => Convert.ToInt64(
				await _fixture.ScalarAsync(
						"SELECT COUNT(*) FROM \"ProductEvents\" WHERE \"ChapterId\" = @world AND \"EventName\" = @name",
						("world", ChapterId),
						("name", eventName)),
				System.Globalization.CultureInfo.InvariantCulture);

		private async Task<string?> ActiveChoiceAsync(string userName)
		{
				await using var dbContext = CreateContext();
				var answer = await dbContext.ChapterFeedbackAnswers
						.Where(candidate =>
								candidate.ChapterId == ChapterId &&
								candidate.ParticipantRef == PseudonymousParticipantRef.For(userName) &&
								candidate.SupersededAtUtc == null)
						.SingleOrDefaultAsync();
				return answer?.Choice;
		}

		private static string NewKey() => Guid.NewGuid().ToString("N");

		private DuoVitaDbContext CreateContext() => new(
				new DbContextOptionsBuilder<DuoVitaDbContext>()
						.UseNpgsql(_fixture.ConnectionString, npgsql => npgsql.MigrationsAssembly("DuoVita.Migrations"))
						.Options);
}
