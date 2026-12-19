using DuoVita.Contracts;

namespace DuoVita.Application;

/// <summary>Read-only projections for API queries. Never used to mutate world state.</summary>
public interface IWorldReadModel
{
    Task<IReadOnlyList<WorldView>> ListWorldsAsync(
        string userName,
        bool isAdmin,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<PurchaseView>> ListPurchasesAsync(
        string worldId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<AdminWorldView>> ListAdminWorldsAsync(CancellationToken cancellationToken);
}
