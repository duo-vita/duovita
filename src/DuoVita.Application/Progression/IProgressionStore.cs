namespace DuoVita.Application;

/// <summary>Port for #53 progression persistence: transitions, pair progress and reminders.</summary>
/// Implementations commit every write atomically; the pair-transition row's primary key is the
/// transition idempotency key, so racing scanners converge on exactly one committed transition.
public interface IProgressionStore
{
		/// <summary>Latest approved sequence snapshot, or null when no sequence data is seeded.</summary>
		Task<ScenarioSequenceSnapshot?> LoadLatestSequenceAsync(CancellationToken cancellationToken);

		Task<PairStatusRecord?> GetPairStatusAsync(string pairKey, CancellationToken cancellationToken);

		/// <summary>Upserter for the mutable pair lifecycle switch (active/paused, FR-207).</summary>
		Task<bool> SavePairStatusAsync(string pairKey, string status, DateTimeOffset nowUtc, CancellationToken cancellationToken);

		/// <summary>Latest committed transition for one pair, or null before any transition.</summary>
		Task<PairTransitionRecord?> GetLatestTransitionAsync(string pairKey, CancellationToken cancellationToken);

		/// <summary>
		/// Completed chapters that have no committed transition for (pairKey, chapterId, sequence
		/// version) yet: the durable catch-up input. Rows carry the two member user names.
		/// </summary>
		Task<IReadOnlyList<CompletedChapterRow>> ListCompletedChaptersPendingTransitionAsync(
				int take,
				CancellationToken cancellationToken);

		/// <summary>
		/// Commits one transition atomically: the PairTransitions insert is the idempotency guard;
		/// when the key already exists the call returns AlreadyApplied without any second write.
		/// </summary>
		Task<TransitionCommitResult> CommitTransitionAsync(TransitionCommit commit, CancellationToken cancellationToken);

		/// <summary>Contact prevention cancels all pending reminder schedules for the pair (FR-207).</summary>
		Task<int> CancelPendingSchedulesForPairAsync(string pairKey, string reason, DateTimeOffset nowUtc, CancellationToken cancellationToken);

		Task<ReminderSettingsRecord> GetSettingsAsync(string userName, CancellationToken cancellationToken);

		Task<ReminderSettingsRecord> SaveSettingsAsync(ReminderSettingsRecord settings, CancellationToken cancellationToken);

		/// <summary>Live, contact-not-prevented chapters: <see cref="LiveChapterScanRow.MemberUserNames"/> are all
		/// non-exited members (used for schedule cancellation); <see cref="LiveChapterScanRow.SchedulableUserNames"/>
		/// are only members holding the strict chapter-read consent predicate (used for scheduling).</summary>
		Task<IReadOnlyList<LiveChapterScanRow>> ListLiveChaptersForScanAsync(int take, CancellationToken cancellationToken);

		/// <summary>Per-participant pending actions derived from the chapter snapshot (wishes/proposal/finish).</summary>
		Task<IReadOnlyList<ChapterPendingActionRow>> ListChapterPendingActionsAsync(
				string chapterId,
				CancellationToken cancellationToken);

		/// <summary>
		/// Inserts the due schedule for (participant, pendingItem, kind) unless one already exists in a
		/// non-terminal state; returns false when a row already exists or the item was resolved.
		/// </summary>
		Task<bool> UpsertDueScheduleAsync(ReminderScheduleUpsert upsert, CancellationToken cancellationToken);

		/// <summary>Cancels pending schedules whose pending action no longer exists.</summary>
		Task<int> CancelPendingScheduleAsync(
				string participantUserName,
				string pendingItemId,
				string kind,
				string reason,
				DateTimeOffset nowUtc,
				CancellationToken cancellationToken);

		/// <summary>
		/// Cancels one participant's pending schedules in one chapter whose pending item is not in
		/// <paramref name="keepPendingItemIds"/> (the action resolved without a delivery, FR-207).
		/// </summary>
		Task<int> CancelPendingSchedulesNotInAsync(
				string participantUserName,
				string chapterId,
				IReadOnlyList<string> keepPendingItemIds,
				string reason,
				DateTimeOffset nowUtc,
				CancellationToken cancellationToken);

