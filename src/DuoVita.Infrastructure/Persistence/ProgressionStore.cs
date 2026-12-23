using DuoVita.Application;
using Microsoft.EntityFrameworkCore;

namespace DuoVita.Infrastructure.Persistence;

/// <summary>
/// EF Core implementation of the #53 progression store. Every write is atomic; the PairTransitions
/// primary key is the transition idempotency key and the reminder schedule unique index is the
/// reminder idempotency key, so racing scanners, retries and replays cannot double-apply (FR-201,
/// FR-206). The world grain remains the only writer of world state: this store only reads worlds.
/// </summary>
public sealed class ProgressionStore(DuoVitaDbContext dbContext) : IProgressionStore
{
		public async Task<ScenarioSequenceSnapshot?> LoadLatestSequenceAsync(CancellationToken cancellationToken)
		{
				var header = await dbContext.ScenarioSequences
						.AsNoTracking()
						.OrderByDescending(sequence => sequence.Version)
						.FirstOrDefaultAsync(cancellationToken);
				if (header is null)
				{
						return null;
				}

				var entries = await dbContext.ScenarioSequenceEntries
						.AsNoTracking()
						.Where(entry => entry.SequenceId == header.SequenceId && entry.SequenceVersion == header.Version)
						.OrderBy(entry => entry.Position)
						.ToListAsync(cancellationToken);

				return new ScenarioSequenceSnapshot(
						header.SequenceId,
						header.Version,
						entries
								.Select(entry => new ScenarioSequenceEntrySnapshot(
										entry.Position,
										entry.ScenarioDefinitionId,
										entry.ScenarioDefinitionVersion,
										entry.SnapshotHash))
								.ToList());
		}

		public async Task<PairStatusRecord?> GetPairStatusAsync(string pairKey, CancellationToken cancellationToken)
		{
				var row = await dbContext.PairProgress
						.AsNoTracking()
						.Where(progress => progress.PairKey == pairKey)
						.Select(progress => new { progress.PairKey, progress.Status })
						.SingleOrDefaultAsync(cancellationToken);
				return row is null ? null : new PairStatusRecord(row.PairKey, row.Status);
		}

		public async Task<bool> SavePairStatusAsync(
				string pairKey,
				string status,
				DateTimeOffset nowUtc,
				CancellationToken cancellationToken)
		{
				var row = await dbContext.PairProgress
						.SingleOrDefaultAsync(progress => progress.PairKey == pairKey, cancellationToken);
				if (row is null)
				{
						dbContext.PairProgress.Add(new PairProgressEntity
						{
								PairKey = pairKey,
								SequenceId = "core-v1",
								SequenceVersion = 1,
								Status = status,
								UpdatedAtUtc = nowUtc,
						});
				}
				else
				{
						row.Status = status;
						row.UpdatedAtUtc = nowUtc;
				}

				await dbContext.SaveChangesAsync(cancellationToken);
				return true;
		}

		public async Task<PairTransitionRecord?> GetLatestTransitionAsync(string pairKey, CancellationToken cancellationToken)
		{
				var row = await dbContext.PairTransitions
						.AsNoTracking()
						.Where(transition => transition.PairKey == pairKey)
						.OrderByDescending(transition => transition.CreatedAtUtc)
						.ThenBy(transition => transition.TransitionKey)
						.FirstOrDefaultAsync(cancellationToken);
				return row is null ? null : ToRecord(row);
		}

