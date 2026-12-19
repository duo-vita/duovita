using DuoVita.Domain;

namespace DuoVita.Application;

/// <summary>Transactional outbox queue operations. Claiming is at-least-once; consumers are idempotent by version.</summary>
public interface IOutboxStore
{
/// <summary>
    /// Claims at most <paramref name="batchSize"/> unpublished events, oldest first. A claim stamps a
    /// lease (<paramref name="lease"/>) on the row so competing relays (API and worker) do not deliver
    /// the same event twice; a relay that dies mid-publish loses the lease and the event is redelivered.
    /// </summary>
    Task<IReadOnlyList<OutboxEventRecord>> ClaimAsync(
        int batchSize,
        int maxAttempts,
        TimeSpan lease,
        CancellationToken cancellationToken);

    Task MarkPublishedAsync(Guid eventId, CancellationToken cancellationToken);

    Task MarkFailedAsync(Guid eventId, string errorMessage, CancellationToken cancellationToken);
}

/// <summary>Finds overdue work for the worker reconciliation loop.</summary>
public interface IReconciliationStore
{
    /// <summary>Returns at most <paramref name="take"/> proposals that outlived the TTL, oldest first.</summary>
    Task<IReadOnlyList<OverdueProposal>> FindOverdueProposalsAsync(TimeSpan proposalTtl, int take, CancellationToken cancellationToken);
}

public sealed record OverdueProposal(string WorldId, Guid PurchaseId, DateTimeOffset CreatedAtUtc);
