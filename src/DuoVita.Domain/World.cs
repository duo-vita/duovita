namespace DuoVita.Domain;

/// <summary>
/// Shared world aggregate. It is the single source of truth for budget, inventory and purchase state.
/// The aggregate is framework independent; persistence happens through the application store port.
/// </summary>
public sealed class World
{
    public const string DefaultCurrency = "DV";
    public const int MinParticipants = 2;
    public const int MaxParticipants = 2;
    public const int MaxQuantity = 10;
    public const int MaxNoteLength = 280;
    public const int MaxWorldIdLength = 64;

    private readonly List<Purchase> _purchases = [];
    private readonly Dictionary<string, int> _inventory = new(StringComparer.Ordinal);

    private World(
        string worldId,
        long version,
        long budget,
        string currency,
        DateTimeOffset createdAtUtc,
        IReadOnlyList<Participant> participants)
    {
        WorldId = worldId;
        Version = version;
        Budget = budget;
        Currency = currency;
        CreatedAtUtc = createdAtUtc;
        Participants = participants;
    }

    public string WorldId { get; }
    public long Version { get; private set; }
    public long Budget { get; private set; }
    public string Currency { get; }
    public DateTimeOffset CreatedAtUtc { get; }
    public IReadOnlyList<Participant> Participants { get; }
    public IReadOnlyDictionary<string, int> Inventory => _inventory;
    public IReadOnlyList<Purchase> Purchases => _purchases;

    public static World Create(
        string worldId,
        IReadOnlyList<Participant> participants,
        long budget,
        DateTimeOffset createdAtUtc,
        string currency = DefaultCurrency)
    {
        ValidateIdentity(worldId, participants);
        if (budget < 0)
        {
            throw new DomainException(DomainErrorCode.Validation, "Budget cannot be negative.");
        }

        if (string.IsNullOrWhiteSpace(currency) || currency.Length is < 2 or > 3)
        {
            throw new DomainException(DomainErrorCode.Validation, "Currency must be a two- or three-letter code.");
        }

        return new World(worldId, 1, budget, currency, createdAtUtc, participants);
    }

    /// <summary>Rebuilds the aggregate from durable state without raising domain events.</summary>
    public static World Restore(
        string worldId,
        long version,
        long budget,
        string currency,
        DateTimeOffset createdAtUtc,
        IReadOnlyList<Participant> participants,
        IReadOnlyDictionary<string, int> inventory,
        IEnumerable<Purchase> purchases)
    {
        ValidateIdentity(worldId, participants);
        if (version < 1)
        {
            throw new DomainException(DomainErrorCode.Validation, "World version must be positive.");
        }

        if (budget < 0)
        {
            throw new DomainException(DomainErrorCode.Validation, "Budget cannot be negative.");
        }

        var world = new World(worldId, version, budget, currency, createdAtUtc, participants);
        foreach (var (itemId, quantity) in inventory)
        {
            if (quantity < 0)
            {
                throw new DomainException(DomainErrorCode.Validation, "Inventory quantity cannot be negative.");
            }

            world._inventory[itemId] = quantity;
        }

        foreach (var purchase in purchases)
        {
            if (purchase.WorldId != worldId)
            {
                throw new DomainException(DomainErrorCode.Validation, "Purchase belongs to a different world.");
            }

            world._purchases.Add(purchase);
        }

        return world;
    }

    public bool IsParticipant(string userName) =>
        Participants.Any(participant => string.Equals(participant.UserName, userName, StringComparison.Ordinal));

    /// <summary>Proposes a purchase. Proposal never debits the shared budget.</summary>
    public Purchase Propose(
        Guid purchaseId,
        string itemId,
        int quantity,
        string? note,
        string proposedBy,
        DateTimeOffset now)
    {
        EnsureParticipant(proposedBy);
        if (purchaseId == Guid.Empty)
        {
            throw new DomainException(DomainErrorCode.Validation, "Purchase id is required.");
        }

        var item = Catalog.Find(itemId)
            ?? throw new DomainException(DomainErrorCode.Validation, "Unknown catalog item.");
        if (quantity is < 1 or > MaxQuantity)
        {
            throw new DomainException(DomainErrorCode.Validation, $"Quantity must be between 1 and {MaxQuantity}.");
        }

        if (note?.Length > MaxNoteLength)
        {
            throw new DomainException(DomainErrorCode.Validation, $"Note cannot exceed {MaxNoteLength} characters.");
        }

        if (_purchases.Any(purchase => purchase.PurchaseId == purchaseId))
        {
            throw new DomainException(DomainErrorCode.Conflict, "A purchase with this id already exists.");
        }

        var totalCost = checked(item.Cost * quantity);
        var purchase = new Purchase(
            purchaseId,
            WorldId,
            itemId,
            quantity,
            item.Cost,
            totalCost,
            PurchaseStatus.Proposed,
            proposedBy,
            null,
            note,
            now,
            null,
            1);

        _purchases.Add(purchase);
        Version = checked(Version + 1);
        return purchase;
    }

