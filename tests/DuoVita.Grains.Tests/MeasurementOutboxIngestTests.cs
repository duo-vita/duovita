using DuoVita.Application;
using DuoVita.GrainInterfaces;
using DuoVita.Infrastructure.Outbox;
using DuoVita.Domain;
using DuoVita.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Orleans;
using Xunit;

namespace DuoVita.Grains.Tests;

/// <summary>
/// #54 outbox-to-vocabulary mapping (T005/T008): existing chapter outbox events map onto the
/// approved vocabulary with pseudonymous references; unmapped types are never emitted; replay and
/// simulated crash/restart cycles keep exactly-once effects (≥ 20 iterations, SC-304).
/// </summary>
public sealed class MeasurementOutboxIngestTests : IClassFixture<OrleansFixture>
{
		private const string WorldId = "demo-world-1";

		private readonly OrleansFixture _fixture;

		public MeasurementOutboxIngestTests(OrleansFixture fixture) => _fixture = fixture;

		private MeasurementStore Store => new(CreateContext());

		private DuoVitaDbContext CreateContext() =>
				new(new DbContextOptionsBuilder<DuoVitaDbContext>()
						.UseNpgsql(_fixture.ConnectionString)
						.Options);

		[Fact]
		public async Task OutboxEvents_MapOntoTheVocabularyWithPseudonymousRefsAndCollapseOnReplay()
		{
				// Drain older unpublished events so this test only sees its own three rows.
				await _fixture.ExecuteAsync("UPDATE \"OutboxEvents\" SET \"PublishedAtUtc\" = now() WHERE \"PublishedAtUtc\" IS NULL");

				var grain = _fixture.Cluster.Client.GetGrain<IWorldGrain>(WorldId);
				var proposal = Guid.NewGuid();
				Assert.True((await grain.ProposeAsync(
						new ProposePurchaseCommand(proposal, Catalog.Groceries, 1, null, "alice", $"ingest-a-{Guid.NewGuid():N}"),
						CancellationToken.None)).Succeeded);
				Assert.True((await grain.ConfirmAsync(
						new ConfirmPurchaseCommand(proposal, "bob", $"ingest-c-{Guid.NewGuid():N}"),
						CancellationToken.None)).Succeeded);

				var store = new OutboxStore(CreateContext());
				var batch = await store.ClaimAsync(10, 5, TimeSpan.Zero, CancellationToken.None);
				var proposed = Assert.Single(batch, record => record.Type == Contracts.WorldEventTypes.PurchaseProposed);
				var confirmed = Assert.Single(batch, record => record.Type == Contracts.WorldEventTypes.PurchaseConfirmed);

				var ingest = new OutboxProductEventIngest(
						Store,
						NullLogger<OutboxProductEventIngest>.Instance);
				Assert.True(await ingest.IngestAsync(proposed, CancellationToken.None));
				Assert.True(await ingest.IngestAsync(confirmed, CancellationToken.None));

				await using (var verify = CreateContext())
				{
						var proposedEvent = await verify.ProductEvents.SingleAsync(productEvent =>
										productEvent.IdempotencyKey == $"outbox:{proposed.EventId}");
						Assert.Equal(ProductEventNames.PurchaseProposed, proposedEvent.EventName);
						Assert.Equal(WorldId, proposedEvent.ChapterId);
						Assert.Equal(PseudonymousParticipantRef.For("alice"), proposedEvent.ParticipantRef);
						Assert.DoesNotContain("alice", proposedEvent.ParticipantRef, StringComparison.Ordinal);
						Assert.Equal(
								DateOnly.FromDateTime(proposed.OccurredAtUtc.UtcDateTime),
								proposedEvent.OccurredDayUtc);

						var confirmedEvent = await verify.ProductEvents.SingleAsync(productEvent =>
										productEvent.IdempotencyKey == $"outbox:{confirmed.EventId}");
						Assert.Equal(ProductEventNames.PurchaseConfirmed, confirmedEvent.EventName);
						Assert.Equal(PseudonymousParticipantRef.For("bob"), confirmedEvent.ParticipantRef);
				}

				// Unmapped outbox types (invalidations, message notifications) are never emitted.
				var unmapped = new OutboxEventRecord(
						Guid.NewGuid(),
						WorldId,
						Contracts.ChapterEventTypes.ChapterMessagePosted,
						"{}",
						DateTimeOffset.UtcNow);
				Assert.False(await ingest.IngestAsync(unmapped, CancellationToken.None));
				Assert.Equal(0, await CountEventsAsync($"outbox:{unmapped.EventId}"));

				// Crash/replay: ≥ 20 ingest cycles of the same rows keep exactly-once storage (SC-304).
				for (var iteration = 0; iteration < 25; iteration++)
				{
						await ingest.IngestAsync(proposed, CancellationToken.None);
						await ingest.IngestAsync(confirmed, CancellationToken.None);
				}

				Assert.Equal(1, await CountEventsAsync($"outbox:{proposed.EventId}"));
				Assert.Equal(1, await CountEventsAsync($"outbox:{confirmed.EventId}"));

				// Storage is marked published so competing relays never reprocess these rows.
				await store.MarkPublishedAsync(proposed.EventId, CancellationToken.None);
				await store.MarkPublishedAsync(confirmed.EventId, CancellationToken.None);
		}

