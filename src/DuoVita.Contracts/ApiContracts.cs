namespace DuoVita.Contracts;

/// <summary>Event names pushed on the SignalR world hub (group world:{worldId}). Mirrors the approved contract.</summary>
public static class WorldEventTypes
{
    public const string PurchaseProposed = "purchaseProposed";
    public const string PurchaseConfirmed = "purchaseConfirmed";
    public const string WorldUpdated = "worldUpdated";

    public static readonly IReadOnlyList<string> All = [PurchaseProposed, PurchaseConfirmed, WorldUpdated];
}

/// <summary>Stable Feature 002 event names. Live transport carries a private-safe invalidation only.</summary>
public static class ChapterEventTypes
{
    public const string ChapterCreated = "chapterCreated";
    public const string WishesSubmitted = "wishesSubmitted";
    public const string WishesWithdrawn = "wishesWithdrawn";
    public const string WishesRevealed = "wishesRevealed";
    public const string ProposalCreated = "proposalCreated";
    public const string ProposalConfirmed = "proposalConfirmed";
    public const string ProposalDeclined = "proposalDeclined";
    public const string ProposalWithdrawn = "proposalWithdrawn";
    public const string ProposalCancelled = "proposalCancelled";
    public const string FinishRequested = "finishRequested";
    public const string FinishAgreed = "finishAgreed";
    public const string FinishWithdrawn = "finishWithdrawn";
    public const string ChapterCompleted = "chapterCompleted";
    public const string ChapterEnded = "chapterEnded";
    public const string ChapterChanged = "chapterChanged";
    public const string ChapterMessagePosted = "chapterMessagePosted";

    public static readonly IReadOnlyList<string> Durable =
    [
        ChapterCreated,
        WishesSubmitted,
        WishesWithdrawn,
        WishesRevealed,
        ProposalCreated,
        ProposalConfirmed,
        ProposalDeclined,
        ProposalWithdrawn,
        ProposalCancelled,
        FinishRequested,
        FinishAgreed,
        FinishWithdrawn,
        ChapterCompleted,
        ChapterEnded,
    ];
}

/// <summary>Canonical event vocabulary serialized by SignalRWorldEvent.</summary>
public static class SignalRWorldEventTypes
{
    public const string ProgressionChanged = "progressionChanged";

    public const string ProgressionReminderDelivered = "progressionReminderDelivered";

    public static readonly IReadOnlyList<string> All =
    [
        .. WorldEventTypes.All,
        ChapterEventTypes.ChapterChanged,
        ChapterEventTypes.ChapterMessagePosted,
        ProgressionChanged,
        ProgressionReminderDelivered,
    ];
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
    DateTimeOffset CreatedAtUtc,
    string? ScenarioId);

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

public sealed record PairInvitationCreateRequest(
    string InviteeUserName,
    bool AdultConfirmed,
    bool PrivacyAcknowledged,
    string PrivacyVersion,
    string Locale);

public sealed record PairInvitationCreateView(
    Guid InvitationId,
    string Token,
    string InviteeUserName,
    string InviteeDisplayNameRu,
    string InviteeDisplayNameEn,
    DateTimeOffset ExpiresAtUtc,
    string Status);

public sealed record PairInvitationAcceptRequest(
    string Token,
    bool AdultConfirmed,
    bool PrivacyAcknowledged,
    string PrivacyVersion,
    string Locale);

public sealed record PairInvitationAcceptView(
    Guid InvitationId,
    string ChapterId,
    string Status,
    DateTimeOffset AcceptedAtUtc);

public sealed record SubmitChapterWishesRequest(
    IReadOnlyList<string> SelectionIds,
    bool ReserveBudget,
    IReadOnlyDictionary<string, string>? Reasons,
    long ExpectedVersion,
    long DraftVersion);

public sealed record ChapterVersionRequest(long ExpectedVersion);

public sealed record ProposeChapterPurchaseRequest(string ItemId, int Quantity, long ExpectedVersion);

public sealed record ChapterMutationView(long Version);

public sealed record ChapterWishView(
    string ParticipantId,
    IReadOnlyList<string> SelectionIds,
    bool ReserveBudget,
    IReadOnlyDictionary<string, string> Reasons,
    string Status,
    long DraftVersion,
    DateTimeOffset? SubmittedAtUtc,
    DateTimeOffset? RevealedAtUtc);

public sealed record ChapterParticipantDetailView(
    string UserName,
    string ParticipantId,
    LocalizedName DisplayName,
    int Order);

public sealed record ChapterActorView(
    string UserName,
    string ParticipantId,
    ChapterWishView? Wish,
    IReadOnlyList<string> ValidActions);

public sealed record ChapterPartnerView(
    string UserName,
    string ParticipantId,
    string? WishStatus,
    bool HasSubmittedWishes);

public sealed record ChapterCatalogItemView(
    string ItemId,
    long Price,
    LocalizedName Name,
    LocalizedName Description,
    string? ScenePosition,
    int Ordering);

