using DuoVita.Contracts;

namespace DuoVita.Application;

public sealed record ChapterParticipantReadView(
    string UserName,
    string ParticipantId,
    LocalizedName DisplayName,
    int Order);

public sealed record ChapterWishReadView(
    string ParticipantId,
    IReadOnlyList<string> SelectionIds,
    bool ReserveBudget,
    IReadOnlyDictionary<string, string> Reasons,
    string Status,
    long DraftVersion,
    DateTimeOffset? SubmittedAtUtc,
    DateTimeOffset? RevealedAtUtc);

public sealed record ChapterActorReadView(
    string UserName,
    string ParticipantId,
    ChapterWishReadView? Wish);

public sealed record ChapterPartnerReadView(
    string UserName,
    string ParticipantId,
    string? WishStatus,
    bool HasSubmittedWishes);

public sealed record ChapterProposalReadView(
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

public sealed record ChapterFinishReadView(
    Guid FinishRequestId,
    long RecapVersion,
    string RecapHash,
    string RequestedByParticipantId,
    string? SecondAgreedByParticipantId,
    string Status,
    DateTimeOffset RequestedAtUtc,
    DateTimeOffset? ResolvedAtUtc);

public sealed record ChapterKeepsakeReadView(
    Guid KeepsakeId,
    long FinalVersion,
    string FinalStateHash,
    long Balance,
    IReadOnlyDictionary<string, int> Inventory,
    LocalizedName Title,
    string ThumbnailReference,
    DateTimeOffset CreatedAtUtc);

/// <summary>Actor-specific chapter projection. Private partner wishes are deliberately not represented.</summary>
public sealed record ChapterReadView(
    string ChapterId,
    long Version,
    string ScenarioDefinitionId,
    int ScenarioDefinitionVersion,
    string ScenarioSnapshotHash,
    string ScenarioSnapshotJson,
    string Lifecycle,
    long Balance,
    string Currency,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    DateTimeOffset? EndedAtUtc,
    ChapterActorReadView Self,
    ChapterPartnerReadView? Partner,
    IReadOnlyList<ChapterParticipantReadView> Participants,
    IReadOnlyList<InventoryItemView> Inventory,
    IReadOnlyList<ChapterWishReadView> RevealedWishes,
    IReadOnlyList<ChapterProposalReadView> Proposals,
    ChapterFinishReadView? FinishRequest,
    ChapterKeepsakeReadView? Keepsake);

/// <summary>Invitation query projection; token material and hashes are never returned.</summary>
public sealed record PairInvitationReadView(
    Guid InvitationId,
    string InviterUserName,
    string InviteeUserName,
    string Status,
    string ScenarioDefinitionId,
    int ScenarioDefinitionVersion,
    DateTimeOffset ExpiresAtUtc,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ResolvedAtUtc,
    string? CreatedWorldId);

/// <summary>Read-only projections for API queries. Never used to mutate world state.</summary>
public interface IWorldReadModel : IChapterMembership
{
    Task<IReadOnlyList<WorldView>> ListWorldsAsync(
        string userName,
        bool isAdmin,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<PurchaseView>> ListPurchasesAsync(
        string worldId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<AdminWorldView>> ListAdminWorldsAsync(CancellationToken cancellationToken);

    Task<bool> IsLegacyWorldAsync(string worldId, CancellationToken cancellationToken);

    Task<IReadOnlyList<string>> ListLiveWorldIdsAsync(
        string actorUserName,
        CancellationToken cancellationToken);

    Task<ChapterReadView?> GetChapterAsync(
        string chapterId,
        string actorUserName,
        CancellationToken cancellationToken);

    Task<PairInvitationReadView?> GetInvitationAsync(
        Guid invitationId,
        string actorUserName,
        CancellationToken cancellationToken);

    Task<PairInvitationReadView?> FindInvitationByTokenHashAsync(
        string tokenHash,
        string actorUserName,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<PairInvitationReadView>> ListInvitationsAsync(
        string actorUserName,
        CancellationToken cancellationToken);

    /// <summary>
    /// Feature #52: server-authoritative message history page for one active, fully-consented,
    /// contact-not-prevented chapter member. Returns null when the actor is an outsider, holds stale
    /// consent/privacy, has exited, or the chapter contact is terminal (exit or block).
    /// </summary>
    Task<ChapterMessagesView?> ListChapterMessagesAsync(
        string chapterId,
        string actorUserName,
        long afterSeq,
        int take,
        CancellationToken cancellationToken);

    /// <summary>Admin-only report list (minimal fields; message content is not included).</summary>
    Task<IReadOnlyList<AdminChapterReportView>> ListChapterReportsAsync(
        string? status,
        int take,
        CancellationToken cancellationToken);

    /// <summary>Admin-only evidence for one report plus referenced message content.</summary>
    Task<AdminReportEvidenceView?> GetChapterReportEvidenceAsync(
        Guid reportId,
        CancellationToken cancellationToken);

    /// <summary>Admin-only single report lookup (minimal fields, no message content).</summary>
    Task<AdminChapterReportView?> GetChapterReportAsync(
        Guid reportId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Message ids that exist in exactly this chapter. Used to validate that a report only ever
    /// references messages of the reported chapter (no cross-chapter evidence join).
    /// </summary>
    Task<IReadOnlyList<Guid>> ListChapterMessageIdsAsync(
        string chapterId,
        CancellationToken cancellationToken);
}
