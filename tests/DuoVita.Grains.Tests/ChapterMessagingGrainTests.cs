using DuoVita.Application;
using DuoVita.GrainInterfaces;
using DuoVita.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Orleans;
using Xunit;

namespace DuoVita.Grains.Tests;

/// <summary>
/// Feature #52 grain behavior (T003): ordering, validation, deterministic safety filters,
/// membership/consent 403 parity, replay idempotency. One scenario method because the seeded
/// chapter state is mutated along the way.
/// </summary>
public sealed class ChapterMessagingGrainTests : IClassFixture<OrleansFixture>
{
		private const string ChapterId = "first-home-alice-bob";

		private readonly OrleansFixture _fixture;

		public ChapterMessagingGrainTests(OrleansFixture fixture) => _fixture = fixture;

		private IWorldGrain Grain => _fixture.Cluster.Client.GetGrain<IWorldGrain>(ChapterId);

		[Fact]
		public async Task Messages_EnforceOrderingValidationFiltersAndAccessParity()
		{
				// Outsider parity: a non-member is rejected before anything is persisted.
				var outsider = await Grain.SendChapterMessageAsync(
						new GrainInterfaces.SendChapterMessageCommand("mallory", "hello there", "msg-outsider-" + NewKey()),
						CancellationToken.None);
				Assert.False(outsider.Succeeded);
				Assert.Equal(403, outsider.StatusCode);
				Assert.Equal(0, await MessageCountAsync());

				// Authoritative ordering: seq is monotonic per chapter, assigned by the grain.
				var firstKey = "msg-first-" + NewKey();
				var first = await Grain.SendChapterMessageAsync(
						new GrainInterfaces.SendChapterMessageCommand("alice", "Привет! Как прошла неделя?", firstKey),
						CancellationToken.None);
				Assert.True(first.Succeeded, first.ErrorMessage);
				Assert.Equal(201, first.StatusCode);
				Assert.Equal(1, first.Seq);

				var second = await Grain.SendChapterMessageAsync(
						new GrainInterfaces.SendChapterMessageCommand("bob", "Привет! Отлично, а у тебя?", "msg-second-" + NewKey()),
						CancellationToken.None);
				Assert.True(second.Succeeded, second.ErrorMessage);
				Assert.Equal(2, second.Seq);

				// History reconstructs from server state, ordered by seq (FR-104).
				var readModel = new WorldReadModel(CreateContext());
				var page = await readModel.ListChapterMessagesAsync(ChapterId, "alice", 0, 100, CancellationToken.None);
				Assert.NotNull(page);
				Assert.Equal(2, page!.LatestSeq);
				Assert.Equal([1L, 2L], page.Messages.Select(message => message.Seq).ToArray());
				Assert.Equal(["alice", "bob"], page.Messages.Select(message => message.SenderUserName).ToArray());

				// Paging by seq returns only newer messages.
				var newer = await readModel.ListChapterMessagesAsync(ChapterId, "bob", 1, 100, CancellationToken.None);
				var newerMessage = Assert.Single(newer!.Messages);
				Assert.Equal(2, newerMessage.Seq);
				Assert.Equal("bob", newerMessage.SenderUserName);

				// Legitimate replay: same participant, identical body, same key — same seq, no new write.
				var replay = await Grain.SendChapterMessageAsync(
						new GrainInterfaces.SendChapterMessageCommand("alice", "Привет! Как прошла неделя?", firstKey),
						CancellationToken.None);
				Assert.True(replay.Succeeded, replay.ErrorMessage);
				Assert.Equal(1, replay.Seq);
				Assert.Equal(2, await MessageCountAsync());

				// Same key with a different body is a different request: definitive conflict.
				var keyAbuse = await Grain.SendChapterMessageAsync(
						new GrainInterfaces.SendChapterMessageCommand("alice", "Другой текст", firstKey),
						CancellationToken.None);
				Assert.False(keyAbuse.Succeeded);
				Assert.Equal(409, keyAbuse.StatusCode);

				// Validation (FR-102): empty, whitespace-only and over-limit bodies are rejected.
				foreach (var body in new[] { "", "   ", new string('a', 601) })
				{
						var invalid = await Grain.SendChapterMessageAsync(
								new GrainInterfaces.SendChapterMessageCommand("alice", body, "msg-invalid-" + NewKey()),
								CancellationToken.None);
						Assert.False(invalid.Succeeded);
						Assert.Equal(400, invalid.StatusCode);
						Assert.Equal("validation", invalid.ErrorCode);
				}

				Assert.Equal(2, await MessageCountAsync());

				// Exactly 600 characters is accepted (FR-102).
				var max = await Grain.SendChapterMessageAsync(
						new GrainInterfaces.SendChapterMessageCommand("alice", new string('b', 600), "msg-max-" + NewKey()),
						CancellationToken.None);
				Assert.True(max.Succeeded, max.ErrorMessage);
				Assert.Equal(3, max.Seq);

				// Deterministic safety filters (FR-103): each approved class is rejected, nothing persists
				// and the stable pattern id is part of the response reason.
				var filterCases = new (string Body, string PatternId)[]
				{
						("Она сказала, что ей fifteen и хочет sexual чат", ChapterCommunicationOptions.MinorSexualContentPatternId),
						("I will kill you", ChapterCommunicationOptions.ViolenceThreatPatternId),
						("Send me your phone number please", ChapterCommunicationOptions.DoxxingPatternId),
						("Заходи на t.me/free-money канал", ChapterCommunicationOptions.SpamScamPatternId),
				};
				foreach (var (body, patternId) in filterCases)
				{
						var rejected = await Grain.SendChapterMessageAsync(
								new GrainInterfaces.SendChapterMessageCommand("bob", body, "msg-filter-" + NewKey()),
								CancellationToken.None);
						Assert.False(rejected.Succeeded);
						Assert.Equal(400, rejected.StatusCode);
						Assert.Contains(patternId, rejected.ErrorMessage, StringComparison.Ordinal);
				}

				Assert.Equal(3, await MessageCountAsync());

				// Stale-consent and stale-privacy parity: the sender is rejected like an outsider (FR-101).
				await _fixture.ExecuteAsync(
						"UPDATE \"WorldParticipants\" SET \"ActiveConsentVersion\" = @stale WHERE \"WorldId\" = @world AND \"UserName\" = @user",
						("stale", "consent-stale"),
						("world", ChapterId),
						("user", "bob"));
				var staleConsent = await Grain.SendChapterMessageAsync(
						new GrainInterfaces.SendChapterMessageCommand("bob", "Ещё одно сообщение", "msg-stale-" + NewKey()),
						CancellationToken.None);
				Assert.False(staleConsent.Succeeded);
				Assert.Equal(403, staleConsent.StatusCode);
				Assert.Null(await readModel.ListChapterMessagesAsync(ChapterId, "bob", 0, 100, CancellationToken.None));

				await _fixture.ExecuteAsync(
						"UPDATE \"WorldParticipants\" SET \"ActiveConsentVersion\" = @current, \"PrivacyVersion\" = @stale WHERE \"WorldId\" = @world AND \"UserName\" = @user",
						("current", PairInvitationService.ActiveConsentVersion),
						("stale", "privacy-stale"),
						("world", ChapterId),
						("user", "bob"));
				var stalePrivacy = await Grain.SendChapterMessageAsync(
						new GrainInterfaces.SendChapterMessageCommand("bob", "Ещё одно сообщение", "msg-stale-2-" + NewKey()),
						CancellationToken.None);
				Assert.False(stalePrivacy.Succeeded);
				Assert.Equal(403, stalePrivacy.StatusCode);

				await _fixture.ExecuteAsync(
						"UPDATE \"WorldParticipants\" SET \"PrivacyVersion\" = @current WHERE \"WorldId\" = @world AND \"UserName\" = @user",
						("current", PairInvitationService.CurrentPrivacyVersion),
						("world", ChapterId),
						("user", "bob"));

				// The partner (and only the partner) can read the history: outsider reads get the same null.
				Assert.NotNull(await readModel.ListChapterMessagesAsync(ChapterId, "alice", 0, 100, CancellationToken.None));
				Assert.Null(await readModel.ListChapterMessagesAsync(ChapterId, "mallory", 0, 100, CancellationToken.None));
		}

		private static string NewKey() => Guid.NewGuid().ToString("N");

		private async Task<long> MessageCountAsync() => Convert.ToInt64(
				await _fixture.ScalarAsync(
						"SELECT COUNT(*) FROM \"ChapterMessages\" WHERE \"WorldId\" = @world",
						("world", ChapterId)),
				System.Globalization.CultureInfo.InvariantCulture);

		private DuoVitaDbContext CreateContext() => new(
				new DbContextOptionsBuilder<DuoVitaDbContext>()
						.UseNpgsql(_fixture.ConnectionString, npgsql => npgsql.MigrationsAssembly("DuoVita.Migrations"))
						.Options);
}
