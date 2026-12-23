using DuoVita.Application;
using DuoVita.Infrastructure.Persistence;
using DuoVita.Migrations;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;
using Xunit;

namespace DuoVita.Grains.Tests;

/// <summary>
/// #53 T003/T004 durable transition + reminder store semantics on a real PostgreSQL schema (the
/// migrations seeding provides the approved core-v1 sequence with the first-home entry).
/// </summary>
public sealed class ProgressionTransitionStoreTests : IAsyncLifetime
{
		private const string ChapterId = "progression-chapter-1";

		private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17-alpine").Build();

		public Task InitializeAsync() => _container.StartAsync();

		public async Task DisposeAsync() => await _container.DisposeAsync();

		[Fact]
		public async Task TwentyConcurrentTriggers_CommitExactlyOneTransition()
		{
				await MigrateAsync();
				await SeedCompletedChapterAsync(ChapterId, scenarioDefinitionId: "first-home");

				ScenarioSequenceSnapshot sequence;
				await using (var dbContext = CreateContext())
				{
						sequence = (await new ProgressionStore(dbContext)
								.LoadLatestSequenceAsync(CancellationToken.None))!;
				}

				Assert.NotNull(sequence);
				var plan = ChapterTransitionEngine.PlanNextTransition(
						sequence!,
						"alice|bob",
						ChapterId,
						"first-home")!;

				var results = await Task.WhenAll(Enumerable.Range(0, 20)
						.Select(_ => Task.Run(async () =>
						{
								await using var dbContext = CreateContext();
								var store = new ProgressionStore(dbContext);
								return await store.CommitTransitionAsync(
										new TransitionCommit(plan, DateTimeOffset.UtcNow),
										CancellationToken.None);
						}))
						.ToArray());

				Assert.Equal(1, results.Count(result => result.Status == TransitionCommitStatus.Committed));
				Assert.Equal(19, results.Count(result => result.Status == TransitionCommitStatus.AlreadyApplied));

				await using var verify = CreateContext();
				Assert.Equal(1, await verify.PairTransitions.CountAsync());
				Assert.Equal(1, await verify.PairProgress.CountAsync());
		}

		[Fact]
		public async Task RestartMidTransition_IsIdempotentAndLeavesIdenticalState()
		{
				await MigrateAsync();
				await SeedCompletedChapterAsync(ChapterId, scenarioDefinitionId: "first-home");

				// First "silo lifetime": the catch-up commits the transition.
				var first = await RunCatchUpAsync();
				Assert.Equal(1, first.Committed);
				Assert.Equal(0, first.AlreadyApplied);

				// Crash + restart: a fresh store (no memory) re-runs catch-up. The committed transition
				// row excludes the chapter from the pending input, and a direct re-commit is a no-op.
				var second = await RunCatchUpAsync();
				Assert.Equal(0, second.Committed);
				Assert.Equal(0, second.AlreadyApplied);

				await using var replayContext = CreateContext();
				var replayStore = new ProgressionStore(replayContext);
				var replaySequence = (await replayStore.LoadLatestSequenceAsync(CancellationToken.None))!;
				var replayPlan = ChapterTransitionEngine.PlanNextTransition(
						replaySequence,
						"alice|bob",
						ChapterId,
						"first-home")!;
				var replay = await replayStore.CommitTransitionAsync(
						new TransitionCommit(replayPlan, DateTimeOffset.UtcNow),
						CancellationToken.None);
				Assert.Equal(TransitionCommitStatus.AlreadyApplied, replay.Status);

				await using var verify = CreateContext();
				var transitions = await verify.PairTransitions.ToListAsync();
				var progress = await verify.PairProgress.SingleAsync();
				Assert.Single(transitions);
				Assert.Equal("core-v1", progress.SequenceId);
				Assert.Equal(1, progress.SequenceVersion);
				Assert.Equal("active", progress.Status);

				// The pending-transition input is exhausted after the committed transition.
				var store = new ProgressionStore(verify);
				Assert.Empty(await store.ListCompletedChaptersPendingTransitionAsync(10, CancellationToken.None));
		}

