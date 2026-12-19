using DuoVita.Application;
using Microsoft.EntityFrameworkCore;

namespace DuoVita.Infrastructure.Persistence;

/// <summary>Transactional outbox queue. Rows are claimed with SKIP LOCKED; publish is at-least-once.</summary>
public sealed class OutboxStore(DuoVitaDbContext dbContext) : IOutboxStore
{
    public async Task<IReadOnlyList<OutboxEventRecord>> ClaimAsync(
        int batchSize,
        int maxAttempts,
        TimeSpan lease,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.ReadCommitted,
            cancellationToken);

        // The claim and the lease stamp are one statement inside one transaction: rows locked here are
        // invisible to competing relays (SKIP LOCKED) and stay leased until LastAttemptUtc + lease.
        var rows = await dbContext.OutboxEvents
            .FromSqlRaw(
                """
                WITH candidates AS (
                    SELECT "EventId"
                    FROM "OutboxEvents"
                    WHERE "PublishedAtUtc" IS NULL
                      AND "Attempts" < {0}
                      AND ("LastAttemptUtc" IS NULL OR "LastAttemptUtc" < now() - ({2} * interval '1 second'))
                    ORDER BY "OccurredAtUtc"
                    LIMIT {1}
                    FOR UPDATE SKIP LOCKED
                )
                UPDATE "OutboxEvents" AS outbox
                SET "LastAttemptUtc" = now()
                FROM candidates
                WHERE outbox."EventId" = candidates."EventId"
                RETURNING outbox.*
                """,
                maxAttempts,
                batchSize,
                Math.Max(0, (int)lease.TotalSeconds))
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
        // Failed deliveries keep their original OccurredAtUtc so the queue never reorders behind newer events.
        await dbContext.OutboxEvents
            .Where(outbox => outbox.EventId == eventId && outbox.PublishedAtUtc == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(outbox => outbox.Attempts, outbox => outbox.Attempts + 1)
                .SetProperty(outbox => outbox.LastError, errorMessage)
                .SetProperty(outbox => outbox.LastAttemptUtc, now),
                cancellationToken);
    }
}

/// <summary>Finds proposals that outlived their confirmation window.</summary>
public sealed class ReconciliationStore(DuoVitaDbContext dbContext) : IReconciliationStore
{
    public async Task<IReadOnlyList<OverdueProposal>> FindOverdueProposalsAsync(
        TimeSpan proposalTtl,
        int take,
        CancellationToken cancellationToken)
    {
        var cutoff = DateTimeOffset.UtcNow - proposalTtl;
        var rows = await dbContext.Purchases
            .AsNoTracking()
            .Where(purchase => purchase.Status == "proposed" && purchase.CreatedAtUtc < cutoff)
            .OrderBy(purchase => purchase.CreatedAtUtc)
            .Take(Math.Max(1, take))
            .Select(purchase => new { purchase.WorldId, purchase.PurchaseId, purchase.CreatedAtUtc })
            .ToListAsync(cancellationToken);

        return rows
            .Select(row => new OverdueProposal(row.WorldId, row.PurchaseId, row.CreatedAtUtc))
            .ToList();
    }
}
