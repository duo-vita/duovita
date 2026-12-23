using System.Text.Json;
using DuoVita.Application;
using DuoVita.Contracts;
using DuoVita.GrainInterfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Orleans;
using Orleans.Runtime;

namespace DuoVita.Grains;

/// <summary>
/// #53 durable catch-up + reminder scanner (FR-203). All decisions come from persisted state, so a
/// crash mid-scan leaves pending work untouched and the next tick resumes with identical results;
/// the (pairKey, fromChapterId, sequenceVersion) transition key and the (participant, pendingItem,
/// kind) schedule key make every effect exactly-once under Orleans single activation. Reminders are
/// scheduled only for members holding the strict chapter-read consent predicate; a member whose
/// consent goes stale has pending schedules cancelled on the next tick. The scan
/// never invents content: it emits state codes and localization keys only (FR-208, FR-209).
/// </summary>
public sealed class ProgressionScannerGrain(
		IProgressionStore progressionStore,
		IOptions<Application.ReminderOptions> reminderOptions,
		TimeProvider timeProvider,
		ILogger<ProgressionScannerGrain> logger) : Grain, IProgressionScannerGrain, IRemindable
{
		private const string ScanReminderName = "progression-scan";

		private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

		public override async Task OnActivateAsync(CancellationToken cancellationToken)
		{
				await base.OnActivateAsync(cancellationToken);
				await EnsureStartedAsync(cancellationToken);
		}

		public async Task EnsureStartedAsync(CancellationToken cancellationToken)
		{
				var existing = await this.GetReminder(ScanReminderName, cancellationToken);
				if (existing is not null)
				{
						return;
				}

				await this.RegisterOrUpdateReminder(
						ScanReminderName,
						reminderOptions.Value.ScanInterval,
						reminderOptions.Value.ScanInterval,
						cancellationToken);
				logger.LogInformation(
						"Progression scanner reminder registered with period {ScanInterval}",
						reminderOptions.Value.ScanInterval);
		}

		public async Task ReceiveReminder(string reminderName, TickStatus status)
		{
				if (!string.Equals(reminderName, ScanReminderName, StringComparison.Ordinal))
				{
						return;
				}

				await ScanOnceAsync(CancellationToken.None);
		}

		public async Task<ProgressionScanResult> ScanOnceAsync(CancellationToken cancellationToken)
		{
				var now = timeProvider.GetUtcNow();
				var options = reminderOptions.Value;
				var transitionsCommitted = 0;
				var transitionsAlreadyApplied = 0;
				var schedulesCreated = 0;
				var delivered = 0;
				var deferred = 0;
				var suppressed = 0;
				var skipped = 0;

				// 1. Transition catch-up (FR-203): complete the missed chapter transitions exactly once.
				var sequence = await progressionStore.LoadLatestSequenceAsync(cancellationToken);
				if (sequence is not null)
				{
						var completed = await progressionStore.ListCompletedChaptersPendingTransitionAsync(
								options.BatchSize,
								cancellationToken);
						foreach (var chapter in completed)
						{
								var plan = ChapterTransitionEngine.PlanNextTransition(
										sequence,
										chapter.PairKey,
										chapter.ChapterId,
										chapter.ScenarioDefinitionId);
								if (plan is null)
								{
										continue;
								}

								var nowUtc = timeProvider.GetUtcNow();
								var commit = await progressionStore.CommitTransitionAsync(
										new TransitionCommit(plan, nowUtc, BuildTransitionOutboxEvent(plan, nowUtc)),
										cancellationToken);
								switch (commit.Status)
								{
										case TransitionCommitStatus.Committed:
												transitionsCommitted++;
												logger.LogInformation(
														"Progression transition committed for chapter {ChapterId} with result {ResultState}",
														chapter.ChapterId,
														plan.ResultState);
												break;
										case TransitionCommitStatus.AlreadyApplied:
												// A racing trigger (completion event, other scan, explicit action) won: this
												// tick is an idempotent no-op for the same chapter (SC-201).
												transitionsAlreadyApplied++;
												break;
								}
						}
				}

				// 2. Reminder scheduling: create due schedules only for opted-in participants with
				// pending actions AND current consent (the strict chapter-read predicate); resolved
				// or stale-consent members' schedules are cancelled below.
				var liveChapters = await progressionStore.ListLiveChaptersForScanAsync(
								options.BatchSize,
								cancellationToken);
				foreach (var chapter in liveChapters)
				{
								var pendingActions = await progressionStore.ListChapterPendingActionsAsync(
												chapter.ChapterId,
												cancellationToken);
								var pendingByParticipant = pendingActions
												.GroupBy(action => action.ParticipantUserName, StringComparer.Ordinal)
												.ToDictionary(group => group.Key, group => group.ToList(), StringComparer.Ordinal);

								foreach (var member in chapter.SchedulableUserNames)
								{
												var settings = await progressionStore.GetSettingsAsync(member, cancellationToken);
												var pending = pendingByParticipant.TryGetValue(member, out var pendingActionsForMember)
																? pendingActionsForMember
																: [];

												// Schedules exist only for opted-in participants with a usable IANA zone (FR-204):
												// nobody receives a reminder they never asked for, and a later opt-in starts
												// receiving reminders from the next tick without any backlog.
												var canSchedule = settings.OptIn && QuietHours.IsValidTimeZone(settings.IanaTimeZone);
												if (canSchedule)
												{
																foreach (var action in pending)
																{
																				var created = await progressionStore.UpsertDueScheduleAsync(
																								new ReminderScheduleUpsert(
																												chapter.PairKey,
																												chapter.ChapterId,
																												action.ParticipantUserName,
																												action.PendingItemId,
																												action.Kind,
																												now.Add(options.DeliveryDelay),
																												now),
																								cancellationToken);
																				if (created)
																				{
																								schedulesCreated++;
																				}
																}
												}
								}

								// A pending item that resolved without delivery, or a member whose consent went
								// stale (empty pending list), gets its schedules cancelled here (FR-207).
								foreach (var member in chapter.MemberUserNames)
								{
												var keepPendingItemIds = pendingByParticipant.TryGetValue(member, out var memberPendingActions)
																? memberPendingActions.Select(action => action.PendingItemId).ToList()
																: [];
												skipped += await progressionStore.CancelPendingSchedulesNotInAsync(
																member,
																chapter.ChapterId,
																keepPendingItemIds,
																ReminderSuppressionReasons.Resolved,
																now,
																cancellationToken);
								}
				}

				// 3. Reminder delivery: each candidate re-checks opt-in, quiet hours, pause and the #52
				// terminal-contact flag before the atomic claim (FR-204/205/206/207).
				var due = await progressionStore.ListDueSchedulesAsync(now, options.BatchSize, cancellationToken);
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
										var deliveredNow = await progressionStore.DeliverReminderAsync(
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
												BuildReminderOutboxEvent(candidate, now),
												now,
												cancellationToken);
										if (deliveredNow)
										{
												delivered++;
												logger.LogInformation(
														"In-app reminder delivered to {Participant} for chapter {ChapterId} kind {Kind}",
														candidate.ParticipantUserName,
														candidate.ChapterId,
														candidate.Kind);
										}
										else
										{
												// Another writer claimed the schedule first: exactly-once holds (SC-202).
												skipped++;
										}

										break;
								case ReminderAction.Defer:
										if (await progressionStore.DeferScheduleAsync(candidate.ScheduleId, decision.NextDueUtc!.Value, cancellationToken))
										{
												deferred++;
										}

										break;
								case ReminderAction.Suppress:
										if (candidate.ContactPrevented)
										{
												await progressionStore.CancelPendingSchedulesForPairAsync(
														candidate.PairKey,
														decision.Reason,
														now,
														cancellationToken);
										}
										else if (await progressionStore.SuppressScheduleAsync(candidate.ScheduleId, decision.Reason, now, cancellationToken))
										{
												suppressed++;
										}

										break;
								case ReminderAction.Skip:
										// Opt-out or unusable configuration: nothing delivered now, and the schedule
										// stays pending so a later opt-in resumes without a second schedule row.
										if (await progressionStore.DeferScheduleAsync(
														candidate.ScheduleId,
														now.Add(reminderOptions.Value.ScanInterval),
														cancellationToken))
										{
												skipped++;
										}

										break;
						}
				}

				return new ProgressionScanResult(
						transitionsCommitted,
						transitionsAlreadyApplied,
						schedulesCreated,
						delivered,
						deferred,
						suppressed,
						skipped);
		}

		private static OutboxEventRecord BuildTransitionOutboxEvent(TransitionPlan plan, DateTimeOffset occurredAtUtc) =>
				new(
						Guid.NewGuid(),
						plan.FromChapterId,
						SignalRWorldEventTypes.ProgressionChanged,
						JsonSerializer.Serialize(
								new SignalRWorldEvent(
										SignalRWorldEventTypes.ProgressionChanged,
										plan.FromChapterId,
										0,
										null,
										null,
										occurredAtUtc),
								JsonOptions),
						occurredAtUtc);

		private static OutboxEventRecord BuildReminderOutboxEvent(DueReminderRow candidate, DateTimeOffset occurredAtUtc) =>
				new(
						Guid.NewGuid(),
						candidate.ChapterId,
						SignalRWorldEventTypes.ProgressionReminderDelivered,
						JsonSerializer.Serialize(
								new SignalRWorldEvent(
										SignalRWorldEventTypes.ProgressionReminderDelivered,
										candidate.ChapterId,
										0,
										null,
										null,
										occurredAtUtc),
								JsonOptions),
						occurredAtUtc);
}
