using DuoVita.Contracts;
using DuoVita.Domain;
using Microsoft.Extensions.Options;

namespace DuoVita.Application;

/// <summary>Application use cases for the synthetic world slice. Every entry point re-checks authorization.</summary>
public sealed class WorldService(IWorldGateway gateway, IWorldReadModel readModel)
{
    public async Task<IReadOnlyList<WorldView>> ListWorldsAsync(SessionContext session, CancellationToken cancellationToken)
    {
        var userName = session.RequireUserName();
        return await readModel.ListWorldsAsync(userName, session.IsAdmin, cancellationToken);
    }

    public async Task<WorldView> GetWorldAsync(string worldId, SessionContext session, CancellationToken cancellationToken)
    {
        session.RequireUserName();
        if (!await readModel.IsLegacyWorldAsync(worldId, cancellationToken))
        {
            throw new DomainException(DomainErrorCode.NotFound, "World not found.");
        }

        var response = await gateway.GetAsync(worldId, cancellationToken);
        EnsureSucceeded(response);
        var world = response.World
            ?? throw new DomainException(DomainErrorCode.NotFound, "World not found.");
        WorldAuthorization.EnsureCanRead(world, session);
        return world;
    }

    public async Task<IReadOnlyList<PurchaseView>> ListPurchasesAsync(
        string worldId,
        SessionContext session,
        CancellationToken cancellationToken)
    {
        await GetWorldAsync(worldId, session, cancellationToken);
        return await readModel.ListPurchasesAsync(worldId, cancellationToken);
    }

    public async Task<PurchaseView> ProposeAsync(
        string worldId,
        ProposePurchaseRequest request,
        SessionContext session,
        string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        var userName = session.RequireUserName();
        var world = await GetWorldAsync(worldId, session, cancellationToken);
        WorldAuthorization.EnsureParticipant(world, session);

        var key = IdempotencyKey.Parse(idempotencyKey);
        var command = new ProposeCommand(
            Guid.NewGuid(),
            request.ItemId,
            request.Quantity,
            request.Note,
            userName,
            key.Value);

        var response = await gateway.ProposeAsync(worldId, command, cancellationToken);
        EnsureSucceeded(response);
        return response.Purchase
            ?? throw new DomainException(DomainErrorCode.Conflict, "Proposal did not return a purchase.");
    }

    public async Task<PurchaseView> ConfirmAsync(
        string worldId,
        Guid purchaseId,
        SessionContext session,
        string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        var userName = session.RequireUserName();
        var world = await GetWorldAsync(worldId, session, cancellationToken);
        WorldAuthorization.EnsureParticipant(world, session);

        var key = IdempotencyKey.Parse(idempotencyKey);
        var command = new ConfirmCommand(purchaseId, userName, key.Value);
        var response = await gateway.ConfirmAsync(worldId, command, cancellationToken);
        EnsureSucceeded(response);
        return response.Purchase
            ?? throw new DomainException(DomainErrorCode.Conflict, "Confirmation did not return a purchase.");
    }

    public async Task<TView> GetChapterAsync<TView>(
        string chapterId,
        SessionContext session,
        CancellationToken cancellationToken)
        where TView : class
    {
        var membership = await RequireActiveChapterMemberAsync(chapterId, session, cancellationToken);
        var response = await gateway.GetChapterAsync<TView>(
            chapterId,
            new GetChapterQuery(membership.UserName, membership.ParticipantId),
            cancellationToken);
        EnsureSucceeded(response);
        return response.Chapter
            ?? throw new DomainException(DomainErrorCode.NotFound, "Chapter projection was not returned.");
    }

