using DuoVita.Domain;

namespace DuoVita.Application;

/// <summary>Transactional outbox queue operations. Claiming is at-least-once; consumers are idempotent by version.</summary>
public interface IOutboxStore
{
    Task<IReadOnlyList<OutboxEventRecord>> ClaimAsync(int batchSize, int maxAttempts, CancellationToken cancellationToken);

    Task MarkPublishedAsync(Guid eventId, CancellationToken cancellationToken);

    Task MarkFailedAsync(Guid eventId, string errorMessage, CancellationToken cancellationToken);
}

/// <summary>Finds overdue work for the worker reconciliation loop.</summary>
public interface IReconciliationStore
{
    Task<IReadOnlyList<OverdueProposal>> FindOverdueProposalsAsync(TimeSpan proposalTtl, CancellationToken cancellationToken);
}

public sealed record OverdueProposal(string WorldId, Guid PurchaseId, DateTimeOffset CreatedAtUtc);
