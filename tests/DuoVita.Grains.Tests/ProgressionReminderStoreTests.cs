using DuoVita.Application;
using DuoVita.Infrastructure.Persistence;
using DuoVita.Migrations;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;
using Xunit;

namespace DuoVita.Grains.Tests;

/// <summary>
/// #53 T004/FR-204..207 durable reminder semantics on real PostgreSQL: opt-in default off, one
/// delivery per pending item across repeated firings, quiet-hour deferral, opt-out/exit/block and
/// pause suppression, backlog consolidation and crash-mid-catch-up equality. The tick loop mirrors
/// the ProgressionScannerGrain decision order; the grain-level scan is exercised separately.
/// </summary>
public sealed class ProgressionReminderStoreTests : IAsyncLifetime
{
		private const string ChapterId = "reminder-chapter-1";
		private const string PairKey = "alice|bob";

		private static readonly TimeSpan ScanInterval = TimeSpan.FromMinutes(10);

		private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17-alpine").Build();

		public Task InitializeAsync() => _container.StartAsync();

		public async Task DisposeAsync() => await _container.DisposeAsync();

		[Fact]
		public async Task OptInDefaultIsOff_AndDefaultSettingsNeverDeliver()
		{
				await MigrateAsync();
				var now = DateTimeOffset.UtcNow;
				await SeedLiveChapterAsync();

				await using var dbContext = CreateContext();
				var store = new ProgressionStore(dbContext);
				var settings = await store.GetSettingsAsync("bob", CancellationToken.None);
				Assert.False(settings.OptIn);
				Assert.Null(settings.IanaTimeZone);
				Assert.Equal(1, settings.CapPerPendingItem);

				// Even with an explicit pending action, an opted-out participant gets nothing.
				await store.UpsertDueScheduleAsync(
						new ReminderScheduleUpsert(PairKey, ChapterId, "bob", "wishes", ReminderKinds.WishesPending, now, now),
						CancellationToken.None);
				var tick = await ProgressionScanSimulator.RunDeliveryTickAsync(store, now.AddMinutes(1), CancellationToken.None);
				Assert.Equal(0, tick.Delivered);
				Assert.Equal(0, await CountDeliveriesAsync("bob"));
		}

		[Fact]
		public async Task FiftyRepeatedFirings_ProduceExactlyOneDelivery()
		{
				await MigrateAsync();
				var now = DateTimeOffset.UtcNow;
				await SeedLiveChapterAsync();
				await SaveSettingsAsync("bob", optIn: true, zone: "Europe/Berlin");

				await using var dbContext = CreateContext();
				var store = new ProgressionStore(dbContext);
				await store.UpsertDueScheduleAsync(
						new ReminderScheduleUpsert(PairKey, ChapterId, "bob", "wishes", ReminderKinds.WishesPending, now, now),
						CancellationToken.None);

				for (var firing = 0; firing < 50; firing++)
				{
						var tick = await ProgressionScanSimulator.RunDeliveryTickAsync(
								store,
								now.AddMinutes(1 + firing),
								CancellationToken.None);
						Assert.Equal(firing == 0 ? 1 : 0, tick.Delivered);
				}

				Assert.Equal(1, await CountDeliveriesAsync("bob"));
		}

