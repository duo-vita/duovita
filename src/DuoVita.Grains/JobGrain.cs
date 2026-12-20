using DuoVita.Application;
using DuoVita.GrainInterfaces;
using Microsoft.Extensions.Options;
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

/// <summary>
/// Persisted worker job state backed by the Orleans ADO.NET storage provider. A job can be claimed
/// MaxJobAttempts times; a crash of the owning worker is tolerated because an in-progress claim is
/// reclaimable after JobLeaseSeconds, and the job becomes terminally failed once the budget is spent.
/// </summary>
[StorageProvider(ProviderName = DuoVitaStorageProviders.JobStore)]
public sealed class JobGrain(IOptions<AiOptions> aiOptions) : Grain<JobState>, IJobGrain
{
    private TimeSpan Lease => TimeSpan.FromSeconds(Math.Max(1, aiOptions.Value.JobLeaseSeconds));

    private int MaxAttempts => Math.Max(1, aiOptions.Value.MaxJobAttempts);

    public override Task OnActivateAsync(CancellationToken cancellationToken)
    {
        State ??= new JobState();
        return base.OnActivateAsync(cancellationToken);
    }

    public async Task<JobDto> EnqueueAsync(string kind, string inputJson)
    {
        var now = DateTimeOffset.UtcNow;
        var jobId = this.GetPrimaryKeyString();
        await PersistAsync(() =>
        {
            State.JobId = jobId;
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
        });
        return ToDto();
    }

    public async Task<JobClaimResult> TryClaimAsync()
    {
        var now = DateTimeOffset.UtcNow;
        var isQueued = string.Equals(State.Status, JobStatuses.Queued, StringComparison.Ordinal);
        var isStaleInProgress = string.Equals(State.Status, JobStatuses.InProgress, StringComparison.Ordinal)
            && now - State.UpdatedAtUtc > Lease;

        if (string.Equals(State.Status, JobStatuses.Succeeded, StringComparison.Ordinal))
        {
            return JobClaimResult.Busy;
        }

        // A terminally failed job is spent forever: report the exhausted budget instead of "busy" so
        // the queue can stop redelivering it.
        var isTerminalFailure = string.Equals(State.Status, JobStatuses.Failed, StringComparison.Ordinal);
        if (isTerminalFailure || ((isQueued || isStaleInProgress) && State.Attempts >= MaxAttempts))
        {
            if (!isTerminalFailure)
            {
                await PersistAsync(() =>
                {
                    State.Status = JobStatuses.Failed;
                    State.Error = $"Job exceeded the maximum of {MaxAttempts} attempts.";
                    State.UpdatedAtUtc = now;
                });
            }

            return JobClaimResult.Exhausted;
        }

        if (!isQueued && !isStaleInProgress)
        {
            return JobClaimResult.Busy;
        }

        await PersistAsync(() =>
        {
            State.Status = JobStatuses.InProgress;
            State.Attempts++;
            State.UpdatedAtUtc = now;
        });
        return JobClaimResult.Claimed;
    }

    public async Task<JobDto> CompleteAsync(string outputJson)
    {
        var now = DateTimeOffset.UtcNow;
        await PersistAsync(() =>
        {
            State.Status = JobStatuses.Succeeded;
            State.OutputJson = outputJson;
            State.Error = null;
            State.UpdatedAtUtc = now;
        });
        return ToDto();
    }

    /// <summary>
    /// Records a failed attempt. Jobs with attempts left return to the queue for a retry; jobs that
    /// spent their budget become terminally failed so a poison job can never loop forever.
    /// </summary>
    public async Task<JobDto> FailAsync(string errorMessage)
    {
        var now = DateTimeOffset.UtcNow;
        await PersistAsync(() =>
        {
            State.Error = errorMessage;
            State.UpdatedAtUtc = now;
            if (State.Attempts >= MaxAttempts)
            {
                State.Status = JobStatuses.Failed;
                State.Error = $"Job failed after {State.Attempts} attempts: {errorMessage}";
            }
            else
            {
                State.Status = JobStatuses.Queued;
            }
        });
        return ToDto();
    }

    public Task<JobDto> GetAsync() => Task.FromResult(ToDto());

