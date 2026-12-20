using System.Text.Json;
using DuoVita.Application;
using DuoVita.Contracts;
using DuoVita.Domain;
using DuoVita.GrainInterfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Orleans;
using Orleans.Runtime;

namespace DuoVita.Grains;

/// <summary>
/// Single durable writer for one world. Optimistic version checks plus one PostgreSQL transaction
/// covering world state, purchase row, outbox event and idempotency entry. No other writer exists.
/// Every operation reloads the aggregate from the store before acting, so the in-memory copy never
/// goes stale after a concurrent writer won a version race.
/// </summary>
public sealed class WorldGrain(
    IWorldStateStore store,
    IOptions<WorldOptions> worldOptions,
    ILogger<WorldGrain> logger) : Grain, IWorldGrain, IRemindable
{
    private const string ProposeOperation = "propose";
    private const string ConfirmOperation = "confirm";
    private const string ExpireReminderPrefix = "expire:";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private World? _world;

    public override async Task OnActivateAsync(CancellationToken cancellationToken)
    {
        await base.OnActivateAsync(cancellationToken);
        _world = await LoadFreshAsync(cancellationToken);
    }

    public async Task<WorldGrainResponse> GetStateAsync(CancellationToken cancellationToken)
    {
        // Reads always go to the store: a previous writer may have committed after activation.
        var world = await LoadFreshAsync(cancellationToken);
        if (world is null)
        {
            return Failure("not_found", 404, "World not found.");
        }

        return new WorldGrainResponse(true, 200, null, null, WorldMapper.ToDto(world), null);
    }

    public async Task<WorldGrainResponse> ProposeAsync(ProposePurchaseCommand command, CancellationToken cancellationToken)
    {
        var key = IdempotencyKey.Parse(command.IdempotencyKey);
        var fingerprint = IdempotencyFingerprint.ForPropose(command.ItemId, command.Quantity, command.Note, command.ProposedBy);
        var replay = await FindReplayAsync(ProposeOperation, key.Value, command.ProposedBy, fingerprint, cancellationToken);
        if (replay is not null)
        {
            return replay;
        }

        var world = await LoadFreshAsync(cancellationToken);
        if (world is null)
        {
            return Failure("not_found", 404, "World not found.");
        }

        try
        {
            for (var attempt = 0; attempt < Math.Max(1, worldOptions.Value.MaxCommitRetries); attempt++)
            {
                var expectedVersion = world.Version;
                var now = DateTimeOffset.UtcNow;
                Purchase purchase;
                try
                {
                    purchase = world.Propose(
                        command.PurchaseId,
                        command.ItemId,
                        command.Quantity,
                        command.Note,
                        command.ProposedBy,
                        now);
                }
                catch (DomainException ex)
                {
                    return Failure(ex);
                }

                var purchaseView = WorldMapper.ToView(purchase);
                var payload = new SignalRWorldEvent(
                    WorldEventTypes.PurchaseProposed,
                    world.WorldId,
                    world.Version,
                    world.Budget,
                    purchaseView,
                    now);

                var commit = new WorldCommit(
                    world,
                    expectedVersion,
                    purchase,
                    new OutboxEventRecord(
                        Guid.NewGuid(),
                        world.WorldId,
                        WorldEventTypes.PurchaseProposed,
                        JsonSerializer.Serialize(payload, JsonOptions),
                        now),
                    new IdempotencyRecord(
                        world.WorldId,
                        ProposeOperation,
                        key.Value,
                        command.ProposedBy,
                        fingerprint,
                        JsonSerializer.Serialize(purchaseView, JsonOptions),
                        201,
                        now));

                var result = await store.CommitAsync(commit, cancellationToken);
                if (result.Status == WorldCommitStatus.Committed)
                {
                    _world = world;
                    await RegisterExpiryReminderAsync(purchase.PurchaseId);
                    return new WorldGrainResponse(true, 201, null, null, WorldMapper.ToDto(world), WorldMapper.ToDto(purchase));
                }

                if (result.Status == WorldCommitStatus.IdempotencyConflict)
                {
                    // Only the same actor with the identical request gets the stored response back.
                    return ToReplay(result.ExistingIdempotency) ?? Failure("conflict", 409, "Idempotency key already used for a different request.");
                }

                // Version conflict: another writer won; retry against the freshly loaded state.
                world = await LoadFreshAsync(cancellationToken)
                    ?? throw new DomainException(DomainErrorCode.NotFound, "World not found.");
            }

            return Failure("conflict", 409, "World changed concurrently; retry the operation.");
        }
        catch (DomainException ex)
        {
            return Failure(ex);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Proposal failed for world {WorldId}", this.GetPrimaryKeyString());
            return Failure("error", 500, "World operation failed.");
        }
    }

    public async Task<WorldGrainResponse> ConfirmAsync(ConfirmPurchaseCommand command, CancellationToken cancellationToken)
    {
        var key = IdempotencyKey.Parse(command.IdempotencyKey);
        var fingerprint = IdempotencyFingerprint.ForConfirm(command.PurchaseId, command.ConfirmedBy);
        var replay = await FindReplayAsync(ConfirmOperation, key.Value, command.ConfirmedBy, fingerprint, cancellationToken);
        if (replay is not null)
        {
            return replay;
        }

        var world = await LoadFreshAsync(cancellationToken);
        if (world is null)
        {
            return Failure("not_found", 404, "World not found.");
        }

        try
        {
            for (var attempt = 0; attempt < Math.Max(1, worldOptions.Value.MaxCommitRetries); attempt++)
            {
                var expectedVersion = world.Version;
                var now = DateTimeOffset.UtcNow;
                Purchase purchase;
                try
                {
                    purchase = world.Confirm(command.PurchaseId, command.ConfirmedBy, now);
                }
                catch (DomainException ex)
                {
                    return Failure(ex);
                }

                var purchaseView = WorldMapper.ToView(purchase);
                var payload = new SignalRWorldEvent(
                    WorldEventTypes.PurchaseConfirmed,
                    world.WorldId,
                    world.Version,
                    world.Budget,
                    purchaseView,
                    now);

                var commit = new WorldCommit(
                    world,
                    expectedVersion,
                    purchase,
                    new OutboxEventRecord(
                        Guid.NewGuid(),
                        world.WorldId,
                        WorldEventTypes.PurchaseConfirmed,
                        JsonSerializer.Serialize(payload, JsonOptions),
                        now),
                    new IdempotencyRecord(
                        world.WorldId,
                        ConfirmOperation,
                        key.Value,
                        command.ConfirmedBy,
                        fingerprint,
                        JsonSerializer.Serialize(purchaseView, JsonOptions),
                        200,
                        now));

                var result = await store.CommitAsync(commit, cancellationToken);
                if (result.Status == WorldCommitStatus.Committed)
                {
                    _world = world;
                    await UnregisterExpiryReminderAsync(command.PurchaseId);
                    return new WorldGrainResponse(true, 200, null, null, WorldMapper.ToDto(world), WorldMapper.ToDto(purchase));
                }

                if (result.Status == WorldCommitStatus.IdempotencyConflict)
                {
                    return ToReplay(result.ExistingIdempotency) ?? Failure("conflict", 409, "Idempotency key already used for a different request.");
                }

                world = await LoadFreshAsync(cancellationToken)
                    ?? throw new DomainException(DomainErrorCode.NotFound, "World not found.");
            }

            return Failure("conflict", 409, "World changed concurrently; retry the operation.");
        }
        catch (DomainException ex)
        {
            return Failure(ex);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Confirmation failed for world {WorldId}", this.GetPrimaryKeyString());
            return Failure("error", 500, "World operation failed.");
        }
    }

    /// <summary>
    /// Expires a stale proposal without debiting. Returns the freshly loaded world state, also when the
    /// purchase was already finalized (idempotent no-op) or when a concurrent writer forced a retry.
    /// The expiry reminder is released in every outcome so it never keeps ticking for a finalized purchase.
    /// </summary>
    public async Task<WorldGrainResponse> ExpireAsync(ExpirePurchaseCommand command, CancellationToken cancellationToken)
    {
        var world = await LoadFreshAsync(cancellationToken);
        if (world is null)
        {
            return Failure("not_found", 404, "World not found.");
        }

        try
        {
            for (var attempt = 0; attempt < Math.Max(1, worldOptions.Value.MaxCommitRetries); attempt++)
            {
                var expectedVersion = world.Version;
                var now = DateTimeOffset.UtcNow;
                var purchase = world.Expire(command.PurchaseId, now);
                if (purchase is null)
                {
                    // Unknown or already finalized: nothing to write, but release the reminder.
                    _world = world;
                    await UnregisterExpiryReminderAsync(command.PurchaseId);
                    return new WorldGrainResponse(true, 200, null, null, WorldMapper.ToDto(world), null);
                }

                var payload = new SignalRWorldEvent(
                    WorldEventTypes.WorldUpdated,
                    world.WorldId,
                    world.Version,
                    world.Budget,
                    WorldMapper.ToView(purchase),
                    now);

                var commit = new WorldCommit(
                    world,
                    expectedVersion,
                    purchase,
                    new OutboxEventRecord(
                        Guid.NewGuid(),
                        world.WorldId,
                        WorldEventTypes.WorldUpdated,
                        JsonSerializer.Serialize(payload, JsonOptions),
                        now),
                    null);

                var result = await store.CommitAsync(commit, cancellationToken);
                if (result.Status == WorldCommitStatus.Committed)
                {
                    _world = world;
                    await UnregisterExpiryReminderAsync(command.PurchaseId);
                    return new WorldGrainResponse(true, 200, null, null, WorldMapper.ToDto(world), WorldMapper.ToDto(purchase));
                }

                // A concurrent writer (confirm, expire) changed the world: reload and look again.
                world = await LoadFreshAsync(cancellationToken)
                    ?? throw new DomainException(DomainErrorCode.NotFound, "World not found.");
            }

            // Retries exhausted: report honestly whether the proposal is still pending.
            if (world.FindPurchase(command.PurchaseId) is { Status: PurchaseStatus.Proposed })
            {
                return Failure("conflict", 409, "World changed concurrently; the proposal was not expired.");
            }

            await UnregisterExpiryReminderAsync(command.PurchaseId);
            return new WorldGrainResponse(true, 200, null, null, WorldMapper.ToDto(world), null);
        }
        catch (DomainException ex)
        {
            return Failure(ex);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Expiry failed for world {WorldId}", this.GetPrimaryKeyString());
            return Failure("error", 500, "World operation failed.");
        }
    }

    public async Task ReceiveReminder(string reminderName, TickStatus status)
    {
        if (!reminderName.StartsWith(ExpireReminderPrefix, StringComparison.Ordinal))
        {
            return;
        }

        if (!Guid.TryParse(reminderName[ExpireReminderPrefix.Length..], out var purchaseId))
        {
            return;
        }

        logger.LogInformation("Expiring stale proposal {PurchaseId} via reminder", purchaseId);
        await ExpireAsync(new ExpirePurchaseCommand(purchaseId), CancellationToken.None);
    }

    /// <summary>Always reads the durable state and refreshes the cached copy.</summary>
    private async Task<World?> LoadFreshAsync(CancellationToken cancellationToken)
    {
        _world = await store.LoadAsync(this.GetPrimaryKeyString(), cancellationToken);
        return _world;
    }

    /// <summary>
    /// Replays a stored response only for the same participant sending the identical request. Keys are
    /// unique per world and operation, so another participant (or a different request) receives 409 and
    /// never sees the stored response.
    /// </summary>
    private async Task<WorldGrainResponse?> FindReplayAsync(
        string operation,
        string key,
        string actor,
        string fingerprint,
        CancellationToken cancellationToken)
    {
        var record = await store.FindIdempotencyAsync(this.GetPrimaryKeyString(), operation, key, cancellationToken);
        if (record is null)
        {
            return null;
        }

        if (!string.Equals(record.Actor, actor, StringComparison.Ordinal))
        {
            return Failure("conflict", 409, "Idempotency key already used by another participant.");
        }

        if (!string.Equals(record.RequestFingerprint, fingerprint, StringComparison.Ordinal))
        {
            return Failure("conflict", 409, "Idempotency key was already used for a different request.");
        }

        return ToReplay(record);
    }

    private static WorldGrainResponse? ToReplay(IdempotencyRecord? record)
    {
        if (record is null)
        {
            return null;
        }

        var view = JsonSerializer.Deserialize<PurchaseView>(record.ResponseJson, JsonOptions);
        return new WorldGrainResponse(
            true,
            record.StatusCode,
            null,
            null,
            null,
            view is null ? null : WorldMapper.ToDto(view));
    }

    private async Task RegisterExpiryReminderAsync(Guid purchaseId)
    {
        var reminder = await this.GetReminder(ExpireReminderPrefix + purchaseId);
        if (reminder is not null)
        {
            return;
        }

        // Orleans requires a positive period at or above the one-minute minimum.
        // The reminder is one-shot in practice: it is unregistered on confirm and on expiry.
        await this.RegisterOrUpdateReminder(
            ExpireReminderPrefix + purchaseId,
            worldOptions.Value.ProposalTtl,
            TimeSpan.FromMinutes(1));
    }

    private async Task UnregisterExpiryReminderAsync(Guid purchaseId)
    {
        var reminder = await this.GetReminder(ExpireReminderPrefix + purchaseId);
        if (reminder is not null)
        {
            await this.UnregisterReminder(reminder);
        }
    }

    private static WorldGrainResponse Failure(DomainException exception) =>
        Failure(ToErrorCode(exception.Code), exception.Code.ToHttpStatusCode(), exception.Message);

    private static WorldGrainResponse Failure(string code, int statusCode, string message) =>
        new(false, statusCode, code, message, null, null);

    private static string ToErrorCode(DomainErrorCode code) => code switch
    {
        DomainErrorCode.Validation => "validation",
        DomainErrorCode.Unauthorized => "unauthorized",
        DomainErrorCode.Forbidden => "forbidden",
        DomainErrorCode.NotFound => "not_found",
        DomainErrorCode.Conflict => "conflict",
        _ => "error",
    };
}

