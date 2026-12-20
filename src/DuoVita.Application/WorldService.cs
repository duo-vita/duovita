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
/// is issued at all unless synthetic authentication is enabled (Development or Auth:AllowSyntheticAuth).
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

        return await directory.FindAsync(userName, cancellationToken)
            ?? throw new DomainException(DomainErrorCode.Unauthorized, "Unknown synthetic user.");
    }
}
