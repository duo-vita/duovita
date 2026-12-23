using DuoVita.Contracts;
using DuoVita.Domain;

namespace DuoVita.Application;

public sealed record ProposeCommand(
    Guid PurchaseId,
    string ItemId,
    int Quantity,
    string? Note,
    string ProposedBy,
    string IdempotencyKey);

public sealed record ConfirmCommand(
    Guid PurchaseId,
    string ConfirmedBy,
    string IdempotencyKey);

public sealed record GetChapterQuery(
    string ActorUserName,
    string ActorParticipantId);

public sealed record SubmitWishesCommand(
    string ActorUserName,
    string ActorParticipantId,
    long ExpectedVersion,
    long DraftVersion,
    IReadOnlyList<string> SelectionIds,
    bool ReserveBudget,
    IReadOnlyDictionary<string, WishReason> Reasons,
    string IdempotencyKey);

public sealed record WithdrawWishesCommand(
    string ActorUserName,
    string ActorParticipantId,
    long ExpectedVersion,
    string IdempotencyKey);

public sealed record ProposeChapterPurchaseCommand(
    Guid ProposalId,
    string ItemId,
    string ActorUserName,
    string ActorParticipantId,
    long ExpectedVersion,
    string IdempotencyKey);

public sealed record ConfirmChapterProposalCommand(
    Guid ProposalId,
    string ActorUserName,
    string ActorParticipantId,
    long ExpectedVersion,
    string IdempotencyKey);

public sealed record DeclineChapterProposalCommand(
    Guid ProposalId,
    string ActorUserName,
    string ActorParticipantId,
    long ExpectedVersion,
    string IdempotencyKey);

public sealed record WithdrawChapterProposalCommand(
    Guid ProposalId,
    string ActorUserName,
    string ActorParticipantId,
    long ExpectedVersion,
    string IdempotencyKey);

public sealed record SuggestChapterAlternativeCommand(
    Guid ProposalId,
    string ActorUserName,
    string ActorParticipantId,
    long ExpectedVersion,
    string IdempotencyKey);

public sealed record RequestChapterFinishCommand(
    Guid FinishRequestId,
    string ActorUserName,
    string ActorParticipantId,
    long ExpectedVersion,
    string IdempotencyKey);

public sealed record AgreeChapterFinishCommand(
    Guid FinishRequestId,
    string ActorUserName,
    string ActorParticipantId,
    long ExpectedVersion,
    string IdempotencyKey);

public sealed record WithdrawChapterFinishCommand(
    Guid FinishRequestId,
    string ActorUserName,
    string ActorParticipantId,
    long ExpectedVersion,
    string IdempotencyKey);

public sealed record ExitChapterCommand(
    string ActorUserName,
    string ActorParticipantId,
    long ExpectedVersion,
    string IdempotencyKey);

/// <summary>Feature #52 text message send; validation and filters run server-side in the grain.</summary>
public sealed record SendChapterMessageCommand(
    string ActorUserName,
    string Body,
    string IdempotencyKey);

/// <summary>Feature #52 block action: terminal contact prevention for both participants.</summary>
public sealed record BlockChapterCommand(
    string ActorUserName,
    long ExpectedVersion,
    string IdempotencyKey);

/// <summary>
/// #54 optional private feedback. The grain re-validates completion state, membership and
/// contact prevention; "skip" never reaches storage.
/// </summary>
public sealed record SubmitChapterFeedbackCommand(
    string ActorUserName,
    string ActorParticipantId,
    string Choice,
    string IdempotencyKey);

public sealed record WorldGatewayResponse(
    bool Succeeded,
    int StatusCode,
    DomainErrorCode? ErrorCode,
    string? ErrorMessage,
    WorldView? World,
    PurchaseView? Purchase);

/// <summary>
/// Result of an actor-specific chapter query. The projection type stays outside this layer so DTOs
/// and transport serialization can evolve without weakening the command contract.
/// </summary>
public sealed record ChapterQueryResponse<TView>(
    bool Succeeded,
    int StatusCode,
    DomainErrorCode? ErrorCode,
    string? ErrorMessage,
    TView? Chapter);

/// <summary>Result of a versioned chapter mutation; clients refetch their actor-specific projection.</summary>
public sealed record ChapterGatewayResponse(
    bool Succeeded,
    int StatusCode,
    DomainErrorCode? ErrorCode,
    string? ErrorMessage,
    long? Version);

/// <summary>
/// Result of a feedback submission: the caller's own acknowledgement state only (FR-301/302). The
/// partner's answer never appears anywhere in the API surface.
/// </summary>
public sealed record ChapterFeedbackGatewayResponse(
    bool Succeeded,
    int StatusCode,
    DomainErrorCode? ErrorCode,
    string? ErrorMessage,
    string? Choice = null,
    DateTimeOffset? SubmittedAtUtc = null,
    bool SupersededPreviousAnswer = false);