		/// <summary>
		/// A chapter belongs to exactly one pair, so guarding the catch-up on the chapter id alone is
		/// equivalent to guarding on the (pairKey, fromChapterId, sequenceVersion) idempotency key: the
		/// first trigger to insert the PairTransitions row removes the chapter from this input forever.
		/// </summary>
		public async Task<IReadOnlyList<CompletedChapterRow>> ListCompletedChaptersPendingTransitionAsync(
				int take,
				CancellationToken cancellationToken)
		{
				var rows = await dbContext.Worlds
						.AsNoTracking()
						.Where(world =>
								world.Lifecycle == "completed" &&
								world.ContactPreventedAtUtc == null &&
								world.ScenarioDefinitionId != null &&
								// Approved sequence data only: foreign scenario definitions never transition.
								dbContext.ScenarioSequenceEntries.Any(entry =>
										entry.ScenarioDefinitionId == world.ScenarioDefinitionId) &&
								world.Participants.All(participant => participant.ExitedAtUtc == null) &&
								!dbContext.PairTransitions.Any(transition => transition.FromChapterId == world.WorldId))
						.OrderBy(world => world.CompletedAtUtc)
						.ThenBy(world => world.WorldId)
						.Take(take)
						.Select(world => new
						{
								world.WorldId,
								ScenarioDefinitionId = world.ScenarioDefinitionId!,
								Members = world.Participants
										.Where(participant => participant.UserName != null)
										.Select(participant => participant.UserName!)
										.ToList(),
						})
						.ToListAsync(cancellationToken);

				return rows
						.Where(row => row.Members.Count == 2)
						.Select(row => new CompletedChapterRow(
								row.WorldId,
								row.ScenarioDefinitionId,
								ChapterTransitionEngine.BuildPairKey(row.Members.Min()!, row.Members.Max()!),
								row.Members))
						.ToList();
		}

		public async Task<TransitionCommitResult> CommitTransitionAsync(
				TransitionCommit commit,
				CancellationToken cancellationToken)
		{
				var plan = commit.Plan;
				var transitionKey = ChapterTransitionEngine.BuildTransitionKey(
						plan.PairKey,
						plan.FromChapterId,
						plan.SequenceVersion.ToString(System.Globalization.CultureInfo.InvariantCulture));

				await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
				var record = new PairTransitionRecord(
						transitionKey,
						plan.PairKey,
						plan.SequenceId,
						plan.SequenceVersion,
						plan.FromChapterId,
						plan.FromScenarioDefinitionId,
						plan.NextPosition,
						plan.NextScenarioDefinitionId,
						plan.ResultState,
						commit.OccurredAtUtc);

				var inserted = await dbContext.Database.ExecuteSqlAsync(
						$"""
						INSERT INTO "PairTransitions"
								("TransitionKey", "PairKey", "SequenceId", "SequenceVersion", "FromChapterId",
								 "FromScenarioDefinitionId", "NextPosition", "NextScenarioDefinitionId", "ResultState", "CreatedAtUtc")
						VALUES ({transitionKey}, {plan.PairKey}, {plan.SequenceId}, {plan.SequenceVersion},
										{plan.FromChapterId}, {plan.FromScenarioDefinitionId}, {plan.NextPosition},
										{plan.NextScenarioDefinitionId}, {plan.ResultState}, {commit.OccurredAtUtc})
						ON CONFLICT ("TransitionKey") DO NOTHING
						""",
						cancellationToken);

				if (inserted == 0)
				{
						await transaction.RollbackAsync(cancellationToken);
						return new TransitionCommitResult(TransitionCommitStatus.AlreadyApplied, null);
				}

				// Keep the mutable pair-status row in step with the committed transition. The authoritative
				// position always comes from PairTransitions; this row only carries the pause switch.
				var progress = await dbContext.PairProgress
						.SingleOrDefaultAsync(row => row.PairKey == plan.PairKey, cancellationToken);
				if (progress is null)
				{
						dbContext.PairProgress.Add(new PairProgressEntity
						{
								PairKey = plan.PairKey,
								SequenceId = plan.SequenceId,
								SequenceVersion = plan.SequenceVersion,
								Status = "active",
								CurrentChapterId = plan.FromChapterId,
								UpdatedAtUtc = commit.OccurredAtUtc,
						});
				}
				else
				{
						progress.SequenceId = plan.SequenceId;
						progress.SequenceVersion = plan.SequenceVersion;
						progress.CurrentChapterId = plan.FromChapterId;
						progress.UpdatedAtUtc = commit.OccurredAtUtc;
				}

				await dbContext.SaveChangesAsync(cancellationToken);

				// The SignalR invalidation rides the same transaction as the transition: a crash can lose
				// the event only together with the transition, and clients refetch authoritative state.
				if (commit.OutboxEvent is not null)
				{
						dbContext.OutboxEvents.Add(new OutboxEventEntity
						{
								EventId = commit.OutboxEvent.EventId,
								WorldId = commit.OutboxEvent.WorldId,
								Type = commit.OutboxEvent.Type,
								PayloadJson = commit.OutboxEvent.PayloadJson,
								OccurredAtUtc = commit.OutboxEvent.OccurredAtUtc,
								CreatedAtUtc = commit.OccurredAtUtc,
						});
						await dbContext.SaveChangesAsync(cancellationToken);
				}

				await transaction.CommitAsync(cancellationToken);
				return new TransitionCommitResult(TransitionCommitStatus.Committed, record);
		}

