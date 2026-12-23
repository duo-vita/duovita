using System.Text.Json;
using DuoVita.Application;
using DuoVita.GrainInterfaces;
using DuoVita.Infrastructure.Persistence;
using DuoVita.Migrations;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DuoVita.Grains.Tests;

/// <summary>
/// #53 FR-203: the durable scanner grain runs the real catch-up + reminder pipeline over the
/// migrated PostgreSQL schema inside a live Orleans cluster. Orleans single activation plus the
/// persisted idempotency keys make repeated scans and cluster restarts no-ops after the first effect.
/// </summary>
public sealed class ProgressionScannerGrainTests : IClassFixture<OrleansFixture>
{
		private readonly OrleansFixture _fixture;

		public ProgressionScannerGrainTests(OrleansFixture fixture)
		{
				_fixture = fixture;
		}

		[Fact]
		public async Task Scan_CommitsTheTransitionOnceAndIsIdempotentAfterRestart()
		{
				var chapterId = $"scanner-completed-{Guid.NewGuid():N}";
				await SeedChapterAsync(chapterId, lifecycle: "completed");

				var grain = _fixture.Cluster.Client.GetGrain<IProgressionScannerGrain>(ProgressionScannerGrainKey.Singleton);
				var first = await grain.ScanOnceAsync(CancellationToken.None);
				Assert.Equal(1, first.TransitionsCommitted);
				Assert.Equal(0, first.TransitionsAlreadyApplied);

				// A racing/second scan for the same chapter is an idempotent no-op: the committed
				// transition row removes the chapter from the pending input entirely.
				var second = await grain.ScanOnceAsync(CancellationToken.None);
				Assert.Equal(0, second.TransitionsCommitted);
				Assert.Equal(0, second.TransitionsAlreadyApplied);

				// Restarting the silo changes nothing: state lives in PostgreSQL, not the grain.
				await _fixture.RestartAsync();
				var restartedGrain = _fixture.Cluster.Client.GetGrain<IProgressionScannerGrain>(ProgressionScannerGrainKey.Singleton);
				var afterRestart = await restartedGrain.ScanOnceAsync(CancellationToken.None);
				Assert.Equal(0, afterRestart.TransitionsCommitted);

				await using var verify = CreateContext();
				Assert.Single(await verify.PairTransitions
						.Where(transition => transition.FromChapterId == chapterId)
						.ToListAsync());
		}

		[Fact]
		public async Task Scan_CreatesScheduleAndDeliversTheInAppReminderOnce()
		{
				var chapterId = $"scanner-live-{Guid.NewGuid():N}";
				await SeedChapterAsync(chapterId, lifecycle: "wishes");
				await SeedSubmittedWishAsync(chapterId, submitter: "alice", pendingFor: "bob");
				await SaveOptInAsync("scanner-bob");

				var grain = _fixture.Cluster.Client.GetGrain<IProgressionScannerGrain>(ProgressionScannerGrainKey.Singleton);
				var scan = await grain.ScanOnceAsync(CancellationToken.None);
				Assert.Equal(1, scan.SchedulesCreated);
				Assert.Equal(1, scan.RemindersDelivered);

				// Repeated scans re-derive the same pending item but can never deliver twice (SC-202).
				for (var repeat = 0; repeat < 5; repeat++)
				{
						var repeated = await grain.ScanOnceAsync(CancellationToken.None);
						Assert.Equal(0, repeated.RemindersDelivered);
				}

				await using var verify = CreateContext();
				var deliveries = await verify.ReminderDeliveries
						.Where(delivery => delivery.ChapterId == chapterId)
						.ToListAsync();
				var delivery = Assert.Single(deliveries);
				Assert.Equal(ReminderMessageKeys.WishesPending, delivery.MessageKey);
				Assert.Equal(ReminderKinds.WishesPending, delivery.Kind);
				Assert.Equal(1, await verify.OutboxEvents
						.CountAsync(outbox => outbox.WorldId == chapterId
								&& outbox.Type == Contracts.SignalRWorldEventTypes.ProgressionReminderDelivered));
		}

