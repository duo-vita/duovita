using DuoVita.Domain;

namespace DuoVita.Application;

/// <summary>One durable integration event written in the same transaction as the world state.</summary>
public sealed record OutboxEventRecord(
    Guid EventId,
    string WorldId,
    string Type,
    string PayloadJson,
    DateTimeOffset OccurredAtUtc);

/// <summary>
/// Stored idempotent response for a world operation and client key. Idempotency keys are scoped to
/// the acting participant: a key recorded by one participant is never replayed to another.
/// </summary>
public sealed record IdempotencyRecord(
    string WorldId,
    string Operation,
    string Key,
    string? Actor,
    string? RequestFingerprint,
    string ResponseJson,
    int StatusCode,
    DateTimeOffset CreatedAtUtc);

/// <summary>Atomic world change: aggregate version, chapter children, purchase history, outbox event and idempotency.</summary>
public sealed record WorldCommit(
    World World,
    long ExpectedVersion,
    Purchase? Purchase,
    OutboxEventRecord? OutboxEvent,
    IdempotencyRecord? Idempotency);

public enum WorldCommitStatus
{
    Committed,
    VersionConflict,
    IdempotencyConflict,
}

public sealed record WorldCommitResult(WorldCommitStatus Status, IdempotencyRecord? ExistingIdempotency);

/// <summary>One persisted chapter message; seq is assigned by the grain as the authoritative order.</summary>
public sealed record ChapterMessageRecord(
    Guid MessageId,
    string ChapterId,
    long Seq,
    string SenderUserName,
    string SenderParticipantId,
    string Body,
    DateTimeOffset CreatedAtUtc);

/// <summary>Atomic chapter message insert: message row and idempotency entry in one transaction.</summary>
public sealed record ChapterMessageCommit(
    ChapterMessageRecord Message,
    string IdempotencyKey,
    string RequestFingerprint,
    OutboxEventRecord? OutboxEvent);

public enum ChapterMessageCommitStatus
{
    Committed,

    /// <summary>The chapter contact became terminal between the grain check and the commit.</summary>
    ContactPrevented,

    /// <summary>Legitimate retry: the stored response (seq) is returned without a new write.</summary>
    Replayed,
    IdempotencyConflict,
}

/// <summary>Stable idempotency operation names for chapter communication.</summary>
public static class ChapterCommunicationOperations
{
    public const string SendMessage = "chapter:message:send";
}

public sealed record ChapterMessageCommitResult(ChapterMessageCommitStatus Status, long? ReplayedSeq);

/// <summary>One participant report with minimal evidence (ids, reason, reporter, timestamps).</summary>
public sealed record ChapterReportRecord(
    Guid ReportId,
    string ChapterId,
    string ReporterUserName,
    string ReporterParticipantId,
    string ReasonCode,
    IReadOnlyList<Guid> MessageIds,
    DateTimeOffset CreatedAtUtc);
/// <summary>Admin resolution of one report; the decision note is stored with the minimal record.</summary>
public sealed record ChapterReportResolution(
    Guid ReportId,
    string AdminUserName,
    string DecisionNote,
    DateTimeOffset ResolvedAtUtc);

/// <summary>Operator audit trail entry (FR-110): who did what to which subject, ids only.</summary>
public sealed record OperatorAuditEntry(
    Guid AuditEntryId,
    string ActorUserName,
    string Action,
    string SubjectId,
    DateTimeOffset CreatedAtUtc);

/// <summary>
/// Persistence port used by the world grain. The single durable writer commits state and outbox
/// in one PostgreSQL transaction; infrastructure provides the EF Core implementation. A duplicate
/// idempotency key from another participant is reported as IdempotencyConflict without the stored
/// response, so the caller can only replay its own recorded result.
/// </summary>
public interface IWorldStateStore
{
    Task<World?> LoadAsync(string worldId, CancellationToken cancellationToken);

    Task<IdempotencyRecord?> FindIdempotencyAsync(
        string worldId,
        string operation,
        string key,
        CancellationToken cancellationToken);

    Task<WorldCommitResult> CommitAsync(WorldCommit commit, CancellationToken cancellationToken);

    /// <summary>
    /// Inserts one chapter message plus its idempotency entry (and any outbox event) atomically.
    /// The terminal-contact state is re-checked inside the transaction so a block/exit racing an
    /// in-flight send deterministically rejects the send at commit time (FR-105, FR-107).
    /// </summary>
    Task<ChapterMessageCommitResult> CommitChapterMessageAsync(
        ChapterMessageCommit commit,
        CancellationToken cancellationToken);

    /// <summary>
    /// Inserts one participant report atomically and enforces the per-reporter fixed-window rate
    /// limit inside the same transaction. Returns false when the reporter exceeded the limit.
    /// </summary>
    Task<bool> CommitChapterReportAsync(
        ChapterReportRecord report,
        int rateLimit,
        TimeSpan rateLimitWindow,
        CancellationToken cancellationToken);

    /// <summary>Resolves one submitted report (no-op for unknown or already resolved reports).</summary>
    Task<bool> ResolveChapterReportAsync(
        ChapterReportResolution resolution,
        CancellationToken cancellationToken);
}