		public async Task<int> CancelPendingSchedulesForPairAsync(
				string pairKey,
				string reason,
				DateTimeOffset nowUtc,
				CancellationToken cancellationToken) =>
				await dbContext.ReminderSchedules
						.Where(schedule => schedule.PairKey == pairKey && schedule.State == ReminderStates.Pending)
						.ExecuteUpdateAsync(updates => updates
								.SetProperty(schedule => schedule.State, ReminderStates.Cancelled)
								.SetProperty(schedule => schedule.SuppressionReason, reason)
								.SetProperty(schedule => schedule.NextDueUtc, nowUtc), cancellationToken);

		public async Task<ReminderSettingsRecord> GetSettingsAsync(string userName, CancellationToken cancellationToken)
		{
				var row = await dbContext.ReminderSettings
						.AsNoTracking()
						.SingleOrDefaultAsync(settings => settings.UserName == userName, cancellationToken);
				return row is null
						? new ReminderSettingsRecord(userName, OptIn: false, null, null, null, CapPerPendingItem: 1, DateTimeOffset.UtcNow)
						: new ReminderSettingsRecord(
								row.UserName,
								row.OptIn,
								row.IanaTimeZone,
								row.QuietStartMinutes,
								row.QuietEndMinutes,
								row.CapPerPendingItem,
								row.UpdatedAtUtc);
		}

		public async Task<ReminderSettingsRecord> SaveSettingsAsync(
				ReminderSettingsRecord settings,
				CancellationToken cancellationToken)
		{
				var row = await dbContext.ReminderSettings
						.SingleOrDefaultAsync(existing => existing.UserName == settings.UserName, cancellationToken);
				if (row is null)
				{
						row = new ReminderSettingsEntity { UserName = settings.UserName };
						dbContext.ReminderSettings.Add(row);
				}

				row.OptIn = settings.OptIn;
				row.IanaTimeZone = settings.IanaTimeZone;
				row.QuietStartMinutes = settings.QuietStartMinutes;
				row.QuietEndMinutes = settings.QuietEndMinutes;
				row.CapPerPendingItem = Math.Max(1, settings.CapPerPendingItem);
				row.UpdatedAtUtc = settings.UpdatedAtUtc;
				await dbContext.SaveChangesAsync(cancellationToken);
				return settings;
		}