    public Task<long> SubmitWishesAsync(
        string chapterId,
        IReadOnlyList<string> selectionIds,
        bool reserveBudget,
        IReadOnlyDictionary<string, WishReason> reasons,
        long expectedVersion,
        long draftVersion,
        SessionContext session,
        string? idempotencyKey,
        CancellationToken cancellationToken) =>
        ExecuteChapterCommandAsync(
            chapterId,
            expectedVersion,
            session,
            idempotencyKey,
            (membership, key) => gateway.SubmitWishesAsync(
                chapterId,
                new SubmitWishesCommand(
                    membership.UserName,
                    membership.ParticipantId,
                    expectedVersion,
                    RequirePositiveVersion(draftVersion, "Wish draft version"),
                    selectionIds.ToArray(),
                    reserveBudget,
                    new Dictionary<string, WishReason>(reasons, StringComparer.Ordinal),
                    key),
                cancellationToken),
            cancellationToken);

    public Task<long> WithdrawWishesAsync(
        string chapterId,
        long expectedVersion,
        SessionContext session,
        string? idempotencyKey,
        CancellationToken cancellationToken) =>
        ExecuteChapterCommandAsync(
            chapterId,
            expectedVersion,
            session,
            idempotencyKey,
            (membership, key) => gateway.WithdrawWishesAsync(
                chapterId,
                new WithdrawWishesCommand(
                    membership.UserName,
                    membership.ParticipantId,
                    expectedVersion,
                    key),
                cancellationToken),
            cancellationToken);

    public Task<long> ProposeChapterPurchaseAsync(
        string chapterId,
        Guid proposalId,
        string itemId,
        long expectedVersion,
        SessionContext session,
        string? idempotencyKey,
        CancellationToken cancellationToken) =>
        ExecuteChapterCommandAsync(
            chapterId,
            expectedVersion,
            session,
            idempotencyKey,
            (membership, key) => gateway.ProposeChapterPurchaseAsync(
                chapterId,
                new ProposeChapterPurchaseCommand(
                    proposalId,
                    itemId,
                    membership.UserName,
                    membership.ParticipantId,
                    expectedVersion,
                    key),
                cancellationToken),
            cancellationToken);

    public Task<long> ConfirmChapterProposalAsync(
        string chapterId,
        Guid proposalId,
        long expectedVersion,
        SessionContext session,
        string? idempotencyKey,
        CancellationToken cancellationToken) =>
        ExecuteChapterCommandAsync(
            chapterId,
            expectedVersion,
            session,
            idempotencyKey,
            (membership, key) => gateway.ConfirmChapterProposalAsync(
                chapterId,
                new ConfirmChapterProposalCommand(
                    proposalId,
                    membership.UserName,
                    membership.ParticipantId,
                    expectedVersion,
                    key),
                cancellationToken),
            cancellationToken);

    public Task<long> DeclineChapterProposalAsync(
        string chapterId,
        Guid proposalId,
        long expectedVersion,
        SessionContext session,
        string? idempotencyKey,
        CancellationToken cancellationToken) =>
        ExecuteChapterCommandAsync(
            chapterId,
            expectedVersion,
            session,
            idempotencyKey,
            (membership, key) => gateway.DeclineChapterProposalAsync(
                chapterId,
                new DeclineChapterProposalCommand(
                    proposalId,
                    membership.UserName,
                    membership.ParticipantId,
                    expectedVersion,
                    key),
                cancellationToken),
            cancellationToken);

    public Task<long> WithdrawChapterProposalAsync(
        string chapterId,
        Guid proposalId,
        long expectedVersion,
        SessionContext session,
        string? idempotencyKey,
        CancellationToken cancellationToken) =>
        ExecuteChapterCommandAsync(
            chapterId,
            expectedVersion,
            session,
            idempotencyKey,
            (membership, key) => gateway.WithdrawChapterProposalAsync(
                chapterId,
                new WithdrawChapterProposalCommand(
                    proposalId,
                    membership.UserName,
                    membership.ParticipantId,
                    expectedVersion,
                    key),
                cancellationToken),
            cancellationToken);