    /// <summary>
    /// Confirms a proposal by the other participant. Debits exactly once, updates inventory and
    /// bumps the world version. The proposer can never confirm their own proposal.
    /// </summary>
    public Purchase Confirm(Guid purchaseId, string confirmedBy, DateTimeOffset now)
    {
        EnsureParticipant(confirmedBy);
        var purchase = FindPurchase(purchaseId)
            ?? throw new DomainException(DomainErrorCode.NotFound, "Purchase not found.");

        if (purchase.Status != PurchaseStatus.Proposed)
        {
            throw new DomainException(DomainErrorCode.Conflict, "Purchase is already finalized.");
        }

        if (string.Equals(purchase.ProposedBy, confirmedBy, StringComparison.Ordinal))
        {
            throw new DomainException(DomainErrorCode.Conflict, "The proposing participant cannot confirm the purchase.");
        }

        if (Budget < purchase.TotalCost)
        {
            throw new DomainException(DomainErrorCode.Conflict, "Insufficient shared budget.");
        }

        purchase.Status = PurchaseStatus.Confirmed;
        purchase.ConfirmedBy = confirmedBy;
        purchase.ConfirmedAtUtc = now;
        purchase.Version = checked(purchase.Version + 1);

        Budget -= purchase.TotalCost;
        _inventory[purchase.ItemId] = _inventory.GetValueOrDefault(purchase.ItemId) + purchase.Quantity;
        Version = checked(Version + 1);

        if (Budget < 0)
        {
            throw new DomainException(DomainErrorCode.Conflict, "Budget cannot become negative.");
        }

        return purchase;
    }

    /// <summary>Expires a stale proposal without debiting. Idempotent: a finalized purchase is left untouched.</summary>
    public Purchase? Expire(Guid purchaseId, DateTimeOffset now)
    {
        var purchase = FindPurchase(purchaseId);
        if (purchase?.Status != PurchaseStatus.Proposed)
        {
            return null;
        }

        purchase.Status = PurchaseStatus.Expired;
        purchase.Version = checked(purchase.Version + 1);
        Version = checked(Version + 1);
        return purchase;
    }

    public Purchase? FindPurchase(Guid purchaseId) =>
        _purchases.FirstOrDefault(purchase => purchase.PurchaseId == purchaseId);

    private void EnsureParticipant(string userName)
    {
        if (string.IsNullOrWhiteSpace(userName))
        {
            throw new DomainException(DomainErrorCode.Validation, "User name is required.");
        }

        if (!IsParticipant(userName))
        {
            throw new DomainException(DomainErrorCode.Forbidden, "User is not a participant of this world.");
        }
    }

    private static void ValidateIdentity(string worldId, IReadOnlyList<Participant> participants)
    {
        if (string.IsNullOrWhiteSpace(worldId) || worldId.Length > MaxWorldIdLength)
        {
            throw new DomainException(DomainErrorCode.Validation, $"World id must be 1-{MaxWorldIdLength} characters.");
        }

        if (participants.Count is < MinParticipants or > MaxParticipants)
        {
            throw new DomainException(DomainErrorCode.Validation, "A world must have exactly two participants.");
        }

        if (participants.Any(participant => string.IsNullOrWhiteSpace(participant.UserName)))
        {
            throw new DomainException(DomainErrorCode.Validation, "Participant user names are required.");
        }

        if (participants.Select(participant => participant.UserName).Distinct(StringComparer.Ordinal).Count() != participants.Count)
        {
            throw new DomainException(DomainErrorCode.Validation, "Participants must be distinct.");
        }
    }
}