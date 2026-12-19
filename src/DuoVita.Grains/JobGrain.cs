using DuoVita.GrainInterfaces;
using Orleans;
using Orleans.Providers;
using Orleans.Runtime;

namespace DuoVita.Grains;

[GenerateSerializer]
public sealed class JobState
{
    [Id(0)] public string JobId { get; set; } = string.Empty;

    [Id(1)] public string Kind { get; set; } = string.Empty;

    [Id(2)] public string InputJson { get; set; } = string.Empty;

    [Id(3)] public string Status { get; set; } = JobStatuses.Queued;

    [Id(4)] public string? OutputJson { get; set; }

    [Id(5)] public string? Error { get; set; }

    [Id(6)] public int Attempts { get; set; }

    [Id(7)] public DateTimeOffset CreatedAtUtc { get; set; }

    [Id(8)] public DateTimeOffset UpdatedAtUtc { get; set; }
}

public static class JobStatuses
{
    public const string Queued = "queued";
    public const string InProgress = "in-progress";
    public const string Succeeded = "succeeded";
    public const string Failed = "failed";
}

/// <summary>Persisted worker job state backed by the Orleans ADO.NET storage provider.</summary>
[StorageProvider(ProviderName = DuoVitaStorageProviders.JobStore)]
public sealed class JobGrain : Grain<JobState>, IJobGrain
{
    private static readonly TimeSpan ClaimLease = TimeSpan.FromMinutes(5);

    public override Task OnActivateAsync(CancellationToken cancellationToken)
    {
        State ??= new JobState();
        return base.OnActivateAsync(cancellationToken);
    }

    public async Task<JobDto> EnqueueAsync(string kind, string inputJson)
    {
        var now = DateTimeOffset.UtcNow;
        State.JobId = this.GetPrimaryKeyString();
        State.Kind = kind;
        State.InputJson = inputJson;
        State.Status = JobStatuses.Queued;
        State.OutputJson = null;
        State.Error = null;
        State.UpdatedAtUtc = now;
        if (State.CreatedAtUtc == default)
        {
            State.CreatedAtUtc = now;
        }

        await WriteStateAsync();
        return ToDto();
    }

    public async Task<bool> TryClaimAsync()
    {
        var now = DateTimeOffset.UtcNow;
        var isQueued = string.Equals(State.Status, JobStatuses.Queued, StringComparison.Ordinal);
        var isStaleInProgress = string.Equals(State.Status, JobStatuses.InProgress, StringComparison.Ordinal)
            && now - State.UpdatedAtUtc > ClaimLease;

        if (!isQueued && !isStaleInProgress)
        {
            return false;
        }

        State.Status = JobStatuses.InProgress;
        State.Attempts++;
        State.UpdatedAtUtc = now;
        await WriteStateAsync();
        return true;
    }

    public async Task<JobDto> CompleteAsync(string outputJson)
    {
        State.Status = JobStatuses.Succeeded;
        State.OutputJson = outputJson;
        State.Error = null;
        State.UpdatedAtUtc = DateTimeOffset.UtcNow;
        await WriteStateAsync();
        return ToDto();
    }

    public async Task<JobDto> FailAsync(string errorMessage)
    {
        State.Status = JobStatuses.Failed;
        State.Error = errorMessage;
        State.UpdatedAtUtc = DateTimeOffset.UtcNow;
        await WriteStateAsync();
        return ToDto();
    }

    public Task<JobDto> GetAsync() => Task.FromResult(ToDto());

    private JobDto ToDto() => new(
        State.JobId,
        State.Kind,
        State.InputJson,
        State.Status,
        State.OutputJson,
        State.Error,
        State.Attempts,
        State.CreatedAtUtc,
        State.UpdatedAtUtc);
}

/// <summary>Durable FIFO queue of pending AI job ids, also backed by Orleans storage.</summary>
[StorageProvider(ProviderName = DuoVitaStorageProviders.JobStore)]
public sealed class AiJobQueueGrain : Grain<List<string>>, IAiJobQueueGrain
{
    public override Task OnActivateAsync(CancellationToken cancellationToken)
    {
        State ??= [];
        return base.OnActivateAsync(cancellationToken);
    }

    public async Task EnqueueAsync(string jobId)
    {
        State ??= [];
        if (!State.Contains(jobId, StringComparer.Ordinal))
        {
            State.Add(jobId);
            await WriteStateAsync();
        }
    }

    public async Task<string?> TryDequeueAsync()
    {
        State ??= [];
        if (State.Count == 0)
        {
            return null;
        }

        var jobId = State[0];
        State.RemoveAt(0);
        await WriteStateAsync();
        return jobId;
    }

    public Task<int> GetLengthAsync() => Task.FromResult(State?.Count ?? 0);
}