/// <summary>Maps the domain aggregate to the serializable grain DTO and to the API contract view.</summary>
public static class WorldMapper
{
    public static WorldDto ToDto(World world) => new(
        world.WorldId,
        world.Version,
        world.Budget,
        world.Currency,
        world.CreatedAtUtc,
        world.Participants.Select(participant => new ParticipantDto(
            participant.UserName,
            participant.DisplayNameRu,
            participant.DisplayNameEn)).ToList(),
        world.Inventory.Select(item => new InventoryItemDto(item.Key, item.Value)).ToList(),
        world.Purchases.Select(ToDto).ToList());

    public static PurchaseDto ToDto(Purchase purchase) => new(
        purchase.PurchaseId,
        purchase.WorldId,
        purchase.ItemId,
        purchase.Quantity,
        purchase.UnitCost,
        purchase.TotalCost,
        ToStatusString(purchase.Status),
        purchase.ProposedBy,
        purchase.ConfirmedBy,
        purchase.Note,
        purchase.CreatedAtUtc,
        purchase.ConfirmedAtUtc,
        purchase.Version);

    public static PurchaseDto ToDto(PurchaseView view) => new(
        view.PurchaseId,
        view.WorldId,
        view.ItemId,
        view.Quantity,
        view.UnitCost,
        view.TotalCost,
        view.Status,
        view.ProposedBy,
        view.ConfirmedBy,
        view.Note,
        view.CreatedAtUtc,
        view.ConfirmedAtUtc,
        view.Version);

