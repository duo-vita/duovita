using Orleans;

namespace DuoVita.GrainInterfaces;

/// <summary>Well-known Orleans storage provider used for persisted worker job state.</summary>
public static class DuoVitaStorageProviders
{
    public const string JobStore = "job-store";
}

[GenerateSerializer]
public sealed record ParticipantDto(
    [property: Id(0)] string UserName,
    [property: Id(1)] string DisplayNameRu,
    [property: Id(2)] string DisplayNameEn);

[GenerateSerializer]
public sealed record InventoryItemDto(
    [property: Id(0)] string ItemId,
    [property: Id(1)] int Quantity);

[GenerateSerializer]
public sealed record PurchaseDto(
    [property: Id(0)] Guid PurchaseId,
    [property: Id(1)] string WorldId,
    [property: Id(2)] string ItemId,
    [property: Id(3)] int Quantity,
    [property: Id(4)] long UnitCost,
    [property: Id(5)] long TotalCost,
    [property: Id(6)] string Status,
    [property: Id(7)] string ProposedBy,
    [property: Id(8)] string? ConfirmedBy,
    [property: Id(9)] string? Note,
    [property: Id(10)] DateTimeOffset CreatedAtUtc,
    [property: Id(11)] DateTimeOffset? ConfirmedAtUtc,
    [property: Id(12)] long Version);

[GenerateSerializer]
public sealed record WorldDto(
    [property: Id(0)] string WorldId,
    [property: Id(1)] long Version,
    [property: Id(2)] long Budget,
    [property: Id(3)] string Currency,
    [property: Id(4)] DateTimeOffset CreatedAtUtc,
    [property: Id(5)] List<ParticipantDto> Participants,
    [property: Id(6)] List<InventoryItemDto> Inventory,
    [property: Id(7)] List<PurchaseDto> Purchases);

[GenerateSerializer]
public sealed record WorldEventDto(
    [property: Id(0)] string Type,
    [property: Id(1)] string WorldId,
    [property: Id(2)] long Version,
    [property: Id(3)] long? Budget,
    [property: Id(4)] PurchaseDto? Purchase,
    [property: Id(5)] DateTimeOffset OccurredAtUtc);

[GenerateSerializer]
public sealed record ProposePurchaseCommand(
    [property: Id(0)] Guid PurchaseId,
    [property: Id(1)] string ItemId,
    [property: Id(2)] int Quantity,
    [property: Id(3)] string? Note,
    [property: Id(4)] string ProposedBy,
    [property: Id(5)] string IdempotencyKey);

[GenerateSerializer]
public sealed record ConfirmPurchaseCommand(
    [property: Id(0)] Guid PurchaseId,
    [property: Id(1)] string ConfirmedBy,
    [property: Id(2)] string IdempotencyKey);

[GenerateSerializer]
public sealed record ExpirePurchaseCommand(
    [property: Id(0)] Guid PurchaseId);

[GenerateSerializer]
public sealed record WorldGrainResponse(
    [property: Id(0)] bool Succeeded,
    [property: Id(1)] int StatusCode,
    [property: Id(2)] string? ErrorCode,
    [property: Id(3)] string? ErrorMessage,
    [property: Id(4)] WorldDto? World,
    [property: Id(5)] PurchaseDto? Purchase);

[GenerateSerializer]
public sealed record JobDto(
    [property: Id(0)] string JobId,
    [property: Id(1)] string Kind,
    [property: Id(2)] string InputJson,
    [property: Id(3)] string Status,
    [property: Id(4)] string? OutputJson,
    [property: Id(5)] string? Error,
    [property: Id(6)] int Attempts,
    [property: Id(7)] DateTimeOffset CreatedAtUtc,
    [property: Id(8)] DateTimeOffset UpdatedAtUtc);