		/// <summary>Pending schedules whose effective due instant has passed, with their settings.</summary>
		Task<IReadOnlyList<DueReminderRow>> ListDueSchedulesAsync(DateTimeOffset nowUtc, int take, CancellationToken cancellationToken);

		/// <summary>
		/// Atomic delivery: claims the schedule (pending → delivered), inserts the persisted in-app
		/// item and writes the outbox event in one transaction. Returns false when the schedule was
		/// claimed or cancelled by another writer (exactly-once, FR-206).
		/// </summary>
		Task<bool> DeliverReminderAsync(
				Guid scheduleId,
				ReminderDeliveryRecord delivery,
				OutboxEventRecord outboxEvent,
				DateTimeOffset nowUtc,
				CancellationToken cancellationToken);

		Task<bool> DeferScheduleAsync(Guid scheduleId, DateTimeOffset nextDueUtc, CancellationToken cancellationToken);

		Task<bool> SuppressScheduleAsync(Guid scheduleId, string reason, DateTimeOffset nowUtc, CancellationToken cancellationToken);

		/// <summary>In-app reminder items for one participant (FR-210 read path).</summary>
		Task<IReadOnlyList<ReminderDeliveryRecord>> ListDeliveriesAsync(string participantUserName, int take, CancellationToken cancellationToken);
}

public sealed record PairStatusRecord(string PairKey, string Status);

public sealed record PairTransitionRecord(
		string TransitionKey,
		string PairKey,
		string SequenceId,
		int SequenceVersion,
		string FromChapterId,
		string FromScenarioDefinitionId,
		int NextPosition,
		string? NextScenarioDefinitionId,
		string ResultState,
		DateTimeOffset CreatedAtUtc);

public sealed record CompletedChapterRow(
		string ChapterId,
		string ScenarioDefinitionId,
		string PairKey,
		IReadOnlyList<string> MemberUserNames);

public sealed record TransitionCommit(
		TransitionPlan Plan,
		DateTimeOffset OccurredAtUtc,
		OutboxEventRecord? OutboxEvent = null);

public enum TransitionCommitStatus
{
		Committed,
		AlreadyApplied,
}

public sealed record TransitionCommitResult(TransitionCommitStatus Status, PairTransitionRecord? Transition);

public sealed record ReminderSettingsRecord(
		string UserName,
		bool OptIn,
		string? IanaTimeZone,
		int? QuietStartMinutes,
		int? QuietEndMinutes,
		int CapPerPendingItem,
		DateTimeOffset UpdatedAtUtc);

public sealed record LiveChapterScanRow(
		string ChapterId,
		string PairKey,
		string Lifecycle,
		IReadOnlyList<string> MemberUserNames,
		IReadOnlyList<string> SchedulableUserNames);

/// <summary>One pending action awaiting one participant inside one chapter.</summary>
public sealed record ChapterPendingActionRow(
		string ParticipantUserName,
		string PendingItemId,
		string Kind);

public sealed record ReminderScheduleUpsert(
		string PairKey,
		string ChapterId,
		string ParticipantUserName,
		string PendingItemId,
		string Kind,
		DateTimeOffset DueUtc,
		DateTimeOffset CreatedAtUtc);

public sealed record DueReminderRow(
		Guid ScheduleId,
		string PairKey,
		string ChapterId,
		string PendingItemId,
		string Kind,
		string ParticipantUserName,
		ReminderSettingsRecord Settings,
		string PairStatus,
		bool ContactPrevented,
		int DeliveryAttempts,
		int CapPerPendingItem,
		DateTimeOffset DueUtc);

/// <summary>The persisted in-app reminder item (FR-210).</summary>
public sealed record ReminderDeliveryRecord(
		Guid DeliveryId,
		string ParticipantUserName,
		string PairKey,
		string ChapterId,
		string PendingItemId,
		string Kind,
		string MessageKey,
		DateTimeOffset CreatedAtUtc);
