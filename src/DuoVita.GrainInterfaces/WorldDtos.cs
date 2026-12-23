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

/// <summary>Feature #54 optional private post-completion feedback (FR-301).</summary>
[GenerateSerializer]
public sealed record SubmitChapterFeedbackCommand(
    [property: Id(0)] string ActorUserName,
    [property: Id(1)] string ActorParticipantId,
    [property: Id(2)] string Choice,
    [property: Id(3)] string IdempotencyKey);

[GenerateSerializer]
public sealed record WorldGrainResponse(
    [property: Id(0)] bool Succeeded,
    [property: Id(1)] int StatusCode,
    [property: Id(2)] string? ErrorCode,
    [property: Id(3)] string? ErrorMessage,
    [property: Id(4)] WorldDto? World,
    [property: Id(5)] PurchaseDto? Purchase,
    [property: Id(6)] ChapterStateDto? Chapter = null,
    [property: Id(7)] long? Seq = null,
    // Feature #54 feedback acknowledgement: the caller's own answer state only.
    [property: Id(8)] string? FeedbackChoice = null,
    [property: Id(9)] long? FeedbackSubmittedAtUtcTicks = null,
    [property: Id(10)] bool? FeedbackSupersededPrevious = null);

[GenerateSerializer]
public sealed record ChapterMembershipDto(
    [property: Id(0)] string UserName,
    [property: Id(1)] string ParticipantId,
    [property: Id(2)] string DisplayNameRu,
    [property: Id(3)] string DisplayNameEn,
    [property: Id(4)] int Order,
    [property: Id(5)] string Status,
    [property: Id(6)] string? ActiveConsentVersion,
    [property: Id(7)] bool AdultConfirmed,
    [property: Id(8)] bool PrivacyAcknowledged,
    [property: Id(9)] string? PrivacyVersion,
    [property: Id(10)] string Locale,
    [property: Id(11)] DateTimeOffset? JoinedAtUtc,
    [property: Id(12)] DateTimeOffset? ExitedAtUtc);

[GenerateSerializer]
public sealed record ChapterWishDto(
    [property: Id(0)] string ParticipantId,
    [property: Id(1)] List<string> SelectionIds,
    [property: Id(2)] bool ReserveBudget,
    [property: Id(3)] Dictionary<string, string> Reasons,
    [property: Id(4)] string Status,
    [property: Id(5)] long DraftVersion,
    [property: Id(6)] DateTimeOffset? SubmittedAtUtc,
    [property: Id(7)] DateTimeOffset? RevealedAtUtc);

[GenerateSerializer]
public sealed record ChapterProposalDto(
    [property: Id(0)] Guid ProposalId,
    [property: Id(1)] string WorldId,
    [property: Id(2)] string ItemId,
    [property: Id(3)] int Quantity,
    [property: Id(4)] long UnitPrice,
    [property: Id(5)] long TotalCost,
    [property: Id(6)] string ProposedBy,
    [property: Id(7)] long ExpectedWorldVersion,
    [property: Id(8)] string Status,
    [property: Id(9)] string? ResolvedBy,
    [property: Id(10)] DateTimeOffset CreatedAtUtc,
    [property: Id(11)] DateTimeOffset? ResolvedAtUtc);

[GenerateSerializer]
public sealed record ChapterFinishRequestDto(
    [property: Id(0)] Guid FinishRequestId,
    [property: Id(1)] string WorldId,
    [property: Id(2)] long RecapVersion,
    [property: Id(3)] string RecapHash,
    [property: Id(4)] string RequestedBy,
    [property: Id(5)] string? SecondAgreedBy,
    [property: Id(6)] string Status,
    [property: Id(7)] string RecapSnapshotJson,
    [property: Id(8)] DateTimeOffset RequestedAtUtc,
    [property: Id(9)] DateTimeOffset? ResolvedAtUtc);

[GenerateSerializer]
public sealed record ChapterKeepsakeDto(
    [property: Id(0)] Guid KeepsakeId,
    [property: Id(1)] string WorldId,
    [property: Id(2)] long FinalVersion,
    [property: Id(3)] string FinalStateHash,
    [property: Id(4)] long Balance,
    [property: Id(5)] Dictionary<string, int> Inventory,
    [property: Id(6)] string TitleRu,
    [property: Id(7)] string TitleEn,
    [property: Id(8)] string ThumbnailReference,
    [property: Id(9)] DateTimeOffset CreatedAtUtc);

[GenerateSerializer]
public sealed record ChapterStateDto(
    [property: Id(0)] string ChapterId,
    [property: Id(1)] long Version,
    [property: Id(2)] string ScenarioDefinitionId,
    [property: Id(3)] int ScenarioDefinitionVersion,
    [property: Id(4)] string ScenarioSnapshotHash,
    [property: Id(5)] string ScenarioSnapshotJson,
    [property: Id(6)] string Lifecycle,
    [property: Id(7)] long Balance,
    [property: Id(8)] string Currency,
    [property: Id(9)] DateTimeOffset CreatedAtUtc,
    [property: Id(10)] DateTimeOffset? CompletedAtUtc,
    [property: Id(11)] DateTimeOffset? EndedAtUtc,
    [property: Id(12)] string? EndedBy,
    [property: Id(13)] List<ChapterMembershipDto> Memberships,
    [property: Id(14)] List<InventoryItemDto> Inventory,
    [property: Id(15)] List<ChapterWishDto> Wishes,
    [property: Id(16)] List<ChapterProposalDto> Proposals,
    [property: Id(17)] ChapterFinishRequestDto? FinishRequest,
    [property: Id(18)] ChapterKeepsakeDto? Keepsake);