		public async Task<IReadOnlyList<LiveChapterScanRow>> ListLiveChaptersForScanAsync(
						int take,
						CancellationToken cancellationToken)
		{
						var rows = await dbContext.Worlds
														.AsNoTracking()
														.Where(world =>
																						world.Lifecycle != "completed" &&
																						world.Lifecycle != "ended" &&
																						world.ContactPreventedAtUtc == null &&
																						world.Participants.All(participant => participant.ExitedAtUtc == null))
														.OrderBy(world => world.WorldId)
														.Take(take)
														.Select(world => new
														{
																						world.WorldId,
																						world.Lifecycle,
																						Members = world.Participants
																														.Where(participant => participant.UserName != null && participant.ExitedAtUtc == null)
																														.Select(participant => participant.UserName!)
																														.ToList(),
																						// Only members holding the strict chapter-read consent predicate are
																						// reminder-schedulable; stale-consent members never receive schedules.
																						Schedulable = world.Participants
																														.Where(participant =>
																														participant.ExitedAtUtc == null &&
																														participant.UserName != null &&
																														participant.MembershipStatus == "active" &&
																														participant.ActiveConsentVersion == PairInvitationService.ActiveConsentVersion &&
																														participant.PrivacyVersion == PairInvitationService.CurrentPrivacyVersion &&
																														participant.AdultConfirmed == true &&
																														participant.PrivacyAcknowledged == true &&
																														participant.ParticipantId != null &&
																														participant.JoinedAtUtc != null)
																														.Select(participant => participant.UserName!)
																														.ToList(),
														})
														.ToListAsync(cancellationToken);

						return rows
														.Where(row => row.Members.Count == 2)
														.Select(row => new LiveChapterScanRow(
																						row.WorldId,
																						ChapterTransitionEngine.BuildPairKey(row.Members.Min()!, row.Members.Max()!),
																						row.Lifecycle ?? string.Empty,
																						row.Members,
																						row.Schedulable))
														.ToList();
		}

		public async Task<IReadOnlyList<ChapterPendingActionRow>> ListChapterPendingActionsAsync(
						string chapterId,
						CancellationToken cancellationToken)
		{
						var world = await dbContext.Worlds
														.AsNoTracking()
														.Include(entity => entity.Wishes)
														.Include(entity => entity.FinishRequest)
														.Include(entity => entity.Participants)
														.SingleOrDefaultAsync(entity => entity.WorldId == chapterId, cancellationToken);
						if (world is null || world.ContactPreventedAtUtc is not null)
						{
														return [];
						}

						// Same strict consent predicate as the chapter reads: a stale-consent member is not
						// treated as having a pending shared action and never becomes reminder-schedulable.
						var members = world.Participants
														.Where(participant =>
																						participant.ExitedAtUtc is null &&
																						participant.UserName is not null &&
																						participant.MembershipStatus == "active" &&
																						string.Equals(participant.ActiveConsentVersion, PairInvitationService.ActiveConsentVersion, StringComparison.Ordinal) &&
																						string.Equals(participant.PrivacyVersion, PairInvitationService.CurrentPrivacyVersion, StringComparison.Ordinal) &&
																						participant.AdultConfirmed == true &&
																						participant.PrivacyAcknowledged == true &&
																						participant.ParticipantId is not null &&
																						participant.JoinedAtUtc is not null)
														.Select(participant => participant.UserName!)
														.OrderBy(userName => userName)
														.ToList();
						if (members.Count != 2)
						{
														return [];
						}

						var participantIds = world.Participants
														.Where(participant => participant.ExitedAtUtc is null && participant.ParticipantId is not null)
														.ToDictionary(
																						participant => participant.UserName!,
																						participant => participant.ParticipantId!,
																						StringComparer.Ordinal);

						var pending = new List<ChapterPendingActionRow>();

						var wishes = world.Wishes
														.Where(wish => wish.Status == "submitted")
														.Select(wish => wish.ParticipantId)
														.ToHashSet(StringComparer.Ordinal);
						if (wishes.Count > 0)
						{
														foreach (var member in members)
														{
																						if (participantIds.TryGetValue(member, out var memberParticipantId) &&
																														!wishes.Contains(memberParticipantId))
																						{
																														pending.Add(new ChapterPendingActionRow(member, "wishes", ReminderKinds.WishesPending));
																						}
														}
						}

				var proposal = await dbContext.Purchases
						.AsNoTracking()
						.Where(purchase => purchase.WorldId == chapterId && purchase.Status == "pending")
						.SingleOrDefaultAsync(cancellationToken);
				if (proposal is not null && participantIds.ContainsKey(proposal.ProposedBy))
				{
						var partner = members.First(member => !string.Equals(member, proposal.ProposedBy, StringComparison.Ordinal));
						pending.Add(new ChapterPendingActionRow(partner, proposal.PurchaseId.ToString("D"), ReminderKinds.ProposalPending));
				}

				if (world.FinishRequest is not null &&
						string.Equals(world.FinishRequest.Status, "requested", StringComparison.Ordinal))
				{
						var partner = members.First(member =>
								participantIds[member] != world.FinishRequest.RequestedByParticipantId);
						pending.Add(new ChapterPendingActionRow(
								partner,
								world.FinishRequest.FinishRequestId.ToString("D"),
								ReminderKinds.FinishPending));
				}

				return pending;
		}