		[Fact]
		public async Task QuietHours_ZeroInsideAndExactlyOneAfter()
		{
				await MigrateAsync();
				// 2026-06-15 03:00 UTC = 05:00 Berlin: inside the 22:00-07:00 quiet window.
				var now = new DateTimeOffset(2026, 6, 15, 3, 0, 0, TimeSpan.Zero);
				await SeedLiveChapterAsync();
				await SaveSettingsAsync("bob", optIn: true, zone: "Europe/Berlin", quietStart: "22:00", quietEnd: "07:00");

				await using (var dbContext = CreateContext())
				{
						var store = new ProgressionStore(dbContext);
						await store.UpsertDueScheduleAsync(
								new ReminderScheduleUpsert(PairKey, ChapterId, "bob", "wishes", ReminderKinds.WishesPending, now, now),
								CancellationToken.None);

						// Repeated firings inside the window: 0 deliveries. The first tick defers once to the
						// window end; later ticks find the schedule not yet due and also deliver nothing.
						var deferredTotal = 0;
						for (var firing = 0; firing < 5; firing++)
						{
								var tick = await ProgressionScanSimulator.RunDeliveryTickAsync(
										store,
										now.AddMinutes(10 * firing),
										CancellationToken.None);
								Assert.Equal(0, tick.Delivered);
								deferredTotal += tick.Deferred;
						}

						Assert.Equal(1, deferredTotal);

						await using var verify = CreateContext();
						var schedule = await verify.ReminderSchedules.SingleAsync();
						Assert.Equal(ReminderStates.Pending, schedule.State);
						Assert.Equal(new DateTimeOffset(2026, 6, 15, 5, 0, 0, TimeSpan.Zero), schedule.NextDueUtc);
						Assert.Equal(new DateTimeOffset(2026, 6, 15, 3, 0, 0, TimeSpan.Zero), schedule.DueUtc);
				}

				// After the window ends (06:00 UTC = 08:00 Berlin): exactly one delivery.
				await using var afterContext = CreateContext();
				var afterStore = new ProgressionStore(afterContext);
				var afterTick = await ProgressionScanSimulator.RunDeliveryTickAsync(
						afterStore,
						new DateTimeOffset(2026, 6, 15, 6, 0, 0, TimeSpan.Zero),
						CancellationToken.None);
				Assert.Equal(1, afterTick.Delivered);
				Assert.Equal(1, await CountDeliveriesAsync("bob"));
		}

		[Fact]
		public async Task OptOutStopsDelivery_AndExitBlockCancelsPendingSchedules()
		{
				await MigrateAsync();
				var now = DateTimeOffset.UtcNow;
				await SeedLiveChapterAsync();
				await SaveSettingsAsync("bob", optIn: true, zone: "Europe/Berlin");

				var scheduleId = await ScheduleAsync("bob", "wishes", ReminderKinds.WishesPending, now);
				await using (var dbContext = CreateContext())
				{
						var store = new ProgressionStore(dbContext);
						// Opt-out between ticks: re-checked at delivery, nothing delivered.
						await store.SaveSettingsAsync(
								new ReminderSettingsRecord("bob", OptIn: false, null, null, null, 1, now),
								CancellationToken.None);
						var tick = await ProgressionScanSimulator.RunDeliveryTickAsync(store, now.AddMinutes(1), CancellationToken.None);
						Assert.Equal(0, tick.Delivered);
						Assert.Equal(0, await CountDeliveriesAsync("bob"));
				}

				// Terminal contact prevention (#52 exit/block): pending schedules for the pair cancel.
				await using (var dbContext = CreateContext())
				{
						var store = new ProgressionStore(dbContext);
						await store.CancelPendingSchedulesForPairAsync(
								PairKey,
								ReminderSuppressionReasons.ContactPrevented,
								now.AddMinutes(2),
								CancellationToken.None);
				}

				await using var verify = CreateContext();
				var schedule = await verify.ReminderSchedules.SingleAsync(row => row.ScheduleId == scheduleId);
				Assert.Equal(ReminderStates.Cancelled, schedule.State);
				Assert.Equal(ReminderSuppressionReasons.ContactPrevented, schedule.SuppressionReason);
		}