		[Fact]
		public async Task ExhaustedSequence_RendersNeutralSequenceCompleteState()
		{
				await MigrateAsync();
				await SeedCompletedChapterAsync(ChapterId, scenarioDefinitionId: "first-home");

				var record = await CommitPendingTransitionsAsync();
				Assert.NotNull(record);
				Assert.Equal(TransitionPlan.SequenceCompleteState, record!.ResultState);
				Assert.Null(record.NextScenarioDefinitionId);

				await using var verify = CreateContext();
				var store = new ProgressionStore(verify);
				var latest = await store.GetLatestTransitionAsync("alice|bob", CancellationToken.None);
				Assert.NotNull(latest);
				Assert.Equal(TransitionPlan.SequenceCompleteState, latest!.ResultState);
		}

		[Fact]
		public async Task SuccessorEntry_AdvancesToTheNextPosition()
		{
				await MigrateAsync();
				await SeedSuccessorEntryAsync();
				await SeedCompletedChapterAsync(ChapterId, scenarioDefinitionId: "first-home");

				var record = await CommitPendingTransitionsAsync();
				Assert.NotNull(record);
				Assert.Equal(TransitionPlan.AdvancedState, record!.ResultState);
				Assert.Equal("second-home", record.NextScenarioDefinitionId);
				Assert.Equal(2, record.NextPosition);
		}

		[Fact]
		public async Task ForeignOrEndedChapters_AreExcludedFromCatchUp()
		{
				await MigrateAsync();
				await SeedCompletedChapterAsync(ChapterId, scenarioDefinitionId: "first-home");
				await SeedChapterAsync("foreign-chapter", "completed", scenarioDefinitionId: "not-in-sequence", contactPrevented: false);
				await SeedChapterAsync("ended-chapter", "ended", scenarioDefinitionId: "first-home", contactPrevented: true);

				// Only the completed, contact-not-prevented chapter of an approved sequence member is
				// pending; foreign scenario definitions and ended/contact-prevented chapters never are.
				await using var dbContext = CreateContext();
				var store = new ProgressionStore(dbContext);
				var pending = await store.ListCompletedChaptersPendingTransitionAsync(10, CancellationToken.None);
				var row = Assert.Single(pending);
				Assert.Equal(ChapterId, row.ChapterId);
		}

		[Fact]
		public async Task ContactPrevention_CancelsAllPendingSchedulesForThePair()
		{
				await MigrateAsync();
				var now = DateTimeOffset.UtcNow;
				await using (var dbContext = CreateContext())
				{
						var store = new ProgressionStore(dbContext);
						await store.SaveSettingsAsync(
								new ReminderSettingsRecord("bob", OptIn: true, "Europe/Berlin", null, null, 1, now),
								CancellationToken.None);
						await store.UpsertDueScheduleAsync(
								new ReminderScheduleUpsert("alice|bob", ChapterId, "bob", "wishes", ReminderKinds.WishesPending, now, now),
								CancellationToken.None);
				}

				await using var cancelContext = CreateContext();
				var cancelStore = new ProgressionStore(cancelContext);
				var cancelled = await cancelStore.CancelPendingSchedulesForPairAsync(
						"alice|bob",
						ReminderSuppressionReasons.ContactPrevented,
						now,
						CancellationToken.None);
				Assert.Equal(1, cancelled);

				await using var verify = CreateContext();
				var schedule = await verify.ReminderSchedules.SingleAsync();
				Assert.Equal(ReminderStates.Cancelled, schedule.State);
				Assert.Equal(ReminderSuppressionReasons.ContactPrevented, schedule.SuppressionReason);
		}

		private async Task<PairTransitionRecord?> CommitPendingTransitionsAsync()
		{
				await using var dbContext = CreateContext();
				var store = new ProgressionStore(dbContext);
				var sequence = await store.LoadLatestSequenceAsync(CancellationToken.None);
				Assert.NotNull(sequence);
				var pending = await store.ListCompletedChaptersPendingTransitionAsync(10, CancellationToken.None);
				Assert.Single(pending);
				var chapter = pending[0];
				var plan = ChapterTransitionEngine.PlanNextTransition(
						sequence!,
						chapter.PairKey,
						chapter.ChapterId,
						chapter.ScenarioDefinitionId)!;
				var result = await store.CommitTransitionAsync(
						new TransitionCommit(plan, DateTimeOffset.UtcNow),
						CancellationToken.None);
				Assert.Equal(TransitionCommitStatus.Committed, result.Status);
				return result.Transition;
		}

