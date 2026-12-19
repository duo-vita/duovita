using DuoVita.Application;
using Microsoft.EntityFrameworkCore;

namespace DuoVita.Infrastructure.Persistence;

/// <summary>Transactional outbox queue. Rows are claimed with SKIP LOCKED; publish is at-least-once.</summary>
public sealed class OutboxStore(DuoVitaDbContext dbContext) : IOutboxStore
{
    public async Task<IReadOnlyList<OutboxEventRecord>> ClaimAsync(
        int batchSize,
        int maxAttempts,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.ReadCommitted,
            cancellationToken);

        var rows = await dbContext.OutboxEvents
            .FromSqlRaw(
                """
                SELECT * FROM "OutboxEvents"
                WHERE "PublishedAtUtc" IS NULL AND "Attempts" < {0}
                ORDER BY "OccurredAtUtc"
                LIMIT {1}
                FOR UPDATE SKIP LOCKED
                """,
                maxAttempts,
                batchSize)
            .ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();

        return rows
            .Select(row => new OutboxEventRecord(
                row.EventId,
                row.WorldId,
                row.Type,
                row.PayloadJson,
                row.OccurredAtUtc))
            .ToList();
    }

    public async Task MarkPublishedAsync(Guid eventId, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        await dbContext.OutboxEvents
            .Where(outbox => outbox.EventId == eventId && outbox.PublishedAtUtc == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(outbox => outbox.PublishedAtUtc, now)
                .SetProperty(outbox => outbox.LastError, (string?)null),
                cancellationToken);
    }

    public async Task MarkFailedAsync(Guid eventId, string errorMessage, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        await dbContext.OutboxEvents
            .Where(outbox => outbox.EventId == eventId && outbox.PublishedAtUtc == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(outbox => outbox.Attempts, outbox => outbox.Attempts + 1)
                .SetProperty(outbox => outbox.LastError, errorMessage)
                .SetProperty(outbox => outbox.OccurredAtUtc, now),
                cancellationToken);
    }
}

/// <summary>Finds proposals that outlived their confirmation window.</summary>
public sealed class ReconciliationStore(DuoVitaDbContext dbContext) : IReconciliationStore
{
    public async Task<IReadOnlyList<OverdueProposal>> FindOverdueProposalsAsync(
        TimeSpan proposalTtl,
        CancellationToken cancellationToken)
    {
        var cutoff = DateTimeOffset.UtcNow - proposalTtl;
        var rows = await dbContext.Purchases
            .AsNoTracking()
            .Where(purchase => purchase.Status == "proposed" && purchase.CreatedAtUtc < cutoff)
            .Select(purchase => new { purchase.WorldId, purchase.PurchaseId, purchase.CreatedAtUtc })
            .ToListAsync(cancellationToken);

        return rows
            .Select(row => new OverdueProposal(row.WorldId, row.PurchaseId, row.CreatedAtUtc))
            .ToList();
    }
}