    public static WorldView ToView(World world) => new(
        world.WorldId,
        world.Version,
        world.Budget,
        world.Currency,
        world.Participants.Select(participant => new ParticipantView(
            participant.UserName,
            new LocalizedName(participant.DisplayNameRu, participant.DisplayNameEn))).ToList(),
        world.Inventory.Select(item => new InventoryItemView(item.Key, item.Value)).ToList(),
        world.CreatedAtUtc);

    public static WorldView ToView(WorldDto world) => new(
        world.WorldId,
        world.Version,
        world.Budget,
        world.Currency,
        world.Participants.Select(participant => new ParticipantView(
            participant.UserName,
            new LocalizedName(participant.DisplayNameRu, participant.DisplayNameEn))).ToList(),
        world.Inventory.Select(item => new InventoryItemView(item.ItemId, item.Quantity)).ToList(),
        world.CreatedAtUtc);

    public static PurchaseView ToView(PurchaseDto purchase) => new(
        purchase.PurchaseId,
        purchase.WorldId,
        purchase.ItemId,
        purchase.Quantity,
        purchase.UnitCost,
        purchase.TotalCost,
        purchase.Status,
        purchase.ProposedBy,
        purchase.ConfirmedBy,
        purchase.Note,
        purchase.CreatedAtUtc,
        purchase.ConfirmedAtUtc,
        purchase.Version);

    public static PurchaseView ToView(Purchase purchase) => new(
        purchase.PurchaseId,
        purchase.WorldId,
        purchase.ItemId,
        purchase.Quantity,
        purchase.UnitCost,
        purchase.TotalCost,
        ToStatusString(purchase.Status),
        purchase.ProposedBy,
        purchase.ConfirmedBy,
        purchase.Note,
        purchase.CreatedAtUtc,
        purchase.ConfirmedAtUtc,
        purchase.Version);

    private static string ToStatusString(PurchaseStatus status) => status switch
    {
        PurchaseStatus.Proposed => "proposed",
        PurchaseStatus.Confirmed => "confirmed",
        PurchaseStatus.Cancelled => "cancelled",
        PurchaseStatus.Expired => "expired",
        _ => status.ToString().ToLowerInvariant(),
    };
}