		private async Task<(int Committed, int AlreadyApplied)> RunCatchUpAsync()
		{
				await using var dbContext = CreateContext();
				var store = new ProgressionStore(dbContext);
				var sequence = await store.LoadLatestSequenceAsync(CancellationToken.None);
				Assert.NotNull(sequence);
				var committed = 0;
				var alreadyApplied = 0;
				foreach (var chapter in await store.ListCompletedChaptersPendingTransitionAsync(100, CancellationToken.None))
				{
						var plan = ChapterTransitionEngine.PlanNextTransition(
								sequence!,
								chapter.PairKey,
								chapter.ChapterId,
								chapter.ScenarioDefinitionId);
						if (plan is null)
						{
								continue;
						}

						var result = await store.CommitTransitionAsync(
								new TransitionCommit(plan, DateTimeOffset.UtcNow),
								CancellationToken.None);
						if (result.Status == TransitionCommitStatus.Committed)
						{
								committed++;
						}
						else
						{
								alreadyApplied++;
						}
				}

				return (committed, alreadyApplied);
		}

		private async Task SeedSuccessorEntryAsync()
		{
				await using var dbContext = CreateContext();
				dbContext.ScenarioSequenceEntries.Add(new ScenarioSequenceEntryEntity
				{
						SequenceId = "core-v1",
						SequenceVersion = 1,
						Position = 2,
						ScenarioDefinitionId = "second-home",
						ScenarioDefinitionVersion = 1,
						SnapshotHash = "approved-second-home-hash-placeholder",
				});
				await dbContext.SaveChangesAsync();
		}

		private async Task MigrateAsync()
		{
				await using var dbContext = CreateContext();
				await dbContext.Database.MigrateAsync();
		}

		private async Task SeedCompletedChapterAsync(string chapterId, string scenarioDefinitionId) =>
				await SeedChapterAsync(chapterId, "completed", scenarioDefinitionId, contactPrevented: false);

		private async Task SeedChapterAsync(
				string chapterId,
				string lifecycle,
				string scenarioDefinitionId,
				bool contactPrevented)
		{
				await using var dbContext = CreateContext();
				dbContext.Worlds.Add(new WorldEntity
				{
						WorldId = chapterId,
						Version = 1,
						Lifecycle = lifecycle,
						Currency = "DV",
						CreatedAtUtc = DateTimeOffset.UtcNow,
						CompletedAtUtc = DateTimeOffset.UtcNow,
						ContactPreventedAtUtc = contactPrevented ? DateTimeOffset.UtcNow : null,
						ScenarioDefinitionId = scenarioDefinitionId,
						ScenarioDefinitionVersion = 1,
						Participants =
						[
								new WorldParticipantEntity
								{
										WorldId = chapterId,
										UserName = "alice",
										ParticipantId = "participant-alice",
										Order = 1,
										DisplayNameRu = "Алиса",
										DisplayNameEn = "Alice",
										MembershipStatus = "active",
										JoinedAtUtc = DateTimeOffset.UtcNow,
								},
								new WorldParticipantEntity
								{
										WorldId = chapterId,
										UserName = "bob",
										ParticipantId = "participant-bob",
										Order = 2,
										DisplayNameRu = "Боб",
										DisplayNameEn = "Bob",
										MembershipStatus = "active",
										JoinedAtUtc = DateTimeOffset.UtcNow,
								},
						],
				});
				await dbContext.SaveChangesAsync();
		}

		private DuoVitaDbContext CreateContext() => new(
				new DbContextOptionsBuilder<DuoVitaDbContext>()
						.UseNpgsql(_container.GetConnectionString(), npgsql => npgsql.MigrationsAssembly("DuoVita.Migrations"))
						.Options);
}
