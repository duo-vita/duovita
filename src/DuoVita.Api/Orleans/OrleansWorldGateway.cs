using DuoVita.Application;
using DuoVita.Contracts;
using DuoVita.Domain;
using DuoVita.GrainInterfaces;
using DuoVita.Grains;
using Orleans;

namespace DuoVita.Api.Orleans;

/// <summary>Orleans implementation of the application world gateway.</summary>
public sealed class OrleansWorldGateway(IClusterClient clusterClient) : IWorldGateway
{
    private IWorldGrain GetGrain(string worldId) => clusterClient.GetGrain<IWorldGrain>(worldId);

    public async Task<WorldGatewayResponse> GetAsync(string worldId, CancellationToken cancellationToken)
    {
        var response = await GetGrain(worldId).GetStateAsync(cancellationToken);
        return Map(response);
    }

    public async Task<WorldGatewayResponse> ProposeAsync(
        string worldId,
        ProposeCommand command,
        CancellationToken cancellationToken)
    {
        var response = await GetGrain(worldId).ProposeAsync(
            new ProposePurchaseCommand(
                command.PurchaseId,
                command.ItemId,
                command.Quantity,
                command.Note,
                command.ProposedBy,
                command.IdempotencyKey),
            cancellationToken);

        return Map(response);
    }

    public async Task<WorldGatewayResponse> ConfirmAsync(
        string worldId,
        ConfirmCommand command,
        CancellationToken cancellationToken)
    {
        var response = await GetGrain(worldId).ConfirmAsync(
            new ConfirmPurchaseCommand(
                command.PurchaseId,
                command.ConfirmedBy,
                command.IdempotencyKey),
            cancellationToken);

        return Map(response);
    }

    public async Task<WorldGatewayResponse> ExpireAsync(
        string worldId,
        Guid purchaseId,
        CancellationToken cancellationToken)
    {
        var response = await GetGrain(worldId).ExpireAsync(
            new ExpirePurchaseCommand(purchaseId),
            cancellationToken);

        return Map(response);
    }

    private static WorldGatewayResponse Map(WorldGrainResponse response) => new(
        response.Succeeded,
        response.StatusCode,
        ParseErrorCode(response.ErrorCode),
        response.ErrorMessage,
        response.World is null ? null : WorldMapper.ToView(response.World),
        response.Purchase is null ? null : WorldMapper.ToView(response.Purchase));

    private static DomainErrorCode? ParseErrorCode(string? code) => code switch
    {
        "validation" => DomainErrorCode.Validation,
        "unauthorized" => DomainErrorCode.Unauthorized,
        "forbidden" => DomainErrorCode.Forbidden,
        "not_found" => DomainErrorCode.NotFound,
        "conflict" => DomainErrorCode.Conflict,
        _ => null,
    };
}
