using DuoVita.Application;
using DuoVita.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DuoVita.Infrastructure.Persistence;

/// <summary>
/// EF Core implementation of the world store. One transaction covers the world version, inventory,
/// purchase row, outbox event and idempotency entry. Optimistic concurrency on WorldEntity.Version
/// rejects any writer that loaded a stale snapshot.
/// </summary>
public sealed class WorldStateStore(DuoVitaDbContext dbContext) : IWorldStateStore
{
    public async Task<World?> LoadAsync(string worldId, CancellationToken cancellationToken)
    {
        var entity = await dbContext.Worlds
            .AsNoTracking()
            .Include(world => world.Participants)
            .Include(world => world.Inventory)
            .FirstOrDefaultAsync(world => world.WorldId == worldId, cancellationToken);

        if (entity is null)
        {
            return null;
        }

        var purchases = await dbContext.Purchases
            .AsNoTracking()
            .Where(purchase => purchase.WorldId == worldId)
            .OrderBy(purchase => purchase.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        return World.Restore(
            entity.WorldId,
            entity.Version,
            entity.Budget,
            entity.Currency,
            entity.CreatedAtUtc,
            entity.Participants
                .OrderBy(participant => participant.Order)
                .Select(participant => new Participant(
                    participant.UserName,
                    participant.DisplayNameRu,
                    participant.DisplayNameEn))
                .ToList(),
            entity.Inventory.ToDictionary(item => item.ItemId, item => item.Quantity, StringComparer.Ordinal),
            purchases.Select(ToDomainPurchase).ToList());
    }

    public async Task<IdempotencyRecord?> FindIdempotencyAsync(
        string worldId,
        string operation,
        string key,
        CancellationToken cancellationToken)
    {
        var entity = await dbContext.IdempotencyKeys
            .AsNoTracking()
            .FirstOrDefaultAsync(idempotency =>
                idempotency.WorldId == worldId
                && idempotency.Operation == operation
                && idempotency.Key == key, cancellationToken);

        return entity is null
            ? null
            : new IdempotencyRecord(
                entity.WorldId,
                entity.Operation,
                entity.Key,
                entity.Actor,
                entity.RequestFingerprint,
                entity.ResponseJson,
                entity.StatusCode,
                entity.CreatedAtUtc);
    }

    public async Task<WorldCommitResult> CommitAsync(WorldCommit commit, CancellationToken cancellationToken)
    {
        dbContext.ChangeTracker.Clear();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.ReadCommitted,
            cancellationToken);

        try
        {
            if (commit.Idempotency is not null)
            {
                var duplicate = await FindIdempotencyAsync(
                    commit.Idempotency.WorldId,
                    commit.Idempotency.Operation,
                    commit.Idempotency.Key,
                    cancellationToken);

                if (duplicate is not null)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    // Only the participant who recorded the key, with the identical request, may replay it.
                    return new WorldCommitResult(
                        WorldCommitStatus.IdempotencyConflict,
                        IsSameRequest(duplicate, commit.Idempotency) ? duplicate : null);
                }

                dbContext.IdempotencyKeys.Add(new IdempotencyEntity
                {
                    WorldId = commit.Idempotency.WorldId,
                    Operation = commit.Idempotency.Operation,
                    Key = commit.Idempotency.Key,
                    Actor = commit.Idempotency.Actor,
                    RequestFingerprint = commit.Idempotency.RequestFingerprint,
                    ResponseJson = commit.Idempotency.ResponseJson,
                    StatusCode = commit.Idempotency.StatusCode,
                    CreatedAtUtc = commit.Idempotency.CreatedAtUtc,
                });
            }

            var entity = await dbContext.Worlds
                .Include(world => world.Inventory)
                .SingleOrDefaultAsync(world => world.WorldId == commit.World.WorldId, cancellationToken);

            if (entity is null || entity.Version != commit.ExpectedVersion)
            {
                await transaction.RollbackAsync(cancellationToken);
                return new WorldCommitResult(WorldCommitStatus.VersionConflict, null);
            }

            entity.Version = commit.World.Version;
            entity.Budget = commit.World.Budget;

            SynchronizeInventory(entity, commit.World.Inventory);

            if (commit.Purchase is not null)
            {
                var existingPurchase = await dbContext.Purchases
                    .FirstOrDefaultAsync(purchase => purchase.PurchaseId == commit.Purchase.PurchaseId, cancellationToken);

                if (existingPurchase is null)
                {
                    dbContext.Purchases.Add(ToPurchaseEntity(commit.Purchase));
                }
                else
                {
                    CopyPurchase(existingPurchase, commit.Purchase);
                }
            }

            if (commit.OutboxEvent is not null)
            {
                dbContext.OutboxEvents.Add(new OutboxEventEntity
                {
                    EventId = commit.OutboxEvent.EventId,
                    WorldId = commit.OutboxEvent.WorldId,
                    Type = commit.OutboxEvent.Type,
                    PayloadJson = commit.OutboxEvent.PayloadJson,
                    OccurredAtUtc = commit.OutboxEvent.OccurredAtUtc,
                    CreatedAtUtc = commit.OutboxEvent.OccurredAtUtc,
                    Attempts = 0,
                });
            }

            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            dbContext.ChangeTracker.Clear();
            return new WorldCommitResult(WorldCommitStatus.Committed, null);
        }
        catch (DbUpdateConcurrencyException)
        {
            await TryRollbackAsync(transaction, cancellationToken);
            dbContext.ChangeTracker.Clear();
            return new WorldCommitResult(WorldCommitStatus.VersionConflict, null);
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            await TryRollbackAsync(transaction, cancellationToken);
            dbContext.ChangeTracker.Clear();
            var existing = commit.Idempotency is null
                ? null
                : await FindIdempotencyAsync(
                    commit.Idempotency.WorldId,
                    commit.Idempotency.Operation,
                    commit.Idempotency.Key,
                    cancellationToken);
            return new WorldCommitResult(
                WorldCommitStatus.IdempotencyConflict,
                existing is not null && commit.Idempotency is { } candidate && IsSameRequest(existing, candidate)
                    ? existing
                    : null);
        }
        catch
        {
            await TryRollbackAsync(transaction, cancellationToken);
            dbContext.ChangeTracker.Clear();
            throw;
        }
    }

    /// <summary>A replay is legitimate only for the same participant sending the identical request.</summary>
    private static bool IsSameRequest(IdempotencyRecord existing, IdempotencyRecord candidate) =>
        string.Equals(existing.Actor, candidate.Actor, StringComparison.Ordinal)
        && string.Equals(existing.RequestFingerprint, candidate.RequestFingerprint, StringComparison.Ordinal);

    private static void SynchronizeInventory(WorldEntity entity, IReadOnlyDictionary<string, int> inventory)
    {
        var existing = entity.Inventory.ToDictionary(item => item.ItemId, StringComparer.Ordinal);
        foreach (var (itemId, quantity) in inventory)
        {
            if (existing.TryGetValue(itemId, out var row))
            {
                row.Quantity = quantity;
            }
            else
            {
                entity.Inventory.Add(new WorldInventoryEntity
                {
                    WorldId = entity.WorldId,
                    ItemId = itemId,
                    Quantity = quantity,
                });
            }
        }

        foreach (var row in existing.Values.Where(row => !inventory.ContainsKey(row.ItemId)).ToList())
        {
            entity.Inventory.Remove(row);
        }
    }

    private static Purchase ToDomainPurchase(PurchaseEntity entity) => Purchase.Restore(
        entity.PurchaseId,
        entity.WorldId,
        entity.ItemId,
        entity.Quantity,
        entity.UnitCost,
        entity.TotalCost,
        Enum.Parse<PurchaseStatus>(entity.Status, ignoreCase: true),
        entity.ProposedBy,
        entity.ConfirmedBy,
        entity.Note,
        entity.CreatedAtUtc,
        entity.ConfirmedAtUtc,
        entity.Version);

    private static PurchaseEntity ToPurchaseEntity(Purchase purchase) => new()
    {
        PurchaseId = purchase.PurchaseId,
        WorldId = purchase.WorldId,
        ItemId = purchase.ItemId,
        Quantity = purchase.Quantity,
        UnitCost = purchase.UnitCost,
        TotalCost = purchase.TotalCost,
        Status = purchase.Status.ToString().ToLowerInvariant(),
        ProposedBy = purchase.ProposedBy,
        ConfirmedBy = purchase.ConfirmedBy,
        Note = purchase.Note,
        CreatedAtUtc = purchase.CreatedAtUtc,
        ConfirmedAtUtc = purchase.ConfirmedAtUtc,
        Version = purchase.Version,
    };

    private static void CopyPurchase(PurchaseEntity entity, Purchase purchase)
    {
        entity.Status = purchase.Status.ToString().ToLowerInvariant();
        entity.ConfirmedBy = purchase.ConfirmedBy;
        entity.ConfirmedAtUtc = purchase.ConfirmedAtUtc;
        entity.Version = purchase.Version;
        entity.Quantity = purchase.Quantity;
        entity.UnitCost = purchase.UnitCost;
        entity.TotalCost = purchase.TotalCost;
    }

    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

    private static async Task TryRollbackAsync(
        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaction,
        CancellationToken cancellationToken)
    {
        try
        {
            await transaction.RollbackAsync(cancellationToken);
        }
        catch (ObjectDisposedException)
        {
            // Transaction already completed by the failed commit.
        }
    }
}