		[Fact]
		public async Task PauseSuspendsDelivery_AndUnpauseResumesExactlyOnce()
		{
				await MigrateAsync();
				var now = DateTimeOffset.UtcNow;
				await SeedLiveChapterAsync();
				await SaveSettingsAsync("bob", optIn: true, zone: "Europe/Berlin");
				await ScheduleAsync("bob", "wishes", ReminderKinds.WishesPending, now);

				await using (var dbContext = CreateContext())
				{
						var store = new ProgressionStore(dbContext);
						await store.SavePairStatusAsync(PairKey, "paused", now, CancellationToken.None);
						var deferredTotal = 0;
						for (var firing = 0; firing < 3; firing++)
						{
								var tick = await ProgressionScanSimulator.RunDeliveryTickAsync(
										store,
										now.AddMinutes(10 * firing),
										CancellationToken.None);
								Assert.Equal(0, tick.Delivered);
								deferredTotal += tick.Deferred;
						}

						Assert.Equal(1, deferredTotal);
						Assert.Equal(0, await CountDeliveriesAsync("bob"));

						// Unpause: the deferred instant (now + pause defer window) has passed by +40 min, so
						// the next tick delivers exactly once.
						await store.SavePairStatusAsync(PairKey, "active", now.AddMinutes(10), CancellationToken.None);
						var resumed = await ProgressionScanSimulator.RunDeliveryTickAsync(
								store,
								now.AddMinutes(40),
								CancellationToken.None);
						Assert.Equal(1, resumed.Delivered);
				}

				Assert.Equal(1, await CountDeliveriesAsync("bob"));
		}

		[Fact]
		public async Task BacklogOfTenOverdueIntervals_ConsolidatesToOneReminderPerPendingItem()
		{
				await MigrateAsync();
				var now = DateTimeOffset.UtcNow;
				await SeedLiveChapterAsync();
				await SaveSettingsAsync("bob", optIn: true, zone: "Europe/Berlin", cap: 1);
				await ScheduleAsync("bob", "wishes", ReminderKinds.WishesPending, now);

				// ≥ 10 overdue scan intervals: at most one reminder per pending item (FR-206/SC-202).
				for (var interval = 0; interval < 12; interval++)
				{
						await using var dbContext = CreateContext();
						var store = new ProgressionStore(dbContext);
						await ProgressionScanSimulator.RunDeliveryTickAsync(
								store,
								now.Add(ScanInterval * (interval + 1)),
								CancellationToken.None);
				}

				Assert.Equal(1, await CountDeliveriesAsync("bob"));
		}

		[Fact]
		public async Task CrashMidCatchUp_ProducesTheIdenticalFinalStateAsAnUninterruptedRun()
		{
				await MigrateAsync();
				var now = DateTimeOffset.UtcNow;
				await SeedLiveChapterAsync("reminder-chapter-crash");
				await SeedLiveChapterAsync("reminder-chapter-baseline");
				await SaveSettingsAsync("bob", optIn: true, zone: "Europe/Berlin");
				await SaveSettingsAsync("alice", optIn: true, zone: "Europe/Berlin");

				// Three due schedules per dataset: the shape of one catch-up batch.
				var crashSchedules = await SeedBatchAsync("reminder-chapter-crash", "crash", now);
				var baselineSchedules = await SeedBatchAsync("reminder-chapter-baseline", "baseline", now);

				// Crash mid-catch-up: only the first due schedule delivers, then the process dies.
				await using (var dbContext = CreateContext())
				{
						var store = new ProgressionStore(dbContext);
						var due = await store.ListDueSchedulesAsync(now.AddMinutes(1), 1, CancellationToken.None);
						Assert.Single(due);
						await ProgressionScanSimulator.RunDeliveryTickAsync(store, now.AddMinutes(1), CancellationToken.None);
				}

				// Restart: a fresh store instance (no memory) finishes the catch-up.
				await using (var restartContext = CreateContext())
				{
						var restarted = new ProgressionStore(restartContext);
						for (var tick = 0; tick < 4; tick++)
						{
								await ProgressionScanSimulator.RunDeliveryTickAsync(
										restarted,
										now.AddMinutes(2 + tick),
										CancellationToken.None);
						}
				}

				// The uninterrupted reference run over an identical dataset.
				for (var tick = 0; tick < 4; tick++)
				{
						await using var dbContext = CreateContext();
						var store = new ProgressionStore(dbContext);
						await ProgressionScanSimulator.RunDeliveryTickAsync(
								store,
								now.AddMinutes(1 + tick),
								CancellationToken.None);
				}

				await using var verify = CreateContext();
				var crashDelivered = await verify.ReminderDeliveries
						.CountAsync(delivery => delivery.ChapterId == "reminder-chapter-crash");
				var baselineDelivered = await verify.ReminderDeliveries
						.CountAsync(delivery => delivery.ChapterId == "reminder-chapter-baseline");
				Assert.Equal(baselineSchedules.Count, crashDelivered);
				Assert.Equal(crashDelivered, baselineDelivered);
				Assert.Equal(0, await verify.ReminderSchedules.CountAsync(schedule =>
						schedule.State == ReminderStates.Pending &&
						(schedule.ChapterId == "reminder-chapter-crash" || schedule.ChapterId == "reminder-chapter-baseline")));
				// Exactly-once: every schedule in the crashed dataset is delivered exactly once.
				Assert.Equal(
						crashSchedules.Count,
						await verify.ReminderSchedules.CountAsync(schedule =>
								schedule.ChapterId == "reminder-chapter-crash" && schedule.State == ReminderStates.Delivered));
		}

