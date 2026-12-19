namespace DuoVita.Domain;

/// <summary>A proposed shared purchase. Mutations are orchestrated by <see cref="World"/> so invariants stay together.</summary>
public sealed class Purchase
{
    internal Purchase(
        Guid purchaseId,
        string worldId,
        string itemId,
        int quantity,
        long unitCost,
        long totalCost,
        PurchaseStatus status,
        string proposedBy,
        string? confirmedBy,
        string? note,
        DateTimeOffset createdAtUtc,
        DateTimeOffset? confirmedAtUtc,
        long version)
    {
        PurchaseId = purchaseId;
        WorldId = worldId;
        ItemId = itemId;
        Quantity = quantity;
        UnitCost = unitCost;
        TotalCost = totalCost;
        Status = status;
        ProposedBy = proposedBy;
        ConfirmedBy = confirmedBy;
        Note = note;
        CreatedAtUtc = createdAtUtc;
        ConfirmedAtUtc = confirmedAtUtc;
        Version = version;
    }

    /// <summary>Rebuilds a purchase from durable state.</summary>
    public static Purchase Restore(
        Guid purchaseId,
        string worldId,
        string itemId,
        int quantity,
        long unitCost,
        long totalCost,
        PurchaseStatus status,
        string proposedBy,
        string? confirmedBy,
        string? note,
        DateTimeOffset createdAtUtc,
        DateTimeOffset? confirmedAtUtc,
        long version) => new(
        purchaseId,
        worldId,
        itemId,
        quantity,
        unitCost,
        totalCost,
        status,
        proposedBy,
        confirmedBy,
        note,
        createdAtUtc,
        confirmedAtUtc,
        version);
    public Guid PurchaseId { get; }
    public string WorldId { get; }
    public string ItemId { get; }
    public int Quantity { get; }
    public long UnitCost { get; }
    public long TotalCost { get; }
    public PurchaseStatus Status { get; internal set; }
    public string ProposedBy { get; }
    public string? ConfirmedBy { get; internal set; }
    public string? Note { get; }
    public DateTimeOffset CreatedAtUtc { get; }
    public DateTimeOffset? ConfirmedAtUtc { get; internal set; }
    public long Version { get; internal set; }
}