		public async Task<bool> UpsertDueScheduleAsync(ReminderScheduleUpsert upsert, CancellationToken cancellationToken)
		{
				var inserted = await dbContext.Database.ExecuteSqlAsync(
						$"""
						INSERT INTO "ReminderSchedules"
								("ScheduleId", "PairKey", "ChapterId", "PendingItemId", "Kind", "ParticipantUserName",
								 "DueUtc", "NextDueUtc", "State", "DeliveryAttempts", "CreatedAtUtc")
						VALUES ({Guid.NewGuid()}, {upsert.PairKey}, {upsert.ChapterId}, {upsert.PendingItemId},
										{upsert.Kind}, {upsert.ParticipantUserName}, {upsert.DueUtc}, {upsert.DueUtc},
										'pending', 0, {upsert.CreatedAtUtc})
						ON CONFLICT ("ParticipantUserName", "PendingItemId", "Kind") DO NOTHING
						""",
						cancellationToken);
				return inserted > 0;
		}

		public async Task<int> CancelPendingScheduleAsync(
				string participantUserName,
				string pendingItemId,
				string kind,
				string reason,
				DateTimeOffset nowUtc,
				CancellationToken cancellationToken) =>
				await dbContext.ReminderSchedules
						.Where(schedule =>
								schedule.ParticipantUserName == participantUserName &&
								schedule.PendingItemId == pendingItemId &&
								schedule.Kind == kind &&
								schedule.State == ReminderStates.Pending)
						.ExecuteUpdateAsync(updates => updates
								.SetProperty(schedule => schedule.State, ReminderStates.Cancelled)
								.SetProperty(schedule => schedule.SuppressionReason, reason)
								.SetProperty(schedule => schedule.NextDueUtc, nowUtc), cancellationToken);

		public async Task<int> CancelPendingSchedulesNotInAsync(
				string participantUserName,
				string chapterId,
				IReadOnlyList<string> keepPendingItemIds,
				string reason,
				DateTimeOffset nowUtc,
				CancellationToken cancellationToken)
		{
				var keep = keepPendingItemIds.Distinct().ToList();
				return await dbContext.ReminderSchedules
						.Where(schedule =>
								schedule.ParticipantUserName == participantUserName &&
								schedule.ChapterId == chapterId &&
								schedule.State == ReminderStates.Pending &&
								!keep.Contains(schedule.PendingItemId))
						.ExecuteUpdateAsync(updates => updates
								.SetProperty(schedule => schedule.State, ReminderStates.Cancelled)
								.SetProperty(schedule => schedule.SuppressionReason, reason)
								.SetProperty(schedule => schedule.NextDueUtc, nowUtc), cancellationToken);
		}

