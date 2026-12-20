namespace DuoVita.Contracts;

/// <summary>Event names pushed on the SignalR world hub (group world:{worldId}). Mirrors the approved contract.</summary>
public static class WorldEventTypes
{
    public const string PurchaseProposed = "purchaseProposed";
    public const string PurchaseConfirmed = "purchaseConfirmed";
    public const string WorldUpdated = "worldUpdated";

    public static readonly IReadOnlyList<string> All = [PurchaseProposed, PurchaseConfirmed, WorldUpdated];
}

/// <summary>Allowed values of the health view strings. Mirrors the approved contract.</summary>
public static class HealthValues
{
    public const string Ok = "ok";
    public const string Degraded = "degraded";
    public const string Unavailable = "unavailable";

    public static readonly IReadOnlyList<string> Statuses = [Ok, Degraded];
    public static readonly IReadOnlyList<string> Dependencies = [Ok, Unavailable];
}

/// <summary>Bilingual synthetic display name (Russian pilot, English baseline).</summary>
public sealed record LocalizedName(string Ru, string En);

public sealed record LoginRequest(string UserName);

public sealed record SessionInfo(string UserName, bool IsAuthenticated, IReadOnlyList<string> Roles);

public sealed record CatalogItemView(string ItemId, long Cost, LocalizedName Name);

public sealed record CatalogResponse(IReadOnlyList<CatalogItemView> Items);

public sealed record ParticipantView(string UserName, LocalizedName DisplayName);

public sealed record InventoryItemView(string ItemId, int Quantity);

public sealed record WorldView(
    string WorldId,
    long Version,
    long Budget,
    string Currency,
    IReadOnlyList<ParticipantView> Participants,
    IReadOnlyList<InventoryItemView> Inventory,
    DateTimeOffset CreatedAtUtc);

public sealed record PurchaseView(
    Guid PurchaseId,
    string WorldId,
    string ItemId,
    int Quantity,
    long UnitCost,
    long TotalCost,
    string Status,
    string ProposedBy,
    string? ConfirmedBy,
    string? Note,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ConfirmedAtUtc,
    long Version);

public sealed record ProposePurchaseRequest(string ItemId, int Quantity, string? Note);

/// <summary>Confirmation carries no body fields; the contract allows an empty JSON object.</summary>
public sealed record ConfirmPurchaseRequest();

public sealed record AdminWorldView(
    string WorldId,
    long Version,
    long Budget,
    IReadOnlyList<string> Participants,
    IReadOnlyList<PurchaseView> Purchases);

public sealed record HealthView(
    string Status,
    string Stage,
    string Database,
    string Orleans,
    string Version);

public sealed record SignalRWorldEvent(
    string Type,
    string WorldId,
    long Version,
    long? Budget,
    PurchaseView? Purchase,
    DateTimeOffset OccurredAtUtc);
