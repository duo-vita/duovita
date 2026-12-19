using DuoVita.Contracts;
using DuoVita.Domain;

namespace DuoVita.Application;

public sealed record ProposeCommand(
    Guid PurchaseId,
    string ItemId,
    int Quantity,
    string? Note,
    string ProposedBy,
    string IdempotencyKey);

public sealed record ConfirmCommand(
    Guid PurchaseId,
    string ConfirmedBy,
    string IdempotencyKey);

public sealed record WorldGatewayResponse(
    bool Succeeded,
    int StatusCode,
    DomainErrorCode? ErrorCode,
    string? ErrorMessage,
    WorldView? World,
    PurchaseView? Purchase);

/// <summary>
/// Application-level gateway to the world grain. The API implements it with Orleans; tests may use
/// an in-memory implementation. Keeping Orleans out of Application protects the dependency rule.
/// </summary>
public interface IWorldGateway
{
    Task<WorldGatewayResponse> GetAsync(string worldId, CancellationToken cancellationToken);

    Task<WorldGatewayResponse> ProposeAsync(
        string worldId,
        ProposeCommand command,
        CancellationToken cancellationToken);

    Task<WorldGatewayResponse> ConfirmAsync(
        string worldId,
        ConfirmCommand command,
        CancellationToken cancellationToken);

    Task<WorldGatewayResponse> ExpireAsync(
        string worldId,
        Guid purchaseId,
        CancellationToken cancellationToken);
}