		public async Task<IReadOnlyList<DueReminderRow>> ListDueSchedulesAsync(
				DateTimeOffset nowUtc,
				int take,
				CancellationToken cancellationToken)
		{
				var rows = await dbContext.ReminderSchedules
						.AsNoTracking()
						.Where(schedule => schedule.State == ReminderStates.Pending && schedule.NextDueUtc <= nowUtc)
						.OrderBy(schedule => schedule.NextDueUtc)
						.ThenBy(schedule => schedule.ScheduleId)
						.Take(take)
						.ToListAsync(cancellationToken);
				if (rows.Count == 0)
				{
						return [];
				}

				var participantNames = rows
						.Select(schedule => schedule.ParticipantUserName)
						.Distinct()
						.ToList();
				var settings = await dbContext.ReminderSettings
						.AsNoTracking()
						.Where(row => participantNames.Contains(row.UserName))
						.ToDictionaryAsync(row => row.UserName, cancellationToken);
				var pairKeys = rows.Select(schedule => schedule.PairKey).Distinct().ToList();
				var pairStatuses = await dbContext.PairProgress
						.AsNoTracking()
						.Where(progress => pairKeys.Contains(progress.PairKey))
						.ToDictionaryAsync(progress => progress.PairKey, progress => progress.Status, cancellationToken);
				var chapterIds = rows.Select(schedule => schedule.ChapterId).Distinct().ToList();
				var contactPrevented = await dbContext.Worlds
						.AsNoTracking()
						.Where(world => chapterIds.Contains(world.WorldId))
						.ToDictionaryAsync(world => world.WorldId, world => world.ContactPreventedAtUtc, cancellationToken);

				return rows
						.Select(schedule =>
						{
								settings.TryGetValue(schedule.ParticipantUserName, out var settingRow);
								var settingsRecord = settingRow is null
										? new ReminderSettingsRecord(
												schedule.ParticipantUserName,
												OptIn: false,
												null,
												null,
												null,
												CapPerPendingItem: 1,
												DateTimeOffset.UtcNow)
										: new ReminderSettingsRecord(
												settingRow.UserName,
												settingRow.OptIn,
												settingRow.IanaTimeZone,
												settingRow.QuietStartMinutes,
												settingRow.QuietEndMinutes,
												settingRow.CapPerPendingItem,
												settingRow.UpdatedAtUtc);
								return new DueReminderRow(
										schedule.ScheduleId,
										schedule.PairKey,
										schedule.ChapterId,
										schedule.PendingItemId,
										schedule.Kind,
										schedule.ParticipantUserName,
										settingsRecord,
										pairStatuses.GetValueOrDefault(schedule.PairKey, "active"),
										contactPrevented.TryGetValue(schedule.ChapterId, out var prevented) && prevented is not null,
										schedule.DeliveryAttempts,
										settingsRecord.CapPerPendingItem,
										schedule.NextDueUtc);
						})
						.ToList();
		}