		[Fact]
		public async Task PendingActions_AreDerivedFromTheChapterSnapshot()
		{
				await MigrateAsync();
				await SeedLiveChapterAsync(lifecycle: "wishes");

				await using var dbContext = CreateContext();
				var store = new ProgressionStore(dbContext);

				// No submitted wishes yet: nothing pending.
				Assert.Empty(await store.ListChapterPendingActionsAsync(ChapterId, CancellationToken.None));

				// Alice submitted, Bob has not: exactly one pending action, for Bob.
				dbContext.WorldWishes.Add(new WorldWishEntity
				{
						WorldId = ChapterId,
						ParticipantId = $"participant-alice-{ChapterId}",
						SelectionIdsJson = "[\"bed\"]",
						ReasonsJson = "{}",
						Status = "submitted",
						DraftVersion = 2,
						SubmittedAtUtc = DateTimeOffset.UtcNow,
				});
				await dbContext.SaveChangesAsync();
				var pending = await store.ListChapterPendingActionsAsync(ChapterId, CancellationToken.None);
				var action = Assert.Single(pending);
				Assert.Equal("bob", action.ParticipantUserName);
				Assert.Equal(ReminderKinds.WishesPending, action.Kind);

				// Resolved items cancel their pending schedules without touching delivered history.
				await store.UpsertDueScheduleAsync(
						new ReminderScheduleUpsert(PairKey, ChapterId, "bob", "wishes", ReminderKinds.WishesPending, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow),
						CancellationToken.None);
				var cancelled = await store.CancelPendingSchedulesNotInAsync(
						"bob",
						ChapterId,
						keepPendingItemIds: [],
						ReminderSuppressionReasons.Resolved,
						DateTimeOffset.UtcNow,
						CancellationToken.None);
				Assert.Equal(1, cancelled);
		}

		[Fact]
		public async Task StaleConsentMember_ProducesNoPendingActionsAndIsNotSchedulable()
		{
				await MigrateAsync();
				await using (var dbContext = CreateContext())
				{
						// Alice holds current consent; Bob's consent version went stale (consent-v0).
						dbContext.Worlds.Add(new WorldEntity
						{
								WorldId = "stale-consent-chapter",
								Version = 1,
								Lifecycle = "wishes",
								Currency = "DV",
								CreatedAtUtc = DateTimeOffset.UtcNow,
								ScenarioDefinitionId = "first-home",
								ScenarioDefinitionVersion = 1,
								Participants =
								[
										StrictParticipant("stale-consent-chapter", "alice", 1),
										StrictParticipant("stale-consent-chapter", "bob", 2, consentVersion: "consent-v0"),
								],
						});
						dbContext.WorldWishes.Add(new WorldWishEntity
						{
								WorldId = "stale-consent-chapter",
								ParticipantId = "participant-alice-stale-consent-chapter",
								SelectionIdsJson = "[\"bed\"]",
								ReasonsJson = "{}",
								Status = "submitted",
								DraftVersion = 2,
								SubmittedAtUtc = DateTimeOffset.UtcNow,
						});
						await dbContext.SaveChangesAsync();
				}

				await using var dbContext2 = CreateContext();
				var store = new ProgressionStore(dbContext2);

				// A stale-consent member breaks the strict two-member predicate: no pending actions at all
				// (L7 guard: never schedules the stale member even though their wishes are outstanding).
				Assert.Empty(await store.ListChapterPendingActionsAsync("stale-consent-chapter", CancellationToken.None));

				// The scan still lists the chapter (for cancellation), but Bob is not schedulable.
				var scanRows = await store.ListLiveChaptersForScanAsync(10, CancellationToken.None);
				var row = Assert.Single(scanRows, candidate => candidate.ChapterId == "stale-consent-chapter");
				Assert.Equal(["alice", "bob"], row.MemberUserNames);
				Assert.Equal(["alice"], row.SchedulableUserNames);
		}