    public Task<long> SuggestChapterAlternativeAsync(
        string chapterId,
        Guid proposalId,
        long expectedVersion,
        SessionContext session,
        string? idempotencyKey,
        CancellationToken cancellationToken) =>
        ExecuteChapterCommandAsync(
            chapterId,
            expectedVersion,
            session,
            idempotencyKey,
            (membership, key) => gateway.SuggestChapterAlternativeAsync(
                chapterId,
                new SuggestChapterAlternativeCommand(
                    proposalId,
                    membership.UserName,
                    membership.ParticipantId,
                    expectedVersion,
                    key),
                cancellationToken),
            cancellationToken);

    public Task<long> RequestChapterFinishAsync(
        string chapterId,
        Guid finishRequestId,
        long expectedVersion,
        SessionContext session,
        string? idempotencyKey,
        CancellationToken cancellationToken) =>
        ExecuteChapterCommandAsync(
            chapterId,
            expectedVersion,
            session,
            idempotencyKey,
            (membership, key) => gateway.RequestChapterFinishAsync(
                chapterId,
                new RequestChapterFinishCommand(
                    finishRequestId,
                    membership.UserName,
                    membership.ParticipantId,
                    expectedVersion,
                    key),
                cancellationToken),
            cancellationToken);

    public Task<long> AgreeChapterFinishAsync(
        string chapterId,
        Guid finishRequestId,
        long expectedVersion,
        SessionContext session,
        string? idempotencyKey,
        CancellationToken cancellationToken) =>
        ExecuteChapterCommandAsync(
            chapterId,
            expectedVersion,
            session,
            idempotencyKey,
            (membership, key) => gateway.AgreeChapterFinishAsync(
                chapterId,
                new AgreeChapterFinishCommand(
                    finishRequestId,
                    membership.UserName,
                    membership.ParticipantId,
                    expectedVersion,
                    key),
                cancellationToken),
            cancellationToken);

    public Task<long> WithdrawChapterFinishAsync(
        string chapterId,
        Guid finishRequestId,
        long expectedVersion,
        SessionContext session,
        string? idempotencyKey,
        CancellationToken cancellationToken) =>
        ExecuteChapterCommandAsync(
            chapterId,
            expectedVersion,
            session,
            idempotencyKey,
            (membership, key) => gateway.WithdrawChapterFinishAsync(
                chapterId,
                new WithdrawChapterFinishCommand(
                    finishRequestId,
                    membership.UserName,
                    membership.ParticipantId,
                    expectedVersion,
                    key),
                cancellationToken),
            cancellationToken);

    public async Task<long> ExitChapterAsync(
        string chapterId,
        long expectedVersion,
        SessionContext session,
        string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        var actorUserName = session.RequireUserName();
        if (session.IsAdmin)
        {
            throw new DomainException(
                DomainErrorCode.Forbidden,
                "Admin access does not grant chapter membership.");
        }

        var membership = await gateway.GetChapterMembershipAsync(chapterId, actorUserName, cancellationToken);
        if (membership?.Status == MembershipStatus.Exited)
        {
            WorldAuthorization.RequireChapterIdentityForExitRetry(chapterId, actorUserName, membership);
        }
        else
        {
            WorldAuthorization.RequireActiveChapterMember(chapterId, actorUserName, membership);
        }

        RequireExpectedVersion(expectedVersion);
        var key = IdempotencyKey.Parse(idempotencyKey);
        var response = await gateway.ExitChapterAsync(
            chapterId,
            new ExitChapterCommand(
                membership!.UserName,
                membership.ParticipantId,
                expectedVersion,
                key.Value),
            cancellationToken);
        EnsureSucceeded(response);
        return response.Version
            ?? throw new DomainException(DomainErrorCode.Conflict, "Chapter command did not return a version.");
    }