/// <summary>
/// Application-level gateway to the world grain. The API implements it with Orleans; tests may use
/// an in-memory implementation. Keeping Orleans out of Application protects the dependency rule.
/// Default chapter members allow the foundation adapter to remain source-compatible while T011
/// supplies the serialized grain contract.
/// </summary>
public interface IWorldGateway : IChapterMembership
{
    Task<WorldGatewayResponse> GetAsync(string worldId, CancellationToken cancellationToken);

    Task<WorldGatewayResponse> ProposeAsync(
        string worldId,
        ProposeCommand command,
        CancellationToken cancellationToken);

    Task<WorldGatewayResponse> ConfirmAsync(
        string worldId,
        ConfirmCommand command,
        CancellationToken cancellationToken);

    Task<WorldGatewayResponse> ExpireAsync(
        string worldId,
        Guid purchaseId,
        CancellationToken cancellationToken);

    Task<ChapterQueryResponse<TView>> GetChapterAsync<TView>(
        string chapterId,
        GetChapterQuery query,
        CancellationToken cancellationToken) =>
        UnsupportedChapterOperationAsync<ChapterQueryResponse<TView>>();

    Task<ChapterGatewayResponse> SubmitWishesAsync(
        string chapterId,
        SubmitWishesCommand command,
        CancellationToken cancellationToken) => UnsupportedChapterOperationAsync<ChapterGatewayResponse>();

    Task<ChapterGatewayResponse> WithdrawWishesAsync(
        string chapterId,
        WithdrawWishesCommand command,
        CancellationToken cancellationToken) => UnsupportedChapterOperationAsync<ChapterGatewayResponse>();

    Task<ChapterGatewayResponse> ProposeChapterPurchaseAsync(
        string chapterId,
        ProposeChapterPurchaseCommand command,
        CancellationToken cancellationToken) => UnsupportedChapterOperationAsync<ChapterGatewayResponse>();

    Task<ChapterGatewayResponse> ConfirmChapterProposalAsync(
        string chapterId,
        ConfirmChapterProposalCommand command,
        CancellationToken cancellationToken) => UnsupportedChapterOperationAsync<ChapterGatewayResponse>();

    Task<ChapterGatewayResponse> DeclineChapterProposalAsync(
        string chapterId,
        DeclineChapterProposalCommand command,
        CancellationToken cancellationToken) => UnsupportedChapterOperationAsync<ChapterGatewayResponse>();

    Task<ChapterGatewayResponse> WithdrawChapterProposalAsync(
        string chapterId,
        WithdrawChapterProposalCommand command,
        CancellationToken cancellationToken) => UnsupportedChapterOperationAsync<ChapterGatewayResponse>();

    Task<ChapterGatewayResponse> SuggestChapterAlternativeAsync(
        string chapterId,
        SuggestChapterAlternativeCommand command,
        CancellationToken cancellationToken) => UnsupportedChapterOperationAsync<ChapterGatewayResponse>();

    Task<ChapterGatewayResponse> RequestChapterFinishAsync(
        string chapterId,
        RequestChapterFinishCommand command,
        CancellationToken cancellationToken) => UnsupportedChapterOperationAsync<ChapterGatewayResponse>();

    Task<ChapterGatewayResponse> AgreeChapterFinishAsync(
        string chapterId,
        AgreeChapterFinishCommand command,
        CancellationToken cancellationToken) => UnsupportedChapterOperationAsync<ChapterGatewayResponse>();

    Task<ChapterGatewayResponse> WithdrawChapterFinishAsync(
        string chapterId,
        WithdrawChapterFinishCommand command,
        CancellationToken cancellationToken) => UnsupportedChapterOperationAsync<ChapterGatewayResponse>();

    Task<ChapterGatewayResponse> ExitChapterAsync(
        string chapterId,
        ExitChapterCommand command,
        CancellationToken cancellationToken) => UnsupportedChapterOperationAsync<ChapterGatewayResponse>();

    /// <summary>Feature #52: sends one text message; Version carries the authoritative message seq.</summary>
    Task<ChapterGatewayResponse> SendChapterMessageAsync(
        string chapterId,
        SendChapterMessageCommand command,
        CancellationToken cancellationToken) => UnsupportedChapterOperationAsync<ChapterGatewayResponse>();

    /// <summary>Feature #52: block action; terminal contact prevention for both participants.</summary>
    Task<ChapterGatewayResponse> BlockChapterAsync(
        string chapterId,
        BlockChapterCommand command,
        CancellationToken cancellationToken) => UnsupportedChapterOperationAsync<ChapterGatewayResponse>();

    /// <summary>Feature #54: optional private post-completion feedback (validated in the grain).</summary>
    Task<ChapterFeedbackGatewayResponse> SubmitChapterFeedbackAsync(
        string chapterId,
        SubmitChapterFeedbackCommand command,
        CancellationToken cancellationToken) => Task.FromException<ChapterFeedbackGatewayResponse>(new NotSupportedException(
            "The chapter grain operation is not implemented by this gateway yet."));

    private static Task<TResult> UnsupportedChapterOperationAsync<TResult>() =>
        Task.FromException<TResult>(new NotSupportedException(
            "The chapter grain operation is not implemented by this gateway yet."));
}
