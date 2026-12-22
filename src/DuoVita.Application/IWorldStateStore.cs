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
}
