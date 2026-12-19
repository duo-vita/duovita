using Orleans;

namespace DuoVita.GrainInterfaces;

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

    /// <summary>Claims the job for one worker attempt. Returns false when another worker owns it.</summary>
    Task<bool> TryClaimAsync();

    Task<JobDto> CompleteAsync(string outputJson);

    Task<JobDto> FailAsync(string errorMessage);
}

/// <summary>Durable queue of pending AI job ids, also backed by Orleans storage.</summary>
public interface IAiJobQueueGrain : IGrainWithStringKey
{
    Task EnqueueAsync(string jobId);

    Task<string?> TryDequeueAsync();

    Task<int> GetLengthAsync();
}