		[Fact]
		public async Task Scan_NeverSchedulesAStaleConsentMember()
		{
				var chapterId = $"scanner-stale-{Guid.NewGuid():N}";
				await SeedChapterAsync(chapterId, lifecycle: "wishes", bobConsentVersion: "consent-v0");
				await SeedSubmittedWishAsync(chapterId, submitter: "bob", pendingFor: "alice");
				await SaveOptInAsync("scanner-alice");
				await SaveOptInAsync("scanner-bob");

				var grain = _fixture.Cluster.Client.GetGrain<IProgressionScannerGrain>(ProgressionScannerGrainKey.Singleton);
				var scan = await grain.ScanOnceAsync(CancellationToken.None);

				// The stale-consent member breaks the strict two-member predicate: no pending actions,
				// therefore no schedule rows and no deliveries for the stale chapter at all.
				Assert.Equal(0, scan.SchedulesCreated);
				Assert.Equal(0, scan.RemindersDelivered);

				await using var verify = CreateContext();
				Assert.Empty(await verify.ReminderSchedules
						.Where(schedule => schedule.ChapterId == chapterId)
						.ToListAsync());
		}

		private async Task SeedChapterAsync(string chapterId, string lifecycle, string? bobConsentVersion = null)
		{
				await using var dbContext = CreateContext();
				dbContext.Worlds.Add(new WorldEntity
				{
						WorldId = chapterId,
						Version = 1,
						Lifecycle = lifecycle,
						Currency = "DV",
						CreatedAtUtc = DateTimeOffset.UtcNow,
						CompletedAtUtc = lifecycle == "completed" ? DateTimeOffset.UtcNow : null,
						ScenarioDefinitionId = "first-home",
						ScenarioDefinitionVersion = 1,
						Participants =
						[
								new WorldParticipantEntity
								{
										WorldId = chapterId,
										UserName = "scanner-alice",
										ParticipantId = "scanner-participant-alice",
										Order = 1,
										DisplayNameRu = "Алиса",
										DisplayNameEn = "Alice",
										MembershipStatus = "active",
										ActiveConsentVersion = DuoVita.Application.PairInvitationService.ActiveConsentVersion,
										PrivacyVersion = DuoVita.Application.PairInvitationService.CurrentPrivacyVersion,
										AdultConfirmed = true,
										PrivacyAcknowledged = true,
										JoinedAtUtc = DateTimeOffset.UtcNow,
								},
								new WorldParticipantEntity
								{
										WorldId = chapterId,
										UserName = "scanner-bob",
										ParticipantId = "scanner-participant-bob",
										Order = 2,
										DisplayNameRu = "Боб",
										DisplayNameEn = "Bob",
										MembershipStatus = "active",
										ActiveConsentVersion = bobConsentVersion ?? DuoVita.Application.PairInvitationService.ActiveConsentVersion,
										PrivacyVersion = DuoVita.Application.PairInvitationService.CurrentPrivacyVersion,
										AdultConfirmed = true,
										PrivacyAcknowledged = true,
										JoinedAtUtc = DateTimeOffset.UtcNow,
								},
						],
				});
				await dbContext.SaveChangesAsync();
		}

		private async Task SeedSubmittedWishAsync(string chapterId, string submitter, string pendingFor)
		{
				await using var dbContext = CreateContext();
				dbContext.WorldWishes.Add(new WorldWishEntity
				{
						WorldId = chapterId,
						ParticipantId = submitter == "alice" ? "scanner-participant-alice" : "scanner-participant-bob",
						SelectionIdsJson = "[\"bed\"]",
						ReasonsJson = "{}",
						Status = "submitted",
						DraftVersion = 2,
						SubmittedAtUtc = DateTimeOffset.UtcNow,
				});
				await dbContext.SaveChangesAsync();
		}

		private async Task SaveOptInAsync(string userName)
		{
				await using var dbContext = CreateContext();
								var existing = await dbContext.ReminderSettings
												.SingleOrDefaultAsync(settings => settings.UserName == userName);
								if (existing is null)
								{
												dbContext.ReminderSettings.Add(new ReminderSettingsEntity
												{
																UserName = userName,
																OptIn = true,
																IanaTimeZone = "Europe/Berlin",
																CapPerPendingItem = 1,
																UpdatedAtUtc = DateTimeOffset.UtcNow,
												});
								}
								else
								{
												existing.OptIn = true;
												existing.IanaTimeZone = "Europe/Berlin";
												existing.UpdatedAtUtc = DateTimeOffset.UtcNow;
								}

								await dbContext.SaveChangesAsync();
				}

		private DuoVitaDbContext CreateContext() => new(
				new DbContextOptionsBuilder<DuoVitaDbContext>()
						.UseNpgsql(_fixture.ConnectionString, npgsql => npgsql.MigrationsAssembly("DuoVita.Migrations"))
						.Options);
}
