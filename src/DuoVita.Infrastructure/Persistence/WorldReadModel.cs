using DuoVita.Application;
using DuoVita.Contracts;
using Microsoft.EntityFrameworkCore;

namespace DuoVita.Infrastructure.Persistence;

/// <summary>Read-only projections for world queries. Writes go through the world grain only.</summary>
public sealed class WorldReadModel(DuoVitaDbContext dbContext) : IWorldReadModel
{
    public async Task<IReadOnlyList<WorldView>> ListWorldsAsync(
        string userName,
        bool isAdmin,
        CancellationToken cancellationToken)
    {
        var query = dbContext.Worlds
            .AsNoTracking()
            .Include(world => world.Participants)
            .Include(world => world.Inventory)
            .AsQueryable();

        if (!isAdmin)
        {
            query = query.Where(world => world.Participants.Any(participant => participant.UserName == userName));
        }

        var worlds = await query.OrderBy(world => world.WorldId).ToListAsync(cancellationToken);
        var views = new List<WorldView>(worlds.Count);
        foreach (var world in worlds)
        {
            views.Add(await ToWorldViewAsync(world, cancellationToken));
        }

        return views;
    }

    public async Task<IReadOnlyList<PurchaseView>> ListPurchasesAsync(
        string worldId,
        CancellationToken cancellationToken)
    {
        var purchases = await dbContext.Purchases
            .AsNoTracking()
            .Where(purchase => purchase.WorldId == worldId)
            .OrderBy(purchase => purchase.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        return purchases.Select(ToPurchaseView).ToList();
    }

    public async Task<IReadOnlyList<AdminWorldView>> ListAdminWorldsAsync(CancellationToken cancellationToken)
    {
        var worlds = await dbContext.Worlds
            .AsNoTracking()
            .Include(world => world.Participants)
            .OrderBy(world => world.WorldId)
            .ToListAsync(cancellationToken);

        var views = new List<AdminWorldView>(worlds.Count);
        foreach (var world in worlds)
        {
            var purchases = await dbContext.Purchases
                .AsNoTracking()
                .Where(purchase => purchase.WorldId == world.WorldId)
                .OrderBy(purchase => purchase.CreatedAtUtc)
                .ToListAsync(cancellationToken);

            views.Add(new AdminWorldView(
                world.WorldId,
                world.Version,
                world.Budget,
                world.Participants.OrderBy(participant => participant.Order).Select(participant => participant.UserName).ToList(),
                purchases.Select(ToPurchaseView).ToList()));
        }

        return views;
    }

    private async Task<WorldView> ToWorldViewAsync(WorldEntity world, CancellationToken cancellationToken)
    {
        var purchases = await dbContext.Purchases
            .AsNoTracking()
            .Where(purchase => purchase.WorldId == world.WorldId)
            .OrderBy(purchase => purchase.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        return new WorldView(
            world.WorldId,
            world.Version,
            world.Budget,
            world.Currency,
            world.Participants
                .OrderBy(participant => participant.Order)
                .Select(participant => new ParticipantView(
                    participant.UserName,
                    new LocalizedName(participant.DisplayNameRu, participant.DisplayNameEn)))
                .ToList(),
            world.Inventory
                .OrderBy(item => item.ItemId)
                .Select(item => new InventoryItemView(item.ItemId, item.Quantity))
                .ToList(),
            world.CreatedAtUtc);
    }

    private static PurchaseView ToPurchaseView(PurchaseEntity purchase) => new(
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