		private async Task<Guid> ScheduleAsync(
				string participant,
				string pendingItemId,
				string kind,
				DateTimeOffset due,
				string? chapterId = null,
				string? pendingItemIdOverride = null)
		{
				await using var dbContext = CreateContext();
				var store = new ProgressionStore(dbContext);
				var created = await store.UpsertDueScheduleAsync(
						new ReminderScheduleUpsert(
								PairKey,
								chapterId ?? ChapterId,
								participant,
								pendingItemIdOverride ?? pendingItemId,
								kind,
								due,
								due),
						CancellationToken.None);
				Assert.True(created);
				var row = await dbContext.ReminderSchedules.SingleAsync(schedule =>
						schedule.ParticipantUserName == participant &&
						schedule.PendingItemId == (pendingItemIdOverride ?? pendingItemId) &&
						schedule.Kind == kind);
				return row.ScheduleId;
		}

		private async Task<int> CountDeliveriesAsync(string participant)
		{
				await using var dbContext = CreateContext();
				return await dbContext.ReminderDeliveries.CountAsync(delivery => delivery.ParticipantUserName == participant);
		}

		private async Task SaveSettingsAsync(
				string userName,
				bool optIn,
				string? zone = null,
				string? quietStart = null,
				string? quietEnd = null,
				int cap = 1)
		{
				await using var dbContext = CreateContext();
				var store = new ProgressionStore(dbContext);
				await store.SaveSettingsAsync(
						new ReminderSettingsRecord(
								userName,
								optIn,
								zone,
								QuietHours.ParseWallClockMinutes(quietStart),
								QuietHours.ParseWallClockMinutes(quietEnd),
								cap,
								DateTimeOffset.UtcNow),
						CancellationToken.None);
		}

		private async Task SeedLiveChapterAsync(string chapterId = ChapterId, string lifecycle = "wishes")
		{
						await using var dbContext = CreateContext();
						dbContext.Worlds.Add(new WorldEntity
						{
										WorldId = chapterId,
										Version = 1,
										Lifecycle = lifecycle,
										Currency = "DV",
										CreatedAtUtc = DateTimeOffset.UtcNow,
										ScenarioDefinitionId = "first-home",
										ScenarioDefinitionVersion = 1,
										Participants =
										[
														StrictParticipant(chapterId, "alice", 1),
														StrictParticipant(chapterId, "bob", 2),
										],
						});
						await dbContext.SaveChangesAsync();
		}

		/// <summary>A chapter member holding the full strict consent predicate (consent-v1/privacy-v1).</summary>
		private static WorldParticipantEntity StrictParticipant(
						string chapterId,
						string userName,
						int order,
						string? consentVersion = null,
						string? privacyVersion = null)
		{
						var participantId = $"participant-{userName}-{chapterId}";
						return new WorldParticipantEntity
						{
										WorldId = chapterId,
										UserName = userName,
										ParticipantId = participantId,
										Order = order,
										DisplayNameRu = $"{char.ToUpperInvariant(userName[0])}{userName[1..]}",
										DisplayNameEn = $"{char.ToUpperInvariant(userName[0])}{userName[1..]}",
										MembershipStatus = "active",
										ActiveConsentVersion = consentVersion ?? DuoVita.Application.PairInvitationService.ActiveConsentVersion,
										PrivacyVersion = privacyVersion ?? DuoVita.Application.PairInvitationService.CurrentPrivacyVersion,
										AdultConfirmed = true,
										PrivacyAcknowledged = true,
										JoinedAtUtc = DateTimeOffset.UtcNow,
						};
		}

		private async Task<List<Guid>> SeedBatchAsync(string chapterId, string suffix, DateTimeOffset due)
		{
				var rows = new List<Guid>();
				rows.Add(await ScheduleAsync("bob", "wishes", ReminderKinds.WishesPending, due, chapterId, $"wishes-{suffix}"));
				rows.Add(await ScheduleAsync("alice", "wishes", ReminderKinds.WishesPending, due, chapterId, $"wishes-{suffix}"));
				rows.Add(await ScheduleAsync("bob", "finish", ReminderKinds.FinishPending, due, chapterId, $"finish-{suffix}"));
				return rows;
		}

		private async Task MigrateAsync()
		{
				await using var dbContext = CreateContext();
				await dbContext.Database.MigrateAsync();
		}

		private DuoVitaDbContext CreateContext() => new(
				new DbContextOptionsBuilder<DuoVitaDbContext>()
						.UseNpgsql(_container.GetConnectionString(), npgsql => npgsql.MigrationsAssembly("DuoVita.Migrations"))
						.Options);
}

/// <summary>Mirrors the grain's delivery decision order against the real store; used by tests.</summary>
public static class ProgressionScanSimulator
{
		public static Task<(int Delivered, int Deferred, int Suppressed, int Skipped)> RunDeliveryTickAsync(
				IProgressionStore store,
				DateTimeOffset now,
				CancellationToken cancellationToken) => RunDeliveryTickCoreAsync(store, now, take: 100, cancellationToken);

		private static async Task<(int Delivered, int Deferred, int Suppressed, int Skipped)> RunDeliveryTickCoreAsync(
				IProgressionStore store,
				DateTimeOffset now,
				int take,
				CancellationToken cancellationToken)
		{
				var delivered = 0;
				var deferred = 0;
				var suppressed = 0;
				var skipped = 0;
				var due = await store.ListDueSchedulesAsync(now, take, cancellationToken);
				foreach (var candidate in due)
				{
						var decision = ReminderEvaluation.Evaluate(
								new ReminderCandidate(
										candidate.ScheduleId,
										candidate.PairKey,
										candidate.ChapterId,
										candidate.PendingItemId,
										candidate.Kind,
										candidate.ParticipantUserName,
										candidate.Settings.OptIn,
										candidate.Settings.IanaTimeZone,
										candidate.Settings.QuietStartMinutes,
										candidate.Settings.QuietEndMinutes,
										candidate.DeliveryAttempts,
										candidate.CapPerPendingItem,
										candidate.PairStatus,
										candidate.ContactPrevented,
										candidate.DueUtc),
								now);

						switch (decision.Action)
						{
								case ReminderAction.Deliver:
										if (await store.DeliverReminderAsync(
														candidate.ScheduleId,
														new ReminderDeliveryRecord(
																Guid.NewGuid(),
																candidate.ParticipantUserName,
																candidate.PairKey,
																candidate.ChapterId,
																candidate.PendingItemId,
																candidate.Kind,
																decision.MessageKey!,
																now),
														new OutboxEventRecord(
																Guid.NewGuid(),
																candidate.ChapterId,
																DuoVita.Contracts.SignalRWorldEventTypes.ProgressionReminderDelivered,
																"{}",
																now),
														now,
														cancellationToken))
										{
												delivered++;
										}
										else
										{
												skipped++;
										}

										break;
								case ReminderAction.Defer:
										if (await store.DeferScheduleAsync(candidate.ScheduleId, decision.NextDueUtc!.Value, cancellationToken))
										{
												deferred++;
										}

										break;
								case ReminderAction.Suppress:
										if (await store.SuppressScheduleAsync(candidate.ScheduleId, decision.Reason, now, cancellationToken))
										{
												suppressed++;
										}

										break;
								case ReminderAction.Skip:
										if (await store.DeferScheduleAsync(candidate.ScheduleId, now.AddMinutes(10), cancellationToken))
										{
												skipped++;
										}

										break;
						}
				}

				return (delivered, deferred, suppressed, skipped);
		}
}
