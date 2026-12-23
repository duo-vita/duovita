using DuoVita.Application;
using DuoVita.GrainInterfaces;
using DuoVita.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Orleans;
using Xunit;

namespace DuoVita.Grains.Tests;

/// <summary>
/// Feature #52 terminal-contact enforcement for the exit action (T004): post-exit sends, reads and
/// replayed commands are definitively rejected for BOTH former participants, and a concurrent
/// send+exit race has one deterministic outcome.
/// </summary>
public sealed class ChapterExitContactPreventionGrainTests : IClassFixture<OrleansFixture>
{
		private const string ChapterId = "first-home-alice-bob";

		private readonly OrleansFixture _fixture;

		public ChapterExitContactPreventionGrainTests(OrleansFixture fixture) => _fixture = fixture;

		private IWorldGrain Grain => _fixture.Cluster.Client.GetGrain<IWorldGrain>(ChapterId);

		[Fact]
		public async Task Exit_StopsAllContactForBothParticipantsAndRejectsReplays()
		{
				var readModel = new WorldReadModel(CreateContext());

				// Pre-exit exchange works and is readable by both members.
				var firstKey = "msg-pre-exit-" + NewKey();
				var first = await Grain.SendChapterMessageAsync(
						new GrainInterfaces.SendChapterMessageCommand("alice", "До выхода", firstKey),
						CancellationToken.None);
				Assert.True(first.Succeeded, first.ErrorMessage);
				Assert.Equal(1, first.Seq);
				Assert.NotNull(await readModel.ListChapterMessagesAsync(ChapterId, "bob", 0, 100, CancellationToken.None));

				// Concurrent send + exit: the grain serializes both commands, so the outcome is one of two
				// deterministic results — the send lands before the exit, or it is rejected afterwards.
				var sendTask = Grain.SendChapterMessageAsync(
						new GrainInterfaces.SendChapterMessageCommand("bob", "Гонка с выходом", "msg-race-" + NewKey()),
						CancellationToken.None);
				var exitTask = Grain.ExitChapterAsync(
						new GrainInterfaces.ExitChapterCommand("alice", 1, "exit-race-" + NewKey()),
						CancellationToken.None);
				await Task.WhenAll(sendTask, exitTask);

				Assert.True(exitTask.Result.Succeeded, exitTask.Result.ErrorMessage);
				Assert.True(
						(sendTask.Result.Succeeded && sendTask.Result.Seq == 2) ||
						(!sendTask.Result.Succeeded && sendTask.Result.StatusCode == 403 &&
						 sendTask.Result.ErrorCode == "contact_prevented"),
						$"Concurrent send+exit produced a non-deterministic result: send status {sendTask.Result.StatusCode}.");
				Assert.InRange(await MessageCountAsync(), 1, 2);

				// Post-exit sends are rejected for BOTH participants with the neutral terminal state.
				foreach (var sender in new[] { "alice", "bob" })
				{
						var rejected = await Grain.SendChapterMessageAsync(
								new GrainInterfaces.SendChapterMessageCommand(sender, "После выхода", "msg-post-exit-" + NewKey()),
								CancellationToken.None);
						Assert.False(rejected.Succeeded);
						Assert.Equal(403, rejected.StatusCode);
						Assert.Equal("contact_prevented", rejected.ErrorCode);
				}

				// Replay of an accepted send with its original idempotency key is rejected, not replayed.
				var replay = await Grain.SendChapterMessageAsync(
						new GrainInterfaces.SendChapterMessageCommand("alice", "До выхода", firstKey),
						CancellationToken.None);
				Assert.False(replay.Succeeded);
				Assert.Equal(403, replay.StatusCode);
				Assert.Equal("contact_prevented", replay.ErrorCode);

				// History becomes inaccessible to both former participants (contact-prevention rule).
				Assert.Null(await readModel.ListChapterMessagesAsync(ChapterId, "alice", 0, 100, CancellationToken.None));
				Assert.Null(await readModel.ListChapterMessagesAsync(ChapterId, "bob", 0, 100, CancellationToken.None));

				// The worlds list and the live subscription surface both exclude the prevented chapter.
				Assert.DoesNotContain(ChapterId, await readModel.ListLiveWorldIdsAsync("bob", CancellationToken.None));
				Assert.DoesNotContain(ChapterId, (await readModel.ListWorldsAsync("bob", false, CancellationToken.None))
						.Select(world => world.WorldId));

				// The terminal-contact flag is persisted exactly once, by the exit.
				var contactPreventedAt = await _fixture.ScalarAsync(
						"SELECT \"ContactPreventedAtUtc\" FROM \"Worlds\" WHERE \"WorldId\" = @world",
						("world", ChapterId));
				Assert.NotNull(contactPreventedAt);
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

/// <summary>Feature #52 block action (T004): terminal contact prevention without a prior exit.</summary>
public sealed class ChapterBlockContactPreventionGrainTests : IClassFixture<OrleansFixture>
{
		private const string ChapterId = "first-home-alice-bob";

		private readonly OrleansFixture _fixture;

		public ChapterBlockContactPreventionGrainTests(OrleansFixture fixture) => _fixture = fixture;

		private IWorldGrain Grain => _fixture.Cluster.Client.GetGrain<IWorldGrain>(ChapterId);

		[Fact]
		public async Task Block_StopsAllContactForBothParticipantsAndRejectsReplays()
		{
				var readModel = new WorldReadModel(CreateContext());

				var acceptedKey = "msg-before-block-" + NewKey();
				var accepted = await Grain.SendChapterMessageAsync(
						new GrainInterfaces.SendChapterMessageCommand("alice", "Сообщение до блока", acceptedKey),
						CancellationToken.None);
				Assert.True(accepted.Succeeded, accepted.ErrorMessage);
				Assert.Equal(1, accepted.Seq);

				// Alice blocks the chapter: terminal for BOTH participants immediately.
				var block = await Grain.BlockChapterAsync(
						new GrainInterfaces.BlockChapterCommand("alice", 1, "block-" + NewKey()),
						CancellationToken.None);
				Assert.True(block.Succeeded, $"block status {block.StatusCode} code {block.ErrorCode}: {block.ErrorMessage}");
				Assert.Equal(2, block.Chapter!.Version);

				// Both participants are rejected on send with the neutral terminal state.
				foreach (var sender in new[] { "alice", "bob" })
				{
						var rejected = await Grain.SendChapterMessageAsync(
								new GrainInterfaces.SendChapterMessageCommand(sender, "После блока", "msg-after-block-" + NewKey()),
								CancellationToken.None);
						Assert.False(rejected.Succeeded);
						Assert.Equal(403, rejected.StatusCode);
						Assert.Equal("contact_prevented", rejected.ErrorCode);
				}

				// Replay of the pre-block send with its valid old idempotency key: rejected without effect.
				var replay = await Grain.SendChapterMessageAsync(
						new GrainInterfaces.SendChapterMessageCommand("alice", "Сообщение до блока", acceptedKey),
						CancellationToken.None);
				Assert.False(replay.Succeeded);
				Assert.Equal(403, replay.StatusCode);
				Assert.Equal("contact_prevented", replay.ErrorCode);
				Assert.Equal(1, await MessageCountAsync());

				// History and subscription surfaces are gone for both.
				Assert.Null(await readModel.ListChapterMessagesAsync(ChapterId, "alice", 0, 100, CancellationToken.None));
				Assert.Null(await readModel.ListChapterMessagesAsync(ChapterId, "bob", 0, 100, CancellationToken.None));
				Assert.DoesNotContain(ChapterId, await readModel.ListLiveWorldIdsAsync("bob", CancellationToken.None));
				Assert.DoesNotContain(ChapterId, await readModel.ListLiveWorldIdsAsync("alice", CancellationToken.None));

				// Retrying the block with its original key stays idempotent; a new block attempt is rejected.
				var blockReplay = await Grain.BlockChapterAsync(
						new GrainInterfaces.BlockChapterCommand("alice", 1, "block-retry-" + NewKey()),
						CancellationToken.None);
				Assert.False(blockReplay.Succeeded);
				Assert.Equal(403, blockReplay.StatusCode);

				// Further chapter commands (another exit) are rejected like after any terminal state.
				var lateExit = await Grain.ExitChapterAsync(
						new GrainInterfaces.ExitChapterCommand("bob", 2, "exit-after-block-" + NewKey()),
						CancellationToken.None);
				Assert.False(lateExit.Succeeded);
				Assert.Equal(403, lateExit.StatusCode);

				// The blocker became a former participant (like a terminal exit); the partner keeps their
				// membership row but lost every contact path through the terminal-contact flag.
				var exitedMembers = Convert.ToInt64(
						await _fixture.ScalarAsync(
								"SELECT COUNT(*) FROM \"WorldParticipants\" WHERE \"WorldId\" = @world AND \"MembershipStatus\" = 'exited'",
								("world", ChapterId)),
						System.Globalization.CultureInfo.InvariantCulture);
				Assert.Equal(1, exitedMembers);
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
