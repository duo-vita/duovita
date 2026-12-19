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
        _world = await store.LoadAsync(this.GetPrimaryKeyString(), cancellationToken);
    }

    public async Task<WorldGrainResponse> GetStateAsync(CancellationToken cancellationToken)
    {
        var world = await GetOrLoadWorldAsync(cancellationToken);
        if (world is null)
        {
            return Failure("not_found", 404, "World not found.");
        }

        return new WorldGrainResponse(true, 200, null, null, WorldMapper.ToDto(world), null);
    }

    public async Task<WorldGrainResponse> ProposeAsync(ProposePurchaseCommand command, CancellationToken cancellationToken)
    {
        var key = IdempotencyKey.Parse(command.IdempotencyKey);
        var replay = await FindReplayAsync(ProposeOperation, key.Value, cancellationToken);
        if (replay is not null)
        {
            return replay;
        }

        var world = await GetOrLoadWorldAsync(cancellationToken);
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
                        JsonSerializer.Serialize(purchaseView, JsonOptions),
                        201,
                        now));

                var result = await store.CommitAsync(commit, cancellationToken);
                if (result.Status == WorldCommitStatus.Committed)
                {
                    await RegisterExpiryReminderAsync(purchase.PurchaseId);
                    return new WorldGrainResponse(true, 201, null, null, WorldMapper.ToDto(world), WorldMapper.ToDto(purchase));
                }

                if (result.Status == WorldCommitStatus.IdempotencyConflict)
                {
                    return ToReplay(result.ExistingIdempotency) ?? Failure("conflict", 409, "Idempotency conflict.");
                }

                world = await store.LoadAsync(world.WorldId, cancellationToken)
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
        var replay = await FindReplayAsync(ConfirmOperation, key.Value, cancellationToken);
        if (replay is not null)
        {
            return replay;
        }

        var world = await GetOrLoadWorldAsync(cancellationToken);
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
                        JsonSerializer.Serialize(purchaseView, JsonOptions),
                        200,
                        now));

                var result = await store.CommitAsync(commit, cancellationToken);
                if (result.Status == WorldCommitStatus.Committed)
                {
                    await UnregisterExpiryReminderAsync(command.PurchaseId);
                    return new WorldGrainResponse(true, 200, null, null, WorldMapper.ToDto(world), WorldMapper.ToDto(purchase));
                }

                if (result.Status == WorldCommitStatus.IdempotencyConflict)
                {
                    return ToReplay(result.ExistingIdempotency) ?? Failure("conflict", 409, "Idempotency conflict.");
                }

                world = await store.LoadAsync(world.WorldId, cancellationToken)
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

    public async Task<WorldGrainResponse> ExpireAsync(ExpirePurchaseCommand command, CancellationToken cancellationToken)
    {
        var world = await GetOrLoadWorldAsync(cancellationToken);
        if (world is null)
        {
            return Failure("not_found", 404, "World not found.");
        }

        try
        {
            var expectedVersion = world.Version;
            var now = DateTimeOffset.UtcNow;
            var purchase = world.Expire(command.PurchaseId, now);
            if (purchase is null)
            {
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
            return result.Status == WorldCommitStatus.Committed
                ? new WorldGrainResponse(true, 200, null, null, WorldMapper.ToDto(world), WorldMapper.ToDto(purchase))
                : Failure("conflict", 409, "World changed concurrently; the proposal was not expired.");
        }
        catch (DomainException ex)
        {
            return Failure(ex);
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

    private async Task<World?> GetOrLoadWorldAsync(CancellationToken cancellationToken)
    {
        if (_world is not null)
        {
            return _world;
        }

        _world = await store.LoadAsync(this.GetPrimaryKeyString(), cancellationToken);
        return _world;
    }

    private async Task<WorldGrainResponse?> FindReplayAsync(string operation, string key, CancellationToken cancellationToken)
    {
        var record = await store.FindIdempotencyAsync(this.GetPrimaryKeyString(), operation, key, cancellationToken);
        return record is null ? null : ToReplay(record);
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
        // The reminder is one-shot in practice: it is unregistered in the first callback.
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
