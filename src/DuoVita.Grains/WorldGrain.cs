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
    private const string SubmitWishesOperation = "chapter:wishes:submit";
    private const string WithdrawWishesOperation = "chapter:wishes:withdraw";
    private const string ProposeChapterOperation = "chapter:proposal:create";
    private const string ConfirmChapterOperation = "chapter:proposal:confirm";
    private const string DeclineChapterOperation = "chapter:proposal:decline";
    private const string WithdrawChapterOperation = "chapter:proposal:withdraw";
    private const string SuggestAlternativeOperation = "chapter:proposal:suggest-alternative";
    private const string RequestFinishOperation = "chapter:finish:request";
    private const string AgreeFinishOperation = "chapter:finish:agree";
    private const string WithdrawFinishOperation = "chapter:finish:withdraw";
    private const string ExitChapterOperation = "chapter:exit";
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

    public async Task<WorldGrainResponse> GetChapterStateAsync(
        string actorUserName,
        CancellationToken cancellationToken)
    {
        var world = await LoadFreshAsync(cancellationToken);
        if (world is null)
        {
            return Failure("not_found", 404, "Chapter not found.");
        }

        if (!world.IsChapter)
        {
            return Failure("not_found", 404, "Chapter not found.");
        }

        if (!TryGetCurrentChapterActor(world, actorUserName, out _))
        {
            return Failure("forbidden", 403, "Only an active chapter member with current consent and privacy acknowledgement may access this chapter.");
        }

        return new WorldGrainResponse(
            true,
            200,
            null,
            null,
            null,
            null,
            WorldMapper.ToActorDto(world, actorUserName));
    }

    public Task<WorldGrainResponse> SubmitWishesAsync(
        GrainInterfaces.SubmitWishesCommand command,
        CancellationToken cancellationToken) => ExecuteChapterCommandAsync(
            SubmitWishesOperation,
            command.ActorUserName,
            command.IdempotencyKey,
            Fingerprint(command),
            ChapterEventTypes.WishesSubmitted,
            200,
            world => world.SubmitChapterWishes(
                command.ActorUserName,
                command.SelectionIds,
                command.ReserveBudget,
                ParseWishReasons(command.Reasons),
                command.DraftVersion,
                command.ExpectedWorldVersion,
                DateTimeOffset.UtcNow),
            cancellationToken);

    public Task<WorldGrainResponse> WithdrawWishesAsync(
        GrainInterfaces.WithdrawWishesCommand command,
        CancellationToken cancellationToken) => ExecuteChapterCommandAsync(
            WithdrawWishesOperation,
            command.ActorUserName,
            command.IdempotencyKey,
            Fingerprint(command),
            ChapterEventTypes.WishesWithdrawn,
            200,
            world => world.WithdrawChapterWishes(
                command.ActorUserName,
                command.ExpectedWorldVersion,
                DateTimeOffset.UtcNow),
            cancellationToken);

    public Task<WorldGrainResponse> ProposeChapterPurchaseAsync(
        GrainInterfaces.ProposeChapterPurchaseCommand command,
        CancellationToken cancellationToken) => ExecuteChapterCommandAsync(
            ProposeChapterOperation,
            command.ProposedBy,
            command.IdempotencyKey,
            Fingerprint(command),
            ChapterEventTypes.ProposalCreated,
            201,
            world => world.ProposeChapterPurchase(
                command.PurchaseId,
                command.ItemId,
                command.Quantity,
                command.ProposedBy,
                command.ExpectedWorldVersion,
                DateTimeOffset.UtcNow),
            cancellationToken);

    public Task<WorldGrainResponse> ConfirmChapterPurchaseAsync(
        ConfirmChapterPurchaseCommand command,
        CancellationToken cancellationToken) => ExecuteChapterCommandAsync(
            ConfirmChapterOperation,
            command.ConfirmedBy,
            command.IdempotencyKey,
            Fingerprint(command),
            ChapterEventTypes.ProposalConfirmed,
            200,
            world => world.ConfirmChapterPurchase(
                command.PurchaseId,
                command.ConfirmedBy,
                command.ExpectedWorldVersion,
                DateTimeOffset.UtcNow),
            cancellationToken);

    public Task<WorldGrainResponse> DeclinePurchaseAsync(
        DeclinePurchaseCommand command,
        CancellationToken cancellationToken) => ExecuteChapterCommandAsync(
            DeclineChapterOperation,
            command.DeclinedBy,
            command.IdempotencyKey,
            Fingerprint(command),
            ChapterEventTypes.ProposalDeclined,
            200,
            world => world.DeclineChapterProposal(
                command.PurchaseId,
                command.DeclinedBy,
                command.ExpectedWorldVersion,
                DateTimeOffset.UtcNow),
            cancellationToken);

    public Task<WorldGrainResponse> WithdrawPurchaseAsync(
        WithdrawPurchaseCommand command,
        CancellationToken cancellationToken) => ExecuteChapterCommandAsync(
            WithdrawChapterOperation,
            command.WithdrawnBy,
            command.IdempotencyKey,
            Fingerprint(command),
            ChapterEventTypes.ProposalWithdrawn,
            200,
            world => world.WithdrawChapterProposal(
                command.PurchaseId,
                command.WithdrawnBy,
                command.ExpectedWorldVersion,
                DateTimeOffset.UtcNow),
            cancellationToken);

    public Task<WorldGrainResponse> SuggestAlternativeAsync(
        SuggestAlternativeCommand command,
        CancellationToken cancellationToken) => ExecuteChapterCommandAsync(
            SuggestAlternativeOperation,
            command.SuggestedBy,
            command.IdempotencyKey,
            Fingerprint(command),
            ChapterEventTypes.ProposalDeclined,
            200,
            world => world.DeclineChapterProposal(
                command.PurchaseId,
                command.SuggestedBy,
                command.ExpectedWorldVersion,
                DateTimeOffset.UtcNow),
            cancellationToken);

    public Task<WorldGrainResponse> RequestFinishAsync(
        RequestFinishCommand command,
        CancellationToken cancellationToken) => ExecuteChapterCommandAsync(
            RequestFinishOperation,
            command.RequestedBy,
            command.IdempotencyKey,
            Fingerprint(command),
            ChapterEventTypes.FinishRequested,
            201,
            world => world.RequestChapterFinish(
                command.FinishRequestId,
                command.RequestedBy,
                command.ExpectedWorldVersion,
                DateTimeOffset.UtcNow),
            cancellationToken);

    public Task<WorldGrainResponse> AgreeFinishAsync(
        AgreeFinishCommand command,
        CancellationToken cancellationToken) => ExecuteChapterCommandAsync(
            AgreeFinishOperation,
            command.AgreedBy,
            command.IdempotencyKey,
            Fingerprint(command),
            ChapterEventTypes.ChapterCompleted,
            200,
            world => world.AgreeChapterFinish(
                command.FinishRequestId,
                command.AgreedBy,
                command.ExpectedWorldVersion,
                DateTimeOffset.UtcNow),
            cancellationToken);

    public Task<WorldGrainResponse> WithdrawFinishAsync(
        WithdrawFinishCommand command,
        CancellationToken cancellationToken) => ExecuteChapterCommandAsync(
            WithdrawFinishOperation,
            command.WithdrawnBy,
            command.IdempotencyKey,
            Fingerprint(command),
            ChapterEventTypes.FinishWithdrawn,
            200,
            world => world.WithdrawChapterFinish(
                command.FinishRequestId,
                command.WithdrawnBy,
                command.ExpectedWorldVersion,
                DateTimeOffset.UtcNow),
            cancellationToken);

    public Task<WorldGrainResponse> ExitChapterAsync(
        GrainInterfaces.ExitChapterCommand command,
        CancellationToken cancellationToken) => ExecuteChapterCommandAsync(
            ExitChapterOperation,
            command.ExitedBy,
            command.IdempotencyKey,
            Fingerprint(command),
            ChapterEventTypes.ChapterEnded,
            200,
            world =>
            {
                world.ExitChapter(
                    command.ExitedBy,
                    command.ExpectedWorldVersion,
                    DateTimeOffset.UtcNow);
                return true;
            },
            cancellationToken);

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

    private async Task<WorldGrainResponse> ExecuteChapterCommandAsync<T>(
        string operation,
        string actor,
        string idempotencyKey,
        string fingerprint,
        string eventType,
        int statusCode,
        Func<World, T> mutate,
        CancellationToken cancellationToken)
    {
        var key = IdempotencyKey.Parse(idempotencyKey);
        if (operation == ExitChapterOperation)
        {
            var exitReplay = await FindChapterReplayAsync(
                operation,
                key.Value,
                actor,
                fingerprint,
                cancellationToken);
            if (exitReplay is not null)
            {
                return exitReplay;
            }
        }

        var world = await LoadFreshAsync(cancellationToken);
        if (world is null || !world.IsChapter)
        {
            return Failure("not_found", 404, "Chapter not found.");
        }

        if (!TryGetCurrentChapterActor(world, actor, out _))
        {
            return Failure(
                "forbidden",
                403,
                "Only an active chapter member with current consent and privacy acknowledgement may perform this operation.");
        }

        if (operation != ExitChapterOperation)
        {
            var replay = await FindChapterReplayAsync(
                operation,
                key.Value,
                actor,
                fingerprint,
                cancellationToken);
            if (replay is not null)
            {
                return replay;
            }
        }

        try
        {
            for (var attempt = 0; attempt < Math.Max(1, worldOptions.Value.MaxCommitRetries); attempt++)
            {
                if (!TryGetCurrentChapterActor(world, actor, out _))
                {
                    return Failure(
                        "forbidden",
                        403,
                        "Only an active chapter member with current consent and privacy acknowledgement may perform this operation.");
                }

                var expectedVersion = world.Version;
                var now = DateTimeOffset.UtcNow;
                mutate(world);
                var committedVersion = world.Version;
                var invalidation = new SignalRWorldEvent(
                    ChapterEventTypes.ChapterChanged,
                    world.WorldId,
                    committedVersion,
                    null,
                    null,
                    now);
                var commit = new WorldCommit(
                    world,
                    expectedVersion,
                    null,
                    new OutboxEventRecord(
                        Guid.NewGuid(),
                        world.WorldId,
                        operation == SubmitWishesOperation && world.Lifecycle == ChapterLifecycle.Decisions
                            ? ChapterEventTypes.WishesRevealed
                            : eventType,
                        JsonSerializer.Serialize(invalidation, JsonOptions),
                        now),
                    new IdempotencyRecord(
                        world.WorldId,
                        operation,
                        key.Value,
                        actor,
                        fingerprint,
                        JsonSerializer.Serialize(committedVersion, JsonOptions),
                        statusCode,
                        now));

                var result = await store.CommitAsync(commit, cancellationToken);
                if (result.Status == WorldCommitStatus.Committed)
                {
                    _world = world;
                    return ChapterMutationSuccess(
                        statusCode,
                        committedVersion,
                        operation == ExitChapterOperation ? null : WorldMapper.ToActorDto(world, actor));
                }

                if (result.Status == WorldCommitStatus.IdempotencyConflict)
                {
                    return ToChapterReplay(result.ExistingIdempotency)
                        ?? Failure("conflict", 409, "Idempotency key already used for a different request.");
                }

                world = await LoadFreshAsync(cancellationToken)
                    ?? throw new DomainException(DomainErrorCode.NotFound, "Chapter not found.");
            }

            return Failure("conflict", 409, "Chapter changed concurrently; retry the operation.");
        }
        catch (DomainException ex)
        {
            return Failure(ex);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Chapter operation {Operation} failed for world {WorldId}", operation, this.GetPrimaryKeyString());
            return Failure("error", 500, "Chapter operation failed.");
        }
    }

    /// <summary>Always reads the durable state and refreshes the cached copy.</summary>
    private async Task<World?> LoadFreshAsync(CancellationToken cancellationToken)
    {
        _world = await store.LoadAsync(this.GetPrimaryKeyString(), cancellationToken);
        return _world;
    }

    private async Task<WorldGrainResponse?> FindChapterReplayAsync(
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

        return ToChapterReplay(record);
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

    private static WorldGrainResponse? ToChapterReplay(IdempotencyRecord? record)
    {
        if (record is null || !long.TryParse(record.ResponseJson, out var version))
        {
            return null;
        }

        return ChapterMutationSuccess(record.StatusCode, version, null);
    }

    private static WorldGrainResponse ChapterMutationSuccess(
        int statusCode,
        long version,
        ChapterStateDto? chapter) => new(
            true,
            statusCode,
            null,
            null,
            null,
            null,
            chapter ?? new ChapterStateDto(
                string.Empty,
                version,
                string.Empty,
                0,
                string.Empty,
                string.Empty,
                string.Empty,
                0,
                string.Empty,
                default,
                null,
                null,
                null,
                [],
                [],
                [],
                [],
                null,
                null));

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

    private static bool TryGetCurrentChapterActor(
        World world,
        string actorUserName,
        out WorldMembership? membership)
    {
        membership = world.Memberships.FirstOrDefault(candidate =>
            string.Equals(candidate.UserName, actorUserName, StringComparison.Ordinal));
        return membership is not null &&
            membership.IsActive &&
            string.Equals(
                membership.ActiveConsentVersion,
                PairInvitationService.ActiveConsentVersion,
                StringComparison.Ordinal) &&
            string.Equals(
                membership.PrivacyVersion,
                PairInvitationService.CurrentPrivacyVersion,
                StringComparison.Ordinal) &&
            world.Lifecycle != ChapterLifecycle.Ended;
    }

    private static Dictionary<string, WishReason> ParseWishReasons(
        IReadOnlyDictionary<string, string> reasons)
    {
        var parsed = new Dictionary<string, WishReason>(StringComparer.Ordinal);
        foreach (var (itemId, value) in reasons)
        {
            if (!Enum.TryParse<WishReason>(value, ignoreCase: true, out var reason) || !Enum.IsDefined(reason))
            {
                throw new DomainException(DomainErrorCode.Validation, "Unknown wish reason.");
            }

            parsed[itemId] = reason;
        }

        return parsed;
    }

    private static string Fingerprint(object command) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize(command, JsonOptions))));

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
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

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

    public static ChapterStateDto ToActorDto(World world, string actorUserName)
    {
        if (!world.IsChapter || world.Scenario is null || world.Lifecycle is null)
        {
            throw new DomainException(DomainErrorCode.NotFound, "Chapter not found.");
        }

        var actor = world.Memberships.FirstOrDefault(membership =>
            string.Equals(membership.UserName, actorUserName, StringComparison.Ordinal));
        if (actor is null ||
            !actor.IsActive ||
            !string.Equals(
                actor.ActiveConsentVersion,
                PairInvitationService.ActiveConsentVersion,
                StringComparison.Ordinal) ||
            !string.Equals(
                actor.PrivacyVersion,
                PairInvitationService.CurrentPrivacyVersion,
                StringComparison.Ordinal) ||
            world.Lifecycle == ChapterLifecycle.Ended)
        {
            throw new DomainException(
                DomainErrorCode.Forbidden,
                "Only an active chapter member with current consent and privacy acknowledgement may access this chapter.");
        }

        var revealed = world.Wishes.Count == world.Memberships.Count &&
            world.Wishes.Values.All(wish => wish.Status == WishSubmissionStatus.Revealed);
        var wishes = world.Wishes.Values
            .Select(wish => ToDto(wish, revealed || wish.ParticipantId == actor.ParticipantId))
            .OrderBy(wish => wish.ParticipantId, StringComparer.Ordinal)
            .ToList();

        return new ChapterStateDto(
            world.WorldId,
            world.Version,
            world.Scenario.ScenarioId,
            world.Scenario.Version,
            world.Scenario.DefinitionHash,
            JsonSerializer.Serialize(world.Scenario, JsonOptions),
            world.Lifecycle.Value.ToString().ToLowerInvariant(),
            world.Budget,
            world.Currency,
            world.CreatedAtUtc,
            world.CompletedAtUtc,
            world.EndedAtUtc,
            null,
            world.Memberships.Select(ToDto).OrderBy(member => member.Order).ToList(),
            world.Inventory.Select(item => new InventoryItemDto(item.Key, item.Value)).OrderBy(item => item.ItemId).ToList(),
            wishes,
            world.ChapterProposals.Select(ToDto).OrderBy(proposal => proposal.CreatedAtUtc).ToList(),
            ToDto(world.FinishRequest),
            ToDto(world.Keepsake));
    }

    private static ChapterMembershipDto ToDto(WorldMembership membership) => new(
        membership.UserName,
        membership.ParticipantId,
        membership.DisplayNameRu,
        membership.DisplayNameEn,
        membership.Order,
        membership.Status.ToString().ToLowerInvariant(),
        membership.ActiveConsentVersion,
        membership.AdultConfirmed,
        membership.PrivacyAcknowledged,
        membership.PrivacyVersion,
        membership.Locale,
        membership.JoinedAtUtc,
        membership.ExitedAtUtc);

    private static ChapterWishDto ToDto(WishSubmission wish, bool includePrivateContent) => new(
        wish.ParticipantId,
        includePrivateContent ? wish.SelectionIds.ToList() : [],
        includePrivateContent && wish.ReserveBudget,
        includePrivateContent
            ? wish.Reasons.ToDictionary(pair => pair.Key, pair => pair.Value.ToString(), StringComparer.Ordinal)
            : new Dictionary<string, string>(StringComparer.Ordinal),
        wish.Status.ToString().ToLowerInvariant(),
        wish.DraftVersion,
        wish.SubmittedAtUtc,
        wish.RevealedAtUtc);

    private static ChapterProposalDto ToDto(ChapterProposal proposal) => new(
        proposal.ProposalId,
        proposal.WorldId,
        proposal.ItemId,
        proposal.Quantity,
        proposal.UnitPrice,
        proposal.TotalCost,
        proposal.ProposedBy,
        proposal.ExpectedWorldVersion,
        proposal.Status.ToString().ToLowerInvariant(),
        proposal.ResolvedBy,
        proposal.CreatedAtUtc,
        proposal.ResolvedAtUtc);

    private static ChapterFinishRequestDto? ToDto(FinishRequest? request) => request is null
        ? null
        : new ChapterFinishRequestDto(
            request.FinishRequestId,
            request.WorldId,
            request.RecapVersion,
            request.RecapHash,
            request.RequestedBy,
            request.SecondAgreedBy,
            request.Status.ToString().ToLowerInvariant(),
            request.RecapSnapshotJson,
            request.RequestedAtUtc,
            request.ResolvedAtUtc);

    private static ChapterKeepsakeDto? ToDto(ChapterKeepsake? keepsake) => keepsake is null
        ? null
        : new ChapterKeepsakeDto(
            keepsake.KeepsakeId,
            keepsake.WorldId,
            keepsake.FinalVersion,
            keepsake.FinalStateHash,
            keepsake.Balance,
            new Dictionary<string, int>(keepsake.Inventory, StringComparer.Ordinal),
            keepsake.Title.Ru,
            keepsake.Title.En,
            keepsake.ThumbnailReference,
            keepsake.CreatedAtUtc);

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
        world.CreatedAtUtc,
        null);

    public static WorldView ToView(WorldDto world) => new(
        world.WorldId,
        world.Version,
        world.Budget,
        world.Currency,
        world.Participants.Select(participant => new ParticipantView(
            participant.UserName,
            new LocalizedName(participant.DisplayNameRu, participant.DisplayNameEn))).ToList(),
        world.Inventory.Select(item => new InventoryItemView(item.ItemId, item.Quantity)).ToList(),
        world.CreatedAtUtc,
        null);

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
