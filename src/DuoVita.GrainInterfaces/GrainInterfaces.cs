using Orleans;

namespace DuoVita.GrainInterfaces;

/// <summary>Status values of a persisted job.</summary>
public static class JobStatuses
{
    public const string Queued = "queued";
    public const string InProgress = "in-progress";
    public const string Succeeded = "succeeded";
    public const string Failed = "failed";
}

/// <summary>Outcome of a claim attempt on a persisted job.</summary>
public enum JobClaimResult
{
    /// <summary>The caller owns the job for one attempt.</summary>
    Claimed,

    /// <summary>Another worker owns the job and its lease has not expired.</summary>
    Busy,

    /// <summary>The job exhausted its attempts and is now terminally failed; nothing more to do.</summary>
    Exhausted,
}

/// <summary>
/// Single durable writer for one world. All state changes commit aggregate version, purchase row,
/// outbox event and idempotency entry in one PostgreSQL transaction.
/// </summary>
public interface IWorldGrain : IGrainWithStringKey
{
    Task<WorldGrainResponse> GetStateAsync(CancellationToken cancellationToken);

    Task<WorldGrainResponse> ProposeAsync(ProposePurchaseCommand command, CancellationToken cancellationToken);

    Task<WorldGrainResponse> ConfirmAsync(ConfirmPurchaseCommand command, CancellationToken cancellationToken);

    Task<WorldGrainResponse> ExpireAsync(ExpirePurchaseCommand command, CancellationToken cancellationToken);

    Task<WorldGrainResponse> GetChapterStateAsync(string actorUserName, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Chapter operations are not implemented by this grain version.");

    Task<WorldGrainResponse> SubmitWishesAsync(SubmitWishesCommand command, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Chapter operations are not implemented by this grain version.");

    Task<WorldGrainResponse> WithdrawWishesAsync(WithdrawWishesCommand command, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Chapter operations are not implemented by this grain version.");

    Task<WorldGrainResponse> ProposeChapterPurchaseAsync(ProposeChapterPurchaseCommand command, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Chapter operations are not implemented by this grain version.");

    Task<WorldGrainResponse> ConfirmChapterPurchaseAsync(ConfirmChapterPurchaseCommand command, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Chapter operations are not implemented by this grain version.");

    Task<WorldGrainResponse> DeclinePurchaseAsync(DeclinePurchaseCommand command, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Chapter operations are not implemented by this grain version.");

    Task<WorldGrainResponse> WithdrawPurchaseAsync(WithdrawPurchaseCommand command, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Chapter operations are not implemented by this grain version.");

    Task<WorldGrainResponse> SuggestAlternativeAsync(SuggestAlternativeCommand command, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Chapter operations are not implemented by this grain version.");

    Task<WorldGrainResponse> RequestFinishAsync(RequestFinishCommand command, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Chapter operations are not implemented by this grain version.");

    Task<WorldGrainResponse> AgreeFinishAsync(AgreeFinishCommand command, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Chapter operations are not implemented by this grain version.");

    Task<WorldGrainResponse> WithdrawFinishAsync(WithdrawFinishCommand command, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Chapter operations are not implemented by this grain version.");

    Task<WorldGrainResponse> ExitChapterAsync(ExitChapterCommand command, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Chapter operations are not implemented by this grain version.");

    /// <summary>Feature #52: sends one text message; Seq carries the authoritative message order.</summary>
    Task<WorldGrainResponse> SendChapterMessageAsync(SendChapterMessageCommand command, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Chapter operations are not implemented by this grain version.");

    /// <summary>Feature #52: block action; terminal contact prevention for both participants.</summary>
    Task<WorldGrainResponse> BlockChapterAsync(BlockChapterCommand command, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Chapter operations are not implemented by this grain version.");

    /// <summary>
    /// Feature #54: optional private post-completion feedback. Completion state, membership,
    /// terminal contact prevention and the retention window are enforced server-side; "skip"
    /// stores nothing. The ack fields carry only the caller's own answer state (FR-301/302).
    /// </summary>
    Task<WorldGrainResponse> SubmitChapterFeedbackAsync(SubmitChapterFeedbackCommand command, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Chapter operations are not implemented by this grain version.");
}

/// <summary>Bridges the worker process to the API process's in-process event bus and SignalR hub.</summary>
public interface IWorldNotificationGrain : IGrainWithStringKey
{
    Task PublishAsync(WorldEventDto worldEvent, CancellationToken cancellationToken);
}

/// <summary>Persisted worker job state backed by the Orleans ADO.NET storage provider.</summary>
public interface IJobGrain : IGrainWithStringKey
{
    Task<JobDto> GetAsync();

    Task<JobDto> EnqueueAsync(string kind, string inputJson);

    /// <summary>Claims the job for one worker attempt: Claimed, Busy (lease held) or Exhausted (terminally failed).</summary>
    Task<JobClaimResult> TryClaimAsync();

    Task<JobDto> CompleteAsync(string outputJson);

    /// <summary>Records a failed attempt; the job is requeued while attempts remain and fails terminally afterwards.</summary>
    Task<JobDto> FailAsync(string errorMessage);
}

/// <summary>
/// Durable queue of pending AI job ids, also backed by Orleans storage. Dequeued ids stay in-flight
/// until acknowledged; unacknowledged ids are redelivered after the lease so crashed workers cannot
/// strand a job.
/// </summary>
public interface IAiJobQueueGrain : IGrainWithStringKey
{
    Task EnqueueAsync(string jobId);

    /// <summary>Returns the next pending job id, or an in-flight id whose lease expired.</summary>
    Task<string?> TryDequeueAsync(TimeSpan lease);

    /// <summary>Acknowledges a finished job (succeeded or terminally failed).</summary>
    Task CompleteAsync(string jobId);

    /// <summary>Moves a failed-but-retryable job back to the pending queue.</summary>
    Task RetryAsync(string jobId);

    Task<int> GetLengthAsync();
}