    private async Task<long> ExecuteChapterCommandAsync(
        string chapterId,
        long expectedVersion,
        SessionContext session,
        string? idempotencyKey,
        Func<ChapterMembershipSnapshot, string, Task<ChapterGatewayResponse>> command,
        CancellationToken cancellationToken)
    {
        var membership = await RequireActiveChapterMemberAsync(chapterId, session, cancellationToken);
        RequireExpectedVersion(expectedVersion);
        var key = IdempotencyKey.Parse(idempotencyKey);
        var response = await command(membership, key.Value);
        EnsureSucceeded(response);
        return response.Version
            ?? throw new DomainException(DomainErrorCode.Conflict, "Chapter command did not return a version.");
    }

    private async Task<ChapterMembershipSnapshot> RequireActiveChapterMemberAsync(
        string chapterId,
        SessionContext session,
        CancellationToken cancellationToken)
    {
        var actorUserName = session.RequireUserName();
        if (session.IsAdmin)
        {
            throw new DomainException(
                DomainErrorCode.Forbidden,
                "Admin access does not grant chapter membership.");
        }

        var membership = await gateway.GetChapterMembershipAsync(chapterId, actorUserName, cancellationToken);
        return WorldAuthorization.RequireActiveChapterMember(chapterId, actorUserName, membership);
    }

    private static void RequireExpectedVersion(long expectedVersion) =>
        RequirePositiveVersion(expectedVersion, "Expected chapter version");

    private static long RequirePositiveVersion(long version, string name)
    {
        if (version < 1)
        {
            throw new DomainException(DomainErrorCode.Validation, $"{name} must be positive.");
        }

        return version;
    }

    private static void EnsureSucceeded(ChapterGatewayResponse response)
    {
        if (response.Succeeded)
        {
            return;
        }

        throw new DomainException(
            response.ErrorCode ?? DomainErrorCode.Conflict,
            response.ErrorMessage ?? "Chapter operation failed.");
    }

    private static void EnsureSucceeded<TView>(ChapterQueryResponse<TView> response)
    {
        if (response.Succeeded)
        {
            return;
        }

        throw new DomainException(
            response.ErrorCode ?? DomainErrorCode.Conflict,
            response.ErrorMessage ?? "Chapter query failed.");
    }

    private static void EnsureSucceeded(WorldGatewayResponse response)
    {
        if (response.Succeeded)
        {
            return;
        }

        throw new DomainException(
            response.ErrorCode ?? DomainErrorCode.Conflict,
            response.ErrorMessage ?? "World operation failed.");
    }
}

/// <summary>Admin read-only projection service. No admin write operations exist in the approved contract.</summary>
public sealed class AdminService(IWorldReadModel readModel)
{
    public async Task<IReadOnlyList<AdminWorldView>> ListWorldsAsync(
        SessionContext session,
        CancellationToken cancellationToken)
    {
        session.RequireAdmin();
        return await readModel.ListAdminWorldsAsync(cancellationToken);
    }
}

/// <summary>
/// Resolves a synthetic identity for login. Unknown identities never create a session, and no session
/// is issued unless synthetic authentication is enabled. Admin sessions additionally require the
/// independent synthetic-admin operator switch outside Development.
/// </summary>
public sealed class SyntheticUserService(ISyntheticUserDirectory directory, IOptions<AuthOptions> authOptions)
{
    public async Task<SyntheticUser> RequireAsync(string userName, CancellationToken cancellationToken)
    {
        if (!authOptions.Value.AllowSyntheticAuth)
        {
            // Checked before any lookup so the response never reveals whether an identity exists.
            throw new DomainException(DomainErrorCode.Forbidden, "Synthetic authentication is disabled.");
        }

        if (string.IsNullOrWhiteSpace(userName))
        {
            throw new DomainException(DomainErrorCode.Validation, "User name is required.");
        }

        var user = await directory.FindAsync(userName, cancellationToken)
            ?? throw new DomainException(DomainErrorCode.Unauthorized, "Unknown synthetic user.");

        if (user.IsAdmin && !authOptions.Value.AllowSyntheticAdminAuth)
        {
            throw new DomainException(DomainErrorCode.Forbidden, "Synthetic admin authentication is disabled.");
        }

        return user;
    }
}
