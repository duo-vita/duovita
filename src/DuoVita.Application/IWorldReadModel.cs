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
}