[GenerateSerializer]
public sealed record SubmitWishesCommand(
    [property: Id(0)] string ActorUserName,
    [property: Id(1)] List<string> SelectionIds,
    [property: Id(2)] bool ReserveBudget,
    [property: Id(3)] Dictionary<string, string> Reasons,
    [property: Id(4)] long DraftVersion,
    [property: Id(5)] long ExpectedWorldVersion,
    [property: Id(6)] string IdempotencyKey);

[GenerateSerializer]
public sealed record WithdrawWishesCommand(
    [property: Id(0)] string ActorUserName,
    [property: Id(1)] long ExpectedWorldVersion,
    [property: Id(2)] string IdempotencyKey);

[GenerateSerializer]
public sealed record ProposeChapterPurchaseCommand(
    [property: Id(0)] Guid PurchaseId,
    [property: Id(1)] string ItemId,
    [property: Id(2)] int Quantity,
    [property: Id(3)] string ProposedBy,
    [property: Id(4)] long ExpectedWorldVersion,
    [property: Id(5)] string IdempotencyKey);

[GenerateSerializer]
public sealed record ConfirmChapterPurchaseCommand(
    [property: Id(0)] Guid PurchaseId,
    [property: Id(1)] string ConfirmedBy,
    [property: Id(2)] long ExpectedWorldVersion,
    [property: Id(3)] string IdempotencyKey);

[GenerateSerializer]
public sealed record DeclinePurchaseCommand(
    [property: Id(0)] Guid PurchaseId,
    [property: Id(1)] string DeclinedBy,
    [property: Id(2)] long ExpectedWorldVersion,
    [property: Id(3)] string IdempotencyKey);

[GenerateSerializer]
public sealed record WithdrawPurchaseCommand(
    [property: Id(0)] Guid PurchaseId,
    [property: Id(1)] string WithdrawnBy,
    [property: Id(2)] long ExpectedWorldVersion,
    [property: Id(3)] string IdempotencyKey);

[GenerateSerializer]
public sealed record SuggestAlternativeCommand(
    [property: Id(0)] Guid PurchaseId,
    [property: Id(1)] string SuggestedBy,
    [property: Id(2)] long ExpectedWorldVersion,
    [property: Id(3)] string IdempotencyKey);

[GenerateSerializer]
public sealed record RequestFinishCommand(
    [property: Id(0)] Guid FinishRequestId,
    [property: Id(1)] string RequestedBy,
    [property: Id(2)] long RecapVersion,
    [property: Id(3)] string RecapHash,
    [property: Id(4)] long ExpectedWorldVersion,
    [property: Id(5)] string IdempotencyKey);

[GenerateSerializer]
public sealed record AgreeFinishCommand(
    [property: Id(0)] Guid FinishRequestId,
    [property: Id(1)] string AgreedBy,
    [property: Id(2)] long RecapVersion,
    [property: Id(3)] string RecapHash,
    [property: Id(4)] long ExpectedWorldVersion,
    [property: Id(5)] string IdempotencyKey);

[GenerateSerializer]
public sealed record WithdrawFinishCommand(
    [property: Id(0)] Guid FinishRequestId,
    [property: Id(1)] string WithdrawnBy,
    [property: Id(2)] long ExpectedWorldVersion,
    [property: Id(3)] string IdempotencyKey);

[GenerateSerializer]
public sealed record ExitChapterCommand(
    [property: Id(0)] string ExitedBy,
    [property: Id(1)] long ExpectedWorldVersion,
    [property: Id(2)] string IdempotencyKey);

/// <summary>Feature #52 text message send. Validation and safety filters run inside the grain.</summary>
[GenerateSerializer]
public sealed record SendChapterMessageCommand(
    [property: Id(0)] string SenderUserName,
    [property: Id(1)] string Body,
    [property: Id(2)] string IdempotencyKey);

/// <summary>Feature #52 block action: terminal contact prevention for both participants.</summary>
[GenerateSerializer]
public sealed record BlockChapterCommand(
    [property: Id(0)] string BlockedBy,
    [property: Id(1)] long ExpectedWorldVersion,
    [property: Id(2)] string IdempotencyKey);

/// <summary>Private-safe live invalidation. Chapter content is fetched through an actor-authorized read.</summary>
[GenerateSerializer]
public sealed record ChapterInvalidationDto(
    [property: Id(0)] Guid EventId,
    [property: Id(1)] string Type,
    [property: Id(2)] string ChapterId,
    [property: Id(3)] long Version,
    [property: Id(4)] DateTimeOffset OccurredAtUtc);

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
