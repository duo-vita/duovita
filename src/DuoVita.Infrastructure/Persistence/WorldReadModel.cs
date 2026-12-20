using DuoVita.Application;
using DuoVita.Contracts;
using Microsoft.EntityFrameworkCore;

namespace DuoVita.Infrastructure.Persistence;

/// <summary>
/// Read-only projections for world queries. Writes go through the world grain only. Purchases are
/// loaded in one query per request (batched by world ids) instead of one query per world.
/// </summary>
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

        return worlds.Select(ToWorldView).ToList();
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

        var purchases = await LoadPurchasesAsync(worlds.Select(world => world.WorldId).ToList(), cancellationToken);

        return worlds
            .Select(world => new AdminWorldView(
                world.WorldId,
                world.Version,
                world.Budget,
                world.Participants.OrderBy(participant => participant.Order).Select(participant => participant.UserName).ToList(),
                (purchases.GetValueOrDefault(world.WorldId) ?? []).Select(ToPurchaseView).ToList()))
            .ToList();
    }

    /// <summary>One query for every world in the request, grouped by world and ordered by creation time.</summary>
    private async Task<Dictionary<string, List<PurchaseEntity>>> LoadPurchasesAsync(
        List<string> worldIds,
        CancellationToken cancellationToken)
    {
        if (worldIds.Count == 0)
        {
            return new Dictionary<string, List<PurchaseEntity>>(StringComparer.Ordinal);
        }

        var rows = await dbContext.Purchases
            .AsNoTracking()
            .Where(purchase => worldIds.Contains(purchase.WorldId))
            .OrderBy(purchase => purchase.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(purchase => purchase.WorldId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToList(), StringComparer.Ordinal);
    }

    private static WorldView ToWorldView(WorldEntity world) => new(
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