		[Fact]
		public async Task ChapterCommands_CarryThePseudonymousActorIntoParticipantEvents()
		{
				// The seeded fixture chapter is played through the grain so the outbox rows are exactly the
				// production chapter-command rows (invalidation shape + pseudonymous actorRef).
				const string chapterId = "first-home-alice-bob";
				await _fixture.ExecuteAsync("UPDATE \"OutboxEvents\" SET \"PublishedAtUtc\" = now() WHERE \"PublishedAtUtc\" IS NULL");
				var grain = _fixture.Cluster.Client.GetGrain<IWorldGrain>(chapterId);

				var version = await VersionAsync(chapterId);
				Assert.True((await grain.SubmitWishesAsync(
						new GrainInterfaces.SubmitWishesCommand(
								"alice",
								["bed"],
								false,
								new Dictionary<string, string>(StringComparer.Ordinal) { ["bed"] = "comfort" },
								1,
								version,
								$"ingest-wish-a-{Guid.NewGuid():N}"),
						CancellationToken.None)).Succeeded);
				Assert.True((await grain.SubmitWishesAsync(
						new GrainInterfaces.SubmitWishesCommand(
								"bob", [], true, new Dictionary<string, string>(), 1, version + 1, $"ingest-wish-b-{Guid.NewGuid():N}"),
						CancellationToken.None)).Succeeded);

				var proposalId = Guid.NewGuid();
				Assert.True((await grain.ProposeChapterPurchaseAsync(
						new GrainInterfaces.ProposeChapterPurchaseCommand(
								proposalId, "table-kitchen", 1, "alice", version + 2, $"ingest-prop-{Guid.NewGuid():N}"),
						CancellationToken.None)).Succeeded);
				Assert.True((await grain.ConfirmChapterPurchaseAsync(
						new GrainInterfaces.ConfirmChapterPurchaseCommand(proposalId, "bob", version + 3, $"ingest-conf-{Guid.NewGuid():N}"),
						CancellationToken.None)).Succeeded);

				var finishRequestId = Guid.NewGuid();
				Assert.True((await grain.RequestFinishAsync(
						new GrainInterfaces.RequestFinishCommand(
								finishRequestId, "alice", version + 3, string.Empty, version + 4, $"ingest-fin-{Guid.NewGuid():N}"),
						CancellationToken.None)).Succeeded);
				Assert.True((await grain.AgreeFinishAsync(
						new GrainInterfaces.AgreeFinishCommand(
								finishRequestId, "bob", version + 3, string.Empty, version + 5, $"ingest-agree-{Guid.NewGuid():N}"),
						CancellationToken.None)).Succeeded);

				var store = new OutboxStore(CreateContext());
				var batch = await store.ClaimAsync(20, 5, TimeSpan.Zero, CancellationToken.None);
				var ingest = new OutboxProductEventIngest(
						Store,
						NullLogger<OutboxProductEventIngest>.Instance);
				foreach (var record in batch)
				{
						await ingest.IngestAsync(record, CancellationToken.None);
				}

				var aliceRef = PseudonymousParticipantRef.For("alice");
				var bobRef = PseudonymousParticipantRef.For("bob");
				await using (var verify = CreateContext())
				{
						var events = await verify.ProductEvents
								.Where(productEvent => productEvent.ChapterId == chapterId)
								.ToListAsync();

						// Participant-level vocabulary events carry the acting participant's pseudonymous ref.
						// Bob's second wish submit is the mutual-reveal moment: the grain emits that row as
						// wishes_revealed (pair-level), so exactly one wish_submitted row exists.
						var aliceWish = Assert.Single(events, productEvent =>
								productEvent.EventName == ProductEventNames.WishSubmitted &&
								productEvent.ParticipantRef == aliceRef);
						Assert.Equal([.. new[] { "chapterId", "participantRef" }.Order()], JsonFields(aliceWish.PayloadJson));

						var wishesRevealed = Assert.Single(events, productEvent =>
								productEvent.EventName == ProductEventNames.WishesRevealed);
						Assert.Null(wishesRevealed.ParticipantRef);
						Assert.Equal(aliceWish.OccurredDayUtc, wishesRevealed.OccurredDayUtc);

						var completionRequest = Assert.Single(events, productEvent =>
								productEvent.EventName == ProductEventNames.CompletionRequested);
						Assert.Equal(aliceRef, completionRequest.ParticipantRef);

						var proposed = Assert.Single(events, productEvent =>
								productEvent.EventName == ProductEventNames.PurchaseProposed);
						Assert.Equal(aliceRef, proposed.ParticipantRef);
						var confirmed = Assert.Single(events, productEvent =>
								productEvent.EventName == ProductEventNames.PurchaseConfirmed);
						Assert.Equal(bobRef, confirmed.ParticipantRef);

						// Pair-level events keep no participant reference (allow-list enforced).
						Assert.All(events.Where(productEvent =>
										productEvent.EventName is ProductEventNames.ChapterCompleted or ProductEventNames.WishesRevealed),
								productEvent => Assert.Null(productEvent.ParticipantRef));

						// Every stored payload stays inside the approved allow-list; no identity anywhere.
						// Value-level check: the chapter id itself contains "alice", so compare parsed
						// values instead of substrings.
						Assert.All(events, productEvent =>
								Assert.True(ProductEventVocabulary.PayloadIsApproved(productEvent.EventName, productEvent.PayloadJson)));
						Assert.All(events, productEvent =>
						{
								using var document = System.Text.Json.JsonDocument.Parse(productEvent.PayloadJson);
								Assert.All(document.RootElement.EnumerateObject().ToList(), property =>
								{
										var value = property.Value.GetString();
										Assert.NotEqual("alice", value);
										Assert.NotEqual("bob", value);
										Assert.True(
												value == chapterId ||
												IsPseudonymous(value) ||
												value is ProductEventNames.ChapterCreated or ProductEventNames.WishSubmitted,
												$"unexpected payload value '{value}' in {productEvent.EventName}");
								});
						});
				}

				foreach (var record in batch)
				{
						await store.MarkPublishedAsync(record.EventId, CancellationToken.None);
				}
		}

