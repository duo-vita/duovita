using DuoVita.Application;
using DuoVita.Contracts;
using DuoVita.GrainInterfaces;
using Orleans;

namespace DuoVita.Worker.Orleans;

/// <summary>
/// Worker-side publisher. It forwards an outbox event to the notification grain in the API process,
/// where the in-process event bus fans it out to the SignalR hub.
/// </summary>
public sealed class OrleansWorldEventPublisher(IClusterClient clusterClient) : IWorldEventPublisher
{
    public Task PublishAsync(SignalRWorldEvent worldEvent, CancellationToken cancellationToken) =>
        clusterClient
            .GetGrain<IWorldNotificationGrain>("singleton")
            .PublishAsync(ToDto(worldEvent), cancellationToken);

    private static WorldEventDto ToDto(SignalRWorldEvent worldEvent) => new(
        worldEvent.Type,
        worldEvent.WorldId,
        worldEvent.Version,
        worldEvent.Budget,
        worldEvent.Purchase is null ? null : ToDto(worldEvent.Purchase),
        worldEvent.OccurredAtUtc);

    private static PurchaseDto ToDto(PurchaseView purchase) => new(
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
}