    /// <summary>
    /// Applies a state transition and writes it durably. When the store rejects the write, the whole
    /// state is restored to its pre-transition value and the grain is deactivated so the next call
    /// reloads the durable state. A reader that reaches the grain after a failed completion (for
    /// example the worker deciding whether to acknowledge the queue) must never observe a transition
    /// that is not durable: a phantom Succeeded would let the queue forget a job that is still
    /// InProgress on disk, and a message already queued on the activation can read the in-memory copy
    /// before the deactivation completes.
    /// </summary>
    private async Task PersistAsync(Action transition)
    {
        var before = new JobState
        {
            JobId = State.JobId,
            Kind = State.Kind,
            InputJson = State.InputJson,
            Status = State.Status,
            OutputJson = State.OutputJson,
            Error = State.Error,
            Attempts = State.Attempts,
            CreatedAtUtc = State.CreatedAtUtc,
            UpdatedAtUtc = State.UpdatedAtUtc,
        };

        try
        {
            transition();
            await WriteStateAsync();
        }
        catch
        {
            State.JobId = before.JobId;
            State.Kind = before.Kind;
            State.InputJson = before.InputJson;
            State.Status = before.Status;
            State.OutputJson = before.OutputJson;
            State.Error = before.Error;
            State.Attempts = before.Attempts;
            State.CreatedAtUtc = before.CreatedAtUtc;
            State.UpdatedAtUtc = before.UpdatedAtUtc;
            DeactivateOnIdle();
            throw;
        }
    }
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

[GenerateSerializer]
public sealed class InFlightJob
{
    [Id(0)] public string JobId { get; set; } = string.Empty;

    [Id(1)] public DateTimeOffset ClaimedAtUtc { get; set; }
}

[GenerateSerializer]
public sealed class JobQueueState
{
    [Id(0)] public List<string> Pending { get; set; } = [];

    [Id(1)] public List<InFlightJob> InFlight { get; set; } = [];
}

/// <summary>
/// Durable FIFO queue of pending AI job ids, also backed by Orleans storage. A dequeued id stays
/// recorded as in-flight until the worker acknowledges it; if the worker crashes, the id is
/// redelivered once its lease expires, so a job can never get stuck silently.
/// </summary>
[StorageProvider(ProviderName = DuoVitaStorageProviders.JobStore)]
public sealed class AiJobQueueGrain : Grain<JobQueueState>, IAiJobQueueGrain
{
    public override Task OnActivateAsync(CancellationToken cancellationToken)
    {
        State ??= new JobQueueState();
        return base.OnActivateAsync(cancellationToken);
    }

    public async Task EnqueueAsync(string jobId)
    {
        State ??= new JobQueueState();
        if (State.Pending.Contains(jobId)
            || State.InFlight.Any(job => string.Equals(job.JobId, jobId, StringComparison.Ordinal)))
        {
            return;
        }

        State.Pending.Add(jobId);
        await WriteStateAsync();
    }

    public async Task<string?> TryDequeueAsync(TimeSpan lease)
    {
        State ??= new JobQueueState();
        var now = DateTimeOffset.UtcNow;

        // Redeliver in-flight jobs whose owner never acknowledged them (crash or lease expiry).
        var stale = State.InFlight.FirstOrDefault(job => now - job.ClaimedAtUtc > lease);
        if (stale is not null)
        {
            stale.ClaimedAtUtc = now;
            await WriteStateAsync();
            return stale.JobId;
        }

        if (State.Pending.Count == 0)
        {
            return null;
        }

        var jobId = State.Pending[0];
        State.Pending.RemoveAt(0);
        State.InFlight.Add(new InFlightJob { JobId = jobId, ClaimedAtUtc = now });
        await WriteStateAsync();
        return jobId;
    }

    /// <summary>Acknowledges a finished (succeeded or terminally failed) job and forgets it.</summary>
    public async Task CompleteAsync(string jobId)
    {
        State ??= new JobQueueState();
        var removed = State.InFlight.RemoveAll(job => string.Equals(job.JobId, jobId, StringComparison.Ordinal));
        if (removed > 0)
        {
            await WriteStateAsync();
        }
    }

    /// <summary>Moves a failed-but-retryable job back to the end of the pending queue.</summary>
    public async Task RetryAsync(string jobId)
    {
        State ??= new JobQueueState();
        var wasInFlight = State.InFlight.RemoveAll(job => string.Equals(job.JobId, jobId, StringComparison.Ordinal)) > 0;
        if (!wasInFlight && State.Pending.Contains(jobId))
        {
            return;
        }

        State.Pending.Add(jobId);
        await WriteStateAsync();
    }

    public Task<int> GetLengthAsync() => Task.FromResult((State?.Pending.Count ?? 0) + (State?.InFlight.Count ?? 0));
}