		public async Task<bool> DeliverReminderAsync(
				Guid scheduleId,
				ReminderDeliveryRecord delivery,
				OutboxEventRecord outboxEvent,
				DateTimeOffset nowUtc,
				CancellationToken cancellationToken)
		{
				await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

				// Atomic claim: exactly one writer flips the schedule pending -> delivered (FR-206).
				var claimed = await dbContext.ReminderSchedules
						.Where(schedule => schedule.ScheduleId == scheduleId && schedule.State == ReminderStates.Pending)
						.ExecuteUpdateAsync(updates => updates
								.SetProperty(schedule => schedule.State, ReminderStates.Delivered)
								.SetProperty(schedule => schedule.DeliveredAtUtc, nowUtc)
								.SetProperty(schedule => schedule.DeliveryAttempts, schedule => schedule.DeliveryAttempts + 1)
								.SetProperty(schedule => schedule.NextDueUtc, nowUtc), cancellationToken);
				if (claimed == 0)
				{
						await transaction.RollbackAsync(cancellationToken);
						return false;
				}

				// A legitimate retry that crashed after the claim inserts idempotently: the unique
				// (participant, pendingItem, kind) index can never produce a second in-app item.
				var deliveryInserted = await dbContext.Database.ExecuteSqlAsync(
						$"""
						INSERT INTO "ReminderDeliveries"
								("DeliveryId", "ParticipantUserName", "PairKey", "ChapterId", "PendingItemId", "Kind",
								 "MessageKey", "CreatedAtUtc")
						VALUES ({delivery.DeliveryId}, {delivery.ParticipantUserName}, {delivery.PairKey},
										{delivery.ChapterId}, {delivery.PendingItemId}, {delivery.Kind},
										{delivery.MessageKey}, {delivery.CreatedAtUtc})
						ON CONFLICT ("ParticipantUserName", "PendingItemId", "Kind") DO NOTHING
						""",
						cancellationToken);
				if (deliveryInserted == 0)
				{
						await transaction.RollbackAsync(cancellationToken);
						return false;
				}

				dbContext.OutboxEvents.Add(new OutboxEventEntity
				{
						EventId = outboxEvent.EventId,
						WorldId = outboxEvent.WorldId,
						Type = outboxEvent.Type,
						PayloadJson = outboxEvent.PayloadJson,
						OccurredAtUtc = outboxEvent.OccurredAtUtc,
						CreatedAtUtc = nowUtc,
				});
				await dbContext.SaveChangesAsync(cancellationToken);
				await transaction.CommitAsync(cancellationToken);
				return true;
		}

		public async Task<bool> DeferScheduleAsync(
				Guid scheduleId,
				DateTimeOffset nextDueUtc,
				CancellationToken cancellationToken)
		{
				var updated = await dbContext.ReminderSchedules
						.Where(schedule => schedule.ScheduleId == scheduleId && schedule.State == ReminderStates.Pending)
						.ExecuteUpdateAsync(updates => updates
								.SetProperty(schedule => schedule.NextDueUtc, nextDueUtc), cancellationToken);
				return updated > 0;
		}

		public async Task<bool> SuppressScheduleAsync(
				Guid scheduleId,
				string reason,
				DateTimeOffset nowUtc,
				CancellationToken cancellationToken)
		{
				var updated = await dbContext.ReminderSchedules
						.Where(schedule => schedule.ScheduleId == scheduleId && schedule.State == ReminderStates.Pending)
						.ExecuteUpdateAsync(updates => updates
								.SetProperty(schedule => schedule.State, ReminderStates.Suppressed)
								.SetProperty(schedule => schedule.SuppressionReason, reason)
								.SetProperty(schedule => schedule.NextDueUtc, nowUtc), cancellationToken);
				return updated > 0;
		}

		public async Task<IReadOnlyList<ReminderDeliveryRecord>> ListDeliveriesAsync(
				string participantUserName,
				int take,
				CancellationToken cancellationToken)
		{
				var rows = await dbContext.ReminderDeliveries
						.AsNoTracking()
						.Where(delivery => delivery.ParticipantUserName == participantUserName)
						.OrderByDescending(delivery => delivery.CreatedAtUtc)
						.ThenBy(delivery => delivery.DeliveryId)
						.Take(take)
						.ToListAsync(cancellationToken);
				return rows
						.Select(row => new ReminderDeliveryRecord(
								row.DeliveryId,
								row.ParticipantUserName,
								row.PairKey,
								row.ChapterId,
								row.PendingItemId,
								row.Kind,
								row.MessageKey,
								row.CreatedAtUtc))
						.ToList();
		}

		private static PairTransitionRecord ToRecord(PairTransitionEntity row) => new(
				row.TransitionKey,
				row.PairKey,
				row.SequenceId,
				row.SequenceVersion,
				row.FromChapterId,
				row.FromScenarioDefinitionId,
				row.NextPosition,
				row.NextScenarioDefinitionId,
				row.ResultState,
				row.CreatedAtUtc);
}
