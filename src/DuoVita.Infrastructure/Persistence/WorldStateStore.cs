using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using DuoVita.Application;
using DuoVita.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DuoVita.Infrastructure.Persistence;

/// <summary>
/// EF Core implementation of the world store. One transaction covers the full world/chapter
/// aggregate, purchase history, outbox event and idempotency entry. Optimistic concurrency on
/// WorldEntity.Version rejects any writer that loaded a stale snapshot.
/// </summary>
public sealed class WorldStateStore(DuoVitaDbContext dbContext) : IWorldStateStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<World?> LoadAsync(string worldId, CancellationToken cancellationToken)
    {
        var entity = await dbContext.Worlds
            .AsNoTracking()
            .Include(world => world.Participants)
            .Include(world => world.Inventory)
            .Include(world => world.Wishes)
            .Include(world => world.FinishRequest)
            .Include(world => world.Keepsake)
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

        if (string.IsNullOrWhiteSpace(entity.ScenarioDefinitionId))
        {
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

        var scenario = RestoreScenario(entity);
        var memberships = entity.Participants
            .OrderBy(participant => participant.Order)
            .Select(ToDomainMembership)
            .ToList();
        var confirmedPurchases = purchases
            .Where(purchase => string.Equals(purchase.Status, "confirmed", StringComparison.Ordinal))
            .Select(ToDomainPurchase)
            .ToList();
        var proposals = purchases.Select(ToChapterProposal).ToList();

        return World.RestoreChapter(
            entity.WorldId,
            entity.Version,
            entity.Budget,
            entity.Currency,
            entity.CreatedAtUtc,
            scenario,
            ParseEnum<ChapterLifecycle>(entity.Lifecycle, nameof(entity.Lifecycle)),
            memberships,
            entity.Inventory.ToDictionary(item => item.ItemId, item => item.Quantity, StringComparer.Ordinal),
            confirmedPurchases,
            entity.Wishes.Select(ToDomainWish),
            proposals,
            entity.FinishRequest is null ? null : ToDomainFinishRequest(entity.FinishRequest),
            entity.Keepsake is null ? null : ToDomainKeepsake(entity.Keepsake),
            entity.CompletedAtUtc,
            entity.EndedAtUtc,
            entity.EndedByParticipantId,
            entity.ContactPreventedAtUtc);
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
                .Include(world => world.Participants)
                .Include(world => world.Inventory)
                .Include(world => world.Wishes)
                .Include(world => world.FinishRequest)
                .Include(world => world.Keepsake)
                .SingleOrDefaultAsync(world => world.WorldId == commit.World.WorldId, cancellationToken);

            if (entity is null || entity.Version != commit.ExpectedVersion)
            {
                await transaction.RollbackAsync(cancellationToken);
                return new WorldCommitResult(WorldCommitStatus.VersionConflict, null);
            }

            entity.Version = commit.World.Version;
            entity.Budget = commit.World.Budget;
            entity.Lifecycle = commit.World.Lifecycle?.ToString().ToLowerInvariant();
            entity.CompletedAtUtc = commit.World.CompletedAtUtc;
            entity.EndedAtUtc = commit.World.EndedAtUtc;
            entity.EndedByParticipantId = commit.World.EndedByParticipantId;
            entity.ContactPreventedAtUtc = commit.World.ContactPreventedUtc;

            SynchronizeMemberships(entity, commit.World);
            SynchronizeInventory(entity, commit.World.Inventory);
            SynchronizeWishes(entity, commit.World.Wishes);
            SynchronizeFinishRequest(entity, commit.World.FinishRequest);
            SynchronizeKeepsake(entity, commit.World.Keepsake);
            await SynchronizePurchasesAsync(entity, commit, cancellationToken);

            if (commit.World.Scenario is { } scenario)
            {
                var snapshotJson = CanonicalizeScenarioSnapshotJson(
                    entity.ScenarioSnapshotJson ?? SerializeScenarioSnapshot(scenario));
                var snapshotHash = ComputeScenarioSnapshotHash(snapshotJson);
                if (!ScenarioHashesEqual(snapshotHash, scenario.DefinitionHash))
                {
                    throw new InvalidDataException("Chapter scenario snapshot hash does not match its persisted definition.");
                }

                entity.ScenarioDefinitionId = scenario.ScenarioId;
                entity.ScenarioDefinitionVersion = scenario.Version;
                entity.ScenarioSnapshotHash = snapshotHash;
                entity.ScenarioSnapshotJson = snapshotJson;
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
            if (commit.Idempotency is null || !IsIdempotencyViolation(exception))
            {
                throw;
            }

            var existing = await FindIdempotencyAsync(
                commit.Idempotency.WorldId,
                commit.Idempotency.Operation,
                commit.Idempotency.Key,
                cancellationToken);
            return new WorldCommitResult(
                WorldCommitStatus.IdempotencyConflict,
                existing is not null && IsSameRequest(existing, commit.Idempotency) ? existing : null);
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

    /// <summary>
    /// Atomic chapter message insert (FR-104, FR-105, FR-107): message row, idempotency entry and
    /// outbox event in one transaction, with the terminal-contact state re-checked under the same
    /// transaction so a block/exit racing an in-flight send deterministically rejects the send.
    /// </summary>
    public async Task<ChapterMessageCommitResult> CommitChapterMessageAsync(
        ChapterMessageCommit commit,
        CancellationToken cancellationToken)
    {
        const string operation = ChapterCommunicationOperations.SendMessage;
        dbContext.ChangeTracker.Clear();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.ReadCommitted,
            cancellationToken);

        try
        {
            var candidateRecord = new IdempotencyRecord(
                commit.Message.ChapterId,
                operation,
                commit.IdempotencyKey,
                commit.Message.SenderUserName,
                commit.RequestFingerprint,
                string.Empty,
                201,
                commit.Message.CreatedAtUtc);
            var duplicate = await FindIdempotencyAsync(
                commit.Message.ChapterId,
                operation,
                commit.IdempotencyKey,
                cancellationToken);
            if (duplicate is not null)
            {
                await transaction.RollbackAsync(cancellationToken);
                if (IsSameRequest(duplicate, candidateRecord) &&
                    long.TryParse(duplicate.ResponseJson, out var replayedSeq))
                {
                    return new ChapterMessageCommitResult(ChapterMessageCommitStatus.Replayed, replayedSeq);
                }

                return new ChapterMessageCommitResult(ChapterMessageCommitStatus.IdempotencyConflict, null);
            }

            // Commit-time contact prevention: authoritative even if the grain's earlier check aged.
            var contactPrevented = await dbContext.Worlds
                .AsNoTracking()
                .Where(world => world.WorldId == commit.Message.ChapterId)
                .Select(world => world.Lifecycle == "ended" || world.ContactPreventedAtUtc != null)
                .SingleOrDefaultAsync(cancellationToken);
            if (contactPrevented)
            {
                await transaction.RollbackAsync(cancellationToken);
                return new ChapterMessageCommitResult(ChapterMessageCommitStatus.ContactPrevented, null);
            }

            var latestSeq = await dbContext.ChapterMessages
                .Where(message => message.WorldId == commit.Message.ChapterId)
                .Select(message => (long?)message.Seq)
                .MaxAsync(cancellationToken) ?? 0;
            var seq = latestSeq + 1;

            dbContext.ChapterMessages.Add(new ChapterMessageEntity
            {
                MessageId = commit.Message.MessageId,
                WorldId = commit.Message.ChapterId,
                Seq = seq,
                SenderUserName = commit.Message.SenderUserName,
                SenderParticipantId = commit.Message.SenderParticipantId,
                Body = commit.Message.Body,
                CreatedAtUtc = commit.Message.CreatedAtUtc,
            });
            dbContext.IdempotencyKeys.Add(new IdempotencyEntity
            {
                WorldId = commit.Message.ChapterId,
                Operation = operation,
                Key = commit.IdempotencyKey,
                Actor = commit.Message.SenderUserName,
                RequestFingerprint = commit.RequestFingerprint,
                ResponseJson = seq.ToString(System.Globalization.CultureInfo.InvariantCulture),
                StatusCode = 201,
                CreatedAtUtc = commit.Message.CreatedAtUtc,
            });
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
            return new ChapterMessageCommitResult(ChapterMessageCommitStatus.Committed, seq);
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception) && IsIdempotencyViolation(exception))
        {
            await TryRollbackAsync(transaction, cancellationToken);
            dbContext.ChangeTracker.Clear();
            var existing = await FindIdempotencyAsync(
                commit.Message.ChapterId,
                operation,
                commit.IdempotencyKey,
                cancellationToken);
            if (existing is not null &&
                IsSameRequest(existing, new IdempotencyRecord(
                    commit.Message.ChapterId, operation, commit.IdempotencyKey,
                    commit.Message.SenderUserName, commit.RequestFingerprint, string.Empty, 201,
                    commit.Message.CreatedAtUtc)) &&
                long.TryParse(existing.ResponseJson, out var replayedSeq))
            {
                return new ChapterMessageCommitResult(ChapterMessageCommitStatus.IdempotencyConflict, replayedSeq);
            }

            return new ChapterMessageCommitResult(ChapterMessageCommitStatus.IdempotencyConflict, null);
        }
        catch
        {
            await TryRollbackAsync(transaction, cancellationToken);
            dbContext.ChangeTracker.Clear();
            throw;
        }
    }

    public async Task<bool> CommitChapterReportAsync(
        ChapterReportRecord report,
        int rateLimit,
        TimeSpan rateLimitWindow,
        CancellationToken cancellationToken)
    {
        dbContext.ChangeTracker.Clear();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.ReadCommitted,
            cancellationToken);

        try
        {
            var windowStart = report.CreatedAtUtc - rateLimitWindow;
            var filedInWindow = await dbContext.ChapterReports
                .Where(candidate => candidate.ReporterUserName == report.ReporterUserName &&
                                    candidate.WorldId == report.ChapterId &&
                                    candidate.CreatedAtUtc >= windowStart)
                .CountAsync(cancellationToken);
            if (filedInWindow >= Math.Max(1, rateLimit))
            {
                await transaction.RollbackAsync(cancellationToken);
                return false;
            }

            dbContext.ChapterReports.Add(new ChapterReportEntity
            {
                ReportId = report.ReportId,
                WorldId = report.ChapterId,
                ReporterUserName = report.ReporterUserName,
                ReporterParticipantId = report.ReporterParticipantId,
                ReasonCode = report.ReasonCode,
                MessageIdsJson = JsonSerializer.Serialize(report.MessageIds, JsonOptions),
                Status = "submitted",
                CreatedAtUtc = report.CreatedAtUtc,
            });
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            dbContext.ChangeTracker.Clear();
            return true;
        }
        catch
        {
            await TryRollbackAsync(transaction, cancellationToken);
            dbContext.ChangeTracker.Clear();
            throw;
        }
    }

    public async Task<bool> ResolveChapterReportAsync(
        ChapterReportResolution resolution,
        CancellationToken cancellationToken)
    {
        dbContext.ChangeTracker.Clear();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.ReadCommitted,
            cancellationToken);

        try
        {
            var report = await dbContext.ChapterReports
                .SingleOrDefaultAsync(candidate => candidate.ReportId == resolution.ReportId, cancellationToken);
            if (report is null || !string.Equals(report.Status, "submitted", StringComparison.Ordinal))
            {
                await transaction.RollbackAsync(cancellationToken);
                return false;
            }

            report.Status = "resolved";
            report.DecisionNote = resolution.DecisionNote;
            report.ResolvedBy = resolution.AdminUserName;
            report.ResolvedAtUtc = resolution.ResolvedAtUtc;
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            dbContext.ChangeTracker.Clear();
            return true;
        }
        catch
        {
            await TryRollbackAsync(transaction, cancellationToken);
            dbContext.ChangeTracker.Clear();
            throw;
        }
    }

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

    private static void SynchronizeMemberships(WorldEntity entity, World world)
    {
        if (!world.IsChapter)
        {
            return;
        }

        var source = world.Memberships.ToDictionary(membership => membership.UserName, StringComparer.Ordinal);
        var existing = entity.Participants.ToDictionary(participant => participant.UserName, StringComparer.Ordinal);
        foreach (var (userName, membership) in source)
        {
            if (!existing.TryGetValue(userName, out var row))
            {
                row = new WorldParticipantEntity { WorldId = entity.WorldId, UserName = userName };
                entity.Participants.Add(row);
            }

            row.ParticipantId = membership.ParticipantId;
            row.Order = membership.Order;
            row.DisplayNameRu = membership.DisplayNameRu;
            row.DisplayNameEn = membership.DisplayNameEn;
            row.MembershipStatus = membership.Status.ToString().ToLowerInvariant();
            row.ActiveConsentVersion = membership.ActiveConsentVersion;
            row.AdultConfirmed = membership.AdultConfirmed;
            row.PrivacyAcknowledged = membership.PrivacyAcknowledged;
            row.PrivacyVersion = membership.PrivacyVersion;
            row.Locale = membership.Locale;
            row.JoinedAtUtc = membership.JoinedAtUtc;
            row.ExitedAtUtc = membership.ExitedAtUtc;
        }

        foreach (var row in existing.Values.Where(row => !source.ContainsKey(row.UserName)).ToList())
        {
            entity.Participants.Remove(row);
        }
    }

    private static void SynchronizeWishes(
        WorldEntity entity,
        IReadOnlyDictionary<string, WishSubmission> wishes)
    {
        var existing = entity.Wishes.ToDictionary(wish => wish.ParticipantId, StringComparer.Ordinal);
        foreach (var (participantId, wish) in wishes)
        {
            if (!existing.TryGetValue(participantId, out var row))
            {
                row = new WorldWishEntity { WorldId = entity.WorldId, ParticipantId = participantId };
                entity.Wishes.Add(row);
            }

            row.SelectionIdsJson = JsonSerializer.Serialize(wish.SelectionIds, JsonOptions);
            row.ReserveBudget = wish.ReserveBudget;
            row.ReasonsJson = JsonSerializer.Serialize(
                wish.Reasons.ToDictionary(pair => pair.Key, pair => pair.Value.ToString(), StringComparer.Ordinal),
                JsonOptions);
            row.Status = wish.Status.ToString().ToLowerInvariant();
            row.DraftVersion = wish.DraftVersion;
            row.SubmittedAtUtc = wish.SubmittedAtUtc;
            row.RevealedAtUtc = wish.RevealedAtUtc;
        }

        foreach (var row in existing.Values.Where(row => !wishes.ContainsKey(row.ParticipantId)).ToList())
        {
            entity.Wishes.Remove(row);
        }
    }

    private void SynchronizeFinishRequest(WorldEntity entity, FinishRequest? finishRequest)
    {
        if (finishRequest is null)
        {
            if (entity.FinishRequest is not null)
            {
                entity.FinishRequest = null;
            }

            return;
        }

        if (entity.FinishRequest is null || entity.FinishRequest.FinishRequestId != finishRequest.FinishRequestId)
        {
            if (entity.FinishRequest is not null)
            {
                dbContext.ChapterFinishRequests.Remove(entity.FinishRequest);
            }

            var newRow = ToFinishRequestEntity(finishRequest);
            dbContext.ChapterFinishRequests.Add(newRow);
            entity.FinishRequest = newRow;
            return;
        }

        var row = entity.FinishRequest;
        row.RecapVersion = finishRequest.RecapVersion;
        row.RecapHash = finishRequest.RecapHash;
        row.RequestedByParticipantId = finishRequest.RequestedBy;
        row.SecondAgreedByParticipantId = finishRequest.SecondAgreedBy;
        row.Status = finishRequest.Status.ToString().ToLowerInvariant();
        row.RecapSnapshotJson = finishRequest.RecapSnapshotJson;
        row.RequestedAtUtc = finishRequest.RequestedAtUtc;
        row.ResolvedAtUtc = finishRequest.ResolvedAtUtc;
    }

    private void SynchronizeKeepsake(WorldEntity entity, ChapterKeepsake? keepsake)
    {
        if (keepsake is null)
        {
            return;
        }

        if (entity.Keepsake is not null)
        {
            return;
        }

        var row = new ChapterKeepsakeEntity
        {
            KeepsakeId = keepsake.KeepsakeId,
            WorldId = keepsake.WorldId,
            FinalVersion = keepsake.FinalVersion,
            FinalStateHash = keepsake.FinalStateHash,
            Balance = keepsake.Balance,
            InventorySnapshotJson = JsonSerializer.Serialize(keepsake.Inventory, JsonOptions),
            TitleRu = keepsake.Title.Ru,
            TitleEn = keepsake.Title.En,
            ThumbnailReference = keepsake.ThumbnailReference,
            CreatedAtUtc = keepsake.CreatedAtUtc,
        };
        dbContext.ChapterKeepsakes.Add(row);
        entity.Keepsake = row;
    }

    private async Task SynchronizePurchasesAsync(
        WorldEntity entity,
        WorldCommit commit,
        CancellationToken cancellationToken)
    {
        var rows = await dbContext.Purchases
            .Where(purchase => purchase.WorldId == entity.WorldId)
            .ToDictionaryAsync(purchase => purchase.PurchaseId, cancellationToken);

        if (commit.World.IsChapter)
        {
            foreach (var proposal in commit.World.ChapterProposals)
            {
                if (!rows.TryGetValue(proposal.ProposalId, out var row))
                {
                    row = ToPurchaseEntity(proposal);
                    dbContext.Purchases.Add(row);
                    rows[proposal.ProposalId] = row;
                }
                else
                {
                    CopyPurchase(row, proposal);
                }
            }

            foreach (var purchase in commit.World.Purchases)
            {
                if (!rows.TryGetValue(purchase.PurchaseId, out var row))
                {
                    row = ToPurchaseEntity(purchase);
                    dbContext.Purchases.Add(row);
                    rows[purchase.PurchaseId] = row;
                }
                else
                {
                    CopyPurchase(row, purchase);
                }
            }
        }
        else if (commit.Purchase is not null)
        {
            if (!rows.TryGetValue(commit.Purchase.PurchaseId, out var row))
            {
                dbContext.Purchases.Add(ToPurchaseEntity(commit.Purchase));
            }
            else
            {
                CopyPurchase(row, commit.Purchase);
            }
        }
    }

    private static WorldMembership ToDomainMembership(WorldParticipantEntity entity) => WorldMembership.Restore(
        entity.UserName,
        Required(entity.ParticipantId, nameof(entity.ParticipantId)),
        entity.DisplayNameRu,
        entity.DisplayNameEn,
        entity.Order,
        ParseEnum<MembershipStatus>(entity.MembershipStatus, nameof(entity.MembershipStatus)),
        entity.ActiveConsentVersion,
        Required(entity.AdultConfirmed, nameof(entity.AdultConfirmed)),
        Required(entity.PrivacyAcknowledged, nameof(entity.PrivacyAcknowledged)),
        entity.PrivacyVersion,
        Required(entity.Locale, nameof(entity.Locale)),
        entity.JoinedAtUtc,
        entity.ExitedAtUtc);

    private static WishSubmission ToDomainWish(WorldWishEntity entity)
    {
        var selections = JsonSerializer.Deserialize<List<string>>(entity.SelectionIdsJson, JsonOptions)
            ?? [];
        var reasons = JsonSerializer.Deserialize<Dictionary<string, string>>(entity.ReasonsJson, JsonOptions)
            ?? new Dictionary<string, string>(StringComparer.Ordinal);
        return WishSubmission.Restore(
            entity.ParticipantId,
            selections,
            entity.ReserveBudget,
            reasons.ToDictionary(pair => pair.Key, pair => ParseEnum<WishReason>(pair.Value, "WishReason"), StringComparer.Ordinal),
            ParseEnum<WishSubmissionStatus>(entity.Status, nameof(entity.Status)),
            entity.DraftVersion,
            entity.SubmittedAtUtc,
            entity.RevealedAtUtc);
    }

    private static ChapterProposal ToChapterProposal(PurchaseEntity entity) => ChapterProposal.Restore(
        entity.PurchaseId,
        entity.WorldId,
        entity.ItemId,
        entity.Quantity,
        entity.UnitCost,
        entity.TotalCost,
        entity.ProposedBy,
        Required(entity.ExpectedWorldVersion, nameof(entity.ExpectedWorldVersion)),
        ParseEnum<ProposalStatus>(entity.Status, nameof(entity.Status)),
        entity.ResolvedBy,
        entity.CreatedAtUtc,
        entity.ResolvedAtUtc);

    private static FinishRequest ToDomainFinishRequest(ChapterFinishRequestEntity entity) => FinishRequest.Restore(
        entity.FinishRequestId,
        entity.WorldId,
        entity.RecapVersion,
        entity.RecapHash,
        entity.RequestedByParticipantId,
        entity.SecondAgreedByParticipantId,
        ParseEnum<FinishRequestStatus>(entity.Status, nameof(entity.Status)),
        entity.RecapSnapshotJson,
        entity.RequestedAtUtc,
        entity.ResolvedAtUtc);

    private static ChapterKeepsake ToDomainKeepsake(ChapterKeepsakeEntity entity) => ChapterKeepsake.Create(
        entity.KeepsakeId,
        entity.WorldId,
        entity.FinalVersion,
        entity.FinalStateHash,
        entity.Balance,
        JsonSerializer.Deserialize<Dictionary<string, int>>(entity.InventorySnapshotJson, JsonOptions)
            ?? new Dictionary<string, int>(StringComparer.Ordinal),
        new LocalizedScenarioText(entity.TitleRu, entity.TitleEn),
        entity.ThumbnailReference,
        entity.CreatedAtUtc);

    private static ChapterFinishRequestEntity ToFinishRequestEntity(FinishRequest finishRequest) => new()
    {
        FinishRequestId = finishRequest.FinishRequestId,
        WorldId = finishRequest.WorldId,
        RecapVersion = finishRequest.RecapVersion,
        RecapHash = finishRequest.RecapHash,
        RequestedByParticipantId = finishRequest.RequestedBy,
        SecondAgreedByParticipantId = finishRequest.SecondAgreedBy,
        Status = finishRequest.Status.ToString().ToLowerInvariant(),
        RecapSnapshotJson = finishRequest.RecapSnapshotJson,
        RequestedAtUtc = finishRequest.RequestedAtUtc,
        ResolvedAtUtc = finishRequest.ResolvedAtUtc,
    };

    internal static ScenarioSnapshot RestoreScenario(WorldEntity entity)
    {
        var snapshotJson = CanonicalizeScenarioSnapshotJson(
            Required(entity.ScenarioSnapshotJson, nameof(entity.ScenarioSnapshotJson)));
        var snapshotHash = Required(entity.ScenarioSnapshotHash, nameof(entity.ScenarioSnapshotHash));
        if (!ScenarioHashesEqual(ComputeScenarioSnapshotHash(snapshotJson), snapshotHash))
        {
            throw new InvalidDataException("Chapter scenario snapshot hash does not match its persisted definition.");
        }

        StoredScenarioSnapshot snapshot;
        try
        {
            snapshot = JsonSerializer.Deserialize<StoredScenarioSnapshot>(snapshotJson, JsonOptions)
                ?? throw new InvalidDataException("Chapter scenario snapshot is invalid JSON.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("Chapter scenario snapshot is invalid JSON.", exception);
        }

        var scenario = new FirstHomeScenario(
            snapshot.ScenarioId,
            snapshot.Version,
            ToLocalized(snapshot.Title),
            ToLocalized(snapshot.Goal),
            ToLocalized(snapshot.Narrator.Arrival),
            ToLocalized(snapshot.Narrator.Completion),
            snapshot.StartingBalance,
            snapshot.Currency,
            snapshot.MaxWishes,
            snapshot.Proposal.MaxPending,
            snapshot.Proposal.Quantity,
            snapshot.Proposal.Expires,
            snapshot.Items.Select(item => new ScenarioCatalogItem(
                item.ItemId,
                item.Price,
                ToLocalized(item.Name),
                ToLocalized(item.Description),
                item.ScenePosition,
                item.Ordering)),
            new ScenarioCatalogItem(
                snapshot.Reserve.ItemId,
                snapshot.Reserve.Price,
                ToLocalized(snapshot.Reserve.Name),
                ToLocalized(snapshot.Reserve.Description),
                snapshot.Reserve.ScenePosition,
                snapshot.Reserve.Ordering),
            snapshot.ReasonCodes);

        var restored = scenario.CreateSnapshot(snapshotHash);
        if (!string.Equals(restored.ScenarioId, entity.ScenarioDefinitionId, StringComparison.Ordinal) ||
            restored.Version != Required(entity.ScenarioDefinitionVersion, nameof(entity.ScenarioDefinitionVersion)))
        {
            throw new InvalidDataException("Chapter scenario metadata does not match its immutable snapshot.");
        }

        return restored;
    }

    internal static string CanonicalizeScenarioSnapshotJson(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions
            {
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
                SkipValidation = true,
            }))
            {
                WriteCanonicalJson(writer, document.RootElement);
            }

            return Encoding.UTF8.GetString(stream.ToArray());
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("Chapter scenario snapshot is invalid JSON.", exception);
        }
    }

    private static void WriteCanonicalJson(Utf8JsonWriter writer, JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var property in element.EnumerateObject().OrderBy(property => property.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(property.Name);
                    WriteCanonicalJson(writer, property.Value);
                }
                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var child in element.EnumerateArray())
                {
                    WriteCanonicalJson(writer, child);
                }
                writer.WriteEndArray();
                break;
            default:
                element.WriteTo(writer);
                break;
        }
    }

    private static LocalizedScenarioText ToLocalized(StoredLocalizedText value) => new(value.Ru, value.En);

    private static string SerializeScenarioSnapshot(ScenarioSnapshot scenario) =>
        CanonicalizeScenarioSnapshotJson(JsonSerializer.Serialize(new
    {
        __schema = "./scenario-v1.schema.json",
        scenarioId = scenario.ScenarioId,
        version = scenario.Version,
        title = new { ru = scenario.Title.Ru, en = scenario.Title.En },
        goal = new { ru = scenario.Goal.Ru, en = scenario.Goal.En },
        narrator = new
        {
            arrival = new { ru = scenario.Arrival.Ru, en = scenario.Arrival.En },
            completion = new { ru = scenario.Completion.Ru, en = scenario.Completion.En },
        },
        startingBalance = scenario.StartingBalance,
        currency = scenario.Currency,
        maxWishes = scenario.MaxWishes,
        proposal = new
        {
            maxPending = scenario.MaxPendingProposals,
            quantity = scenario.ProposalQuantity,
            expires = scenario.ProposalsExpire,
        },
        items = scenario.Items.Select(item => new
        {
            itemId = item.ItemId,
            price = item.Price,
            name = new { ru = item.Name.Ru, en = item.Name.En },
            description = new { ru = item.Description.Ru, en = item.Description.En },
            scenePosition = item.ScenePosition,
            ordering = item.Ordering,
        }),
        reserve = new
        {
            itemId = scenario.Reserve.ItemId,
            price = scenario.Reserve.Price,
            name = new { ru = scenario.Reserve.Name.Ru, en = scenario.Reserve.Name.En },
            description = new { ru = scenario.Reserve.Description.Ru, en = scenario.Reserve.Description.En },
            ordering = scenario.Reserve.Ordering,
        },
        reasonCodes = scenario.ReasonCodes,
    }, JsonOptions).Replace("\"__schema\"", "\"$schema\"", StringComparison.Ordinal));

    internal static string ComputeScenarioSnapshotHash(string snapshotJson) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
            CanonicalizeScenarioSnapshotJson(snapshotJson))));

    private static bool ScenarioHashesEqual(string actual, string expected) =>
        actual.Length == expected.Length &&
        CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(actual),
            Encoding.ASCII.GetBytes(expected));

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

    private static PurchaseEntity ToPurchaseEntity(ChapterProposal proposal) => new()
    {
        PurchaseId = proposal.ProposalId,
        WorldId = proposal.WorldId,
        ItemId = proposal.ItemId,
        Quantity = proposal.Quantity,
        UnitCost = proposal.UnitPrice,
        TotalCost = proposal.TotalCost,
        Status = proposal.Status.ToString().ToLowerInvariant(),
        ProposedBy = proposal.ProposedBy,
        ConfirmedBy = proposal.Status == ProposalStatus.Confirmed ? proposal.ResolvedBy : null,
        Note = null,
        CreatedAtUtc = proposal.CreatedAtUtc,
        ConfirmedAtUtc = proposal.Status == ProposalStatus.Confirmed ? proposal.ResolvedAtUtc : null,
        Version = proposal.IsPending ? 1 : 2,
        ExpectedWorldVersion = proposal.ExpectedWorldVersion,
        ResolvedBy = proposal.ResolvedBy,
        ResolvedAtUtc = proposal.ResolvedAtUtc,
        Resolution = proposal.IsPending ? null : proposal.Status.ToString().ToLowerInvariant(),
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

    private static void CopyPurchase(PurchaseEntity entity, ChapterProposal proposal)
    {
        entity.ItemId = proposal.ItemId;
        entity.Quantity = proposal.Quantity;
        entity.UnitCost = proposal.UnitPrice;
        entity.TotalCost = proposal.TotalCost;
        entity.Status = proposal.Status.ToString().ToLowerInvariant();
        entity.ProposedBy = proposal.ProposedBy;
        entity.ConfirmedBy = proposal.Status == ProposalStatus.Confirmed ? proposal.ResolvedBy : null;
        entity.ConfirmedAtUtc = proposal.Status == ProposalStatus.Confirmed ? proposal.ResolvedAtUtc : null;
        entity.Version = proposal.IsPending ? 1 : 2;
        entity.ExpectedWorldVersion = proposal.ExpectedWorldVersion;
        entity.ResolvedBy = proposal.ResolvedBy;
        entity.ResolvedAtUtc = proposal.ResolvedAtUtc;
        entity.Resolution = proposal.IsPending ? null : proposal.Status.ToString().ToLowerInvariant();
    }

    private static T ParseEnum<T>(string? value, string propertyName) where T : struct, Enum
    {
        if (string.IsNullOrWhiteSpace(value) || !Enum.TryParse<T>(value, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
        {
            throw new InvalidDataException($"Chapter {propertyName} has an invalid value.");
        }

        return parsed;
    }

    private static T Required<T>(T? value, string propertyName) where T : struct =>
        value ?? throw new InvalidDataException($"Chapter {propertyName} is required.");

    private static string Required(string? value, string propertyName) =>
        string.IsNullOrWhiteSpace(value)
            ? throw new InvalidDataException($"Chapter {propertyName} is required.")
            : value;

    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

    private static bool IsIdempotencyViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException postgres &&
        string.Equals(postgres.ConstraintName, "PK_IdempotencyKeys", StringComparison.Ordinal);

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

    private sealed class StoredScenarioSnapshot
    {
        public string ScenarioId { get; init; } = string.Empty;
        public int Version { get; init; }
        public StoredLocalizedText Title { get; init; } = new();
        public StoredLocalizedText Goal { get; init; } = new();
        public StoredNarrator Narrator { get; init; } = new();
        public long StartingBalance { get; init; }
        public string Currency { get; init; } = string.Empty;
        public int MaxWishes { get; init; }
        public StoredProposal Proposal { get; init; } = new();
        public List<StoredCatalogItem> Items { get; init; } = [];
        public StoredCatalogItem Reserve { get; init; } = new();
        public List<string> ReasonCodes { get; init; } = [];
    }

    private sealed class StoredNarrator
    {
        public StoredLocalizedText Arrival { get; init; } = new();
        public StoredLocalizedText Completion { get; init; } = new();
    }

    private sealed class StoredProposal
    {
        public int MaxPending { get; init; }
        public int Quantity { get; init; }
        public bool Expires { get; init; }
    }

    private sealed class StoredCatalogItem
    {
        public string ItemId { get; init; } = string.Empty;
        public long Price { get; init; }
        public StoredLocalizedText Name { get; init; } = new();
        public StoredLocalizedText Description { get; init; } = new();
        public string? ScenePosition { get; init; }
        public int Ordering { get; init; }
    }

    private sealed class StoredLocalizedText
    {
        public string Ru { get; init; } = string.Empty;
        public string En { get; init; } = string.Empty;
    }
}