public sealed record ChapterProposalView(
    Guid ProposalId,
    string ItemId,
    int Quantity,
    long UnitPrice,
    long TotalCost,
    string ProposedBy,
    long ExpectedWorldVersion,
    string Status,
    string? ResolvedBy,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ResolvedAtUtc);

public sealed record ChapterFinishRequestView(
    Guid FinishRequestId,
    long RecapVersion,
    string RecapHash,
    string RequestedByParticipantId,
    string? SecondAgreedByParticipantId,
    string Status,
    DateTimeOffset RequestedAtUtc,
    DateTimeOffset? ResolvedAtUtc);

public sealed record ChapterKeepsakeView(
    Guid KeepsakeId,
    long FinalVersion,
    string FinalStateHash,
    long Balance,
    IReadOnlyDictionary<string, int> Inventory,
    LocalizedName Title,
    string ThumbnailReference,
    DateTimeOffset CreatedAtUtc);

/// <summary>Actor-specific Feature 002 projection. Partner wish content is absent until mutual reveal.</summary>
public sealed record ChapterView(
    string ChapterId,
    string ScenarioId,
    int ScenarioVersion,
    string ScenarioSnapshotHash,
    long Version,
    string Lifecycle,
    long Balance,
    string Currency,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    DateTimeOffset? EndedAtUtc,
    ChapterActorView Self,
    ChapterPartnerView? Partner,
    IReadOnlyList<ChapterParticipantDetailView> Participants,
    IReadOnlyList<InventoryItemView> Inventory,
    IReadOnlyList<ChapterCatalogItemView> Catalog,
    IReadOnlyList<ChapterWishView> RevealedWishes,
    IReadOnlyList<ChapterProposalView> Proposals,
    ChapterFinishRequestView? FinishRequest,
    ChapterKeepsakeView? Keepsake);

public static class ChapterActionNames
{
    public const string SubmitWishes = "submit-wishes";
    public const string WithdrawWishes = "withdraw-wishes";
    public const string Propose = "propose";
    public const string ConfirmProposal = "confirm-proposal";
    public const string DeclineProposal = "decline-proposal";
    public const string WithdrawProposal = "withdraw-proposal";
    public const string SuggestAlternative = "suggest-alternative";
    public const string RequestFinish = "request-finish";
    public const string AgreeFinish = "agree-finish";
    public const string WithdrawFinish = "withdraw-finish";
    public const string Exit = "exit";
    public const string Block = "block";
}

/// <summary>
/// Feature #52 pair-scoped text communication. Messages are text-only, at most 600 characters and
/// scoped to exactly the two active, consenting participants of one chapter.
/// </summary>
public sealed record SendChapterMessageRequest(string Body);

public sealed record ChapterMessageView(
    Guid MessageId,
    string ChapterId,
    long Seq,
    string SenderUserName,
    string SenderParticipantId,
    string Body,
    DateTimeOffset CreatedAtUtc);

/// <summary>Server-authoritative history page ordered by seq; clients never own history.</summary>
public sealed record ChapterMessagesView(
    string ChapterId,
    long LatestSeq,
    IReadOnlyList<ChapterMessageView> Messages);

/// <summary>Approved neutral reason codes for participant reports (server-validated enum).</summary>
public static class ChapterReportReasons
{
    public const string Harassment = "harassment";
    public const string SexualContent = "sexual-content";
    public const string ViolenceThreat = "violence-threat";
    public const string Doxxing = "doxxing";
    public const string Spam = "spam";
    public const string Other = "other";

    public static readonly IReadOnlyList<string> All =
        [Harassment, SexualContent, ViolenceThreat, Doxxing, Spam, Other];
}

public sealed record FileChapterReportRequest(
    string ReasonCode,
    IReadOnlyList<Guid>? MessageIds);

/// <summary>Participant-visible report acknowledgement: submission state only (FR-112).</summary>
public sealed record ChapterReportAckView(
    Guid ReportId,
    string Status,
    DateTimeOffset CreatedAtUtc);

public sealed record ResolveChapterReportRequest(string DecisionNote);

/// <summary>
/// Admin moderation view. Evidence is message ids, reason, reporter and timestamps only; message
/// content is delivered solely through the audited evidence endpoint.
/// </summary>
public sealed record AdminChapterReportView(
    Guid ReportId,
    string ChapterId,
    string ReporterUserName,
    string ReporterParticipantId,
    string ReasonCode,
    IReadOnlyList<Guid> MessageIds,
    string Status,
    string? DecisionNote,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ResolvedAtUtc,
    bool ContentRetained);

/// <summary>Audited evidence surface for one report. Message content appears here and nowhere else.</summary>
public sealed record AdminReportEvidenceView(
    Guid ReportId,
    string ChapterId,
    string ReasonCode,
    string Status,
    string ReporterUserName,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ResolvedAtUtc,
    IReadOnlyList<Guid> ReferencedMessageIds,
    IReadOnlyList<ChapterMessageView> Messages,
    bool ContentRemoved);
