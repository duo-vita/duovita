namespace DuoVita.Application;

/// <summary>One privacy-safe product event ready for storage (FR-304/305).</summary>
public sealed record ProductEventDraft(
		Guid EventId,
		string IdempotencyKey,
		string? ChapterId,
		string EventName,
		string? ParticipantRef,
		DateTimeOffset OccurredAtUtc,
		string PayloadJson);

/// <summary>One optional private feedback answer (FR-301).</summary>
public sealed record FeedbackSubmission(
		Guid AnswerId,
		string ChapterId,
		string ParticipantRef,
		string Choice,
		string IdempotencyKey,
		DateTimeOffset SubmittedAtUtc,
		DateTimeOffset RetentionClosesAtUtc);

public enum FeedbackCommitStatus
{
		/// <summary>A new active answer was recorded, superseding any earlier one.</summary>
		Recorded,

		/// <summary>The same answer id was replayed; the stored row stays authoritative.</summary>
		Replayed,
}

public sealed record FeedbackCommitResult(
    FeedbackCommitStatus Status,
    DateTimeOffset SubmittedAtUtc,
    bool SupersededPreviousAnswer);

public enum ProductEventRecordStatus
{
		/// <summary>The event row was inserted.</summary>
		Recorded,

		/// <summary>An event with the same idempotency key already existed; the retry collapsed (FR-305).</summary>
		Duplicate,
}

/// <summary>Aggregate pilot report query result: counts and distributions only (FR-306).</summary>
public sealed record PilotReportData(
		int CohortSize,
		IReadOnlyList<(string EventName, DateOnly Day, int Count)> EventCounts,
		IReadOnlyList<(string Choice, int Count)> FeedbackChoiceCounts);

/// <summary>
/// Durable port for #54 measurement storage. Feedback answers and events are stored with
/// pseudonymous references; writes are idempotent; nothing here ever carries message text, wish
/// content or direct identities (constitution §III, FR-304).
/// </summary>
public interface IMeasurementStore
{
		/// <summary>
		/// Atomically supersedes the participant's previous active answer (if any) with the new one and
		/// records the feedback_submitted event in one transaction (FR-301/305). A replayed answer id
		/// returns the stored result without a second write.
		/// </summary>
		Task<FeedbackCommitResult> SubmitFeedbackAsync(FeedbackSubmission submission, CancellationToken cancellationToken);

		/// <summary>Idempotent event insert: a repeated idempotency key collapses to one row (FR-305).</summary>
		Task<ProductEventRecordStatus> RecordEventAsync(ProductEventDraft draft, CancellationToken cancellationToken);

		/// <summary>
		/// Pure aggregate query over stored events for the closed day window [fromDay, toDay]: the
		/// distinct-chapter cohort size plus per-(event, day) and per-choice counts. Reproducible from
		/// the same stored events (FR-306).
		/// </summary>
		Task<PilotReportData> LoadPilotReportAsync(DateOnly fromDay, DateOnly toDay, CancellationToken cancellationToken);

		/// <summary>
		/// Chapter-deletion hook: removes the chapter's feedback answers and product events without
		/// relying on foreign keys, leaving no dangling references (FR-307).
		/// </summary>
		Task<int> DeleteChapterRecordsAsync(string chapterId, CancellationToken cancellationToken);
}

/// <summary>
/// Maps outbox rows onto the approved product event vocabulary inside the existing relay (FR-303/305).
/// Outbox types with no vocabulary entry are deliberately skipped; nothing outside the vocabulary is
/// ever emitted. Ingestion is idempotent per outbox event id.
/// </summary>
public interface IProductEventIngest
{
		/// <summary>Returns true when the outbox event mapped onto the vocabulary and was stored (or had already been).</summary>
		Task<bool> IngestAsync(OutboxEventRecord record, CancellationToken cancellationToken);
}
