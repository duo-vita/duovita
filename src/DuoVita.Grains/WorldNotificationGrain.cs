using DuoVita.Application;
using DuoVita.Contracts;
using DuoVita.GrainInterfaces;
using Orleans;

namespace DuoVita.Grains;

/// <summary>
/// Runs in the API/silo process and forwards a worker-originated event onto the in-process event bus.
/// The SignalR publisher subscribes to that bus, so the worker never needs a SignalR backplane.
/// </summary>
public sealed class WorldNotificationGrain(IEventBus eventBus) : Grain, IWorldNotificationGrain
{
    public Task PublishAsync(WorldEventDto worldEvent, CancellationToken cancellationToken)
    {
        var view = new SignalRWorldEvent(
            worldEvent.Type,
            worldEvent.WorldId,
            worldEvent.Version,
            worldEvent.Budget,
            worldEvent.Purchase is null ? null : ToView(worldEvent.Purchase),
            worldEvent.OccurredAtUtc);

        return eventBus.PublishAsync(view, cancellationToken);
    }

    private static PurchaseView ToView(PurchaseDto purchase) => new(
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