		private static bool IsPseudonymous(string? value) =>
				value is { Length: 32 } && value.All(char.IsAsciiHexDigit);

		private static List<string> JsonFields(string payloadJson)
		{
				using var document = System.Text.Json.JsonDocument.Parse(payloadJson);
				return document.RootElement.EnumerateObject().Select(property => property.Name).Order().ToList();
		}

		private async Task<long> VersionAsync(string worldId) => Convert.ToInt64(
				await _fixture.ScalarAsync(
						"SELECT \"Version\" FROM \"Worlds\" WHERE \"WorldId\" = @world",
						("world", worldId)),
				System.Globalization.CultureInfo.InvariantCulture);

		[Fact]
		public async Task ChapterEvents_AreOrderedPerChapterAtDayGranularity()
		{
				var now = DateTimeOffset.UtcNow;
				var chapterId = $"ingest-order-{Guid.NewGuid():N}";
				var store = CreateContext();
				var names = new[]
				{
						ProductEventNames.ChapterCreated,
						ProductEventNames.WishSubmitted,
						ProductEventNames.WishesRevealed,
						ProductEventNames.CompletionRequested,
						ProductEventNames.ChapterCompleted,
				};
				for (var index = 0; index < names.Length; index++)
				{
						await Store.RecordEventAsync(
								new ProductEventDraft(
										Guid.NewGuid(),
										$"order:{chapterId}:{index}",
										chapterId,
										names[index],
										null,
										now.AddSeconds(index),
										ProductEventVocabulary.SerializePayload(
												names[index],
												new Dictionary<string, string>(StringComparer.Ordinal) { ["chapterId"] = chapterId })),
								CancellationToken.None);
				}

				await using var verify = CreateContext();
				var rows = await verify.ProductEvents
						.Where(productEvent => productEvent.ChapterId == chapterId)
						.OrderBy(productEvent => productEvent.OccurredAtUtc)
						.ToListAsync();
				Assert.Equal(names, rows.Select(row => row.EventName));

				// Day granularity: the report groups by OccurredDayUtc only — no finer timestamps exist
				// on the aggregation path.
				var data = await Store.LoadPilotReportAsync(
						DateOnly.FromDateTime(now.UtcDateTime).AddDays(-1),
						DateOnly.FromDateTime(now.UtcDateTime).AddDays(1),
						CancellationToken.None);
				Assert.Contains(
						(ProductEventNames.ChapterCompleted, DateOnly.FromDateTime(now.UtcDateTime), 1),
						data.EventCounts);
		}

		private async Task<long> CountEventsAsync(string idempotencyKey)
		{
				await using var dbContext = CreateContext();
				return await dbContext.ProductEvents
						.CountAsync(productEvent => productEvent.IdempotencyKey == idempotencyKey);
		}
}
