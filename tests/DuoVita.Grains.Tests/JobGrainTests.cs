using DuoVita.Application;
using DuoVita.GrainInterfaces;
using DuoVita.Worker.Ai;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Orleans;
using Xunit;

namespace DuoVita.Grains.Tests;

/// <summary>
/// Crash-safe AI job queue (HIGH-6): poison jobs stop after a bounded number of attempts, a crashed
/// owner's in-progress job is reclaimed after the lease, and unacknowledged queue entries are
/// redelivered instead of getting stuck. The test silo configures Ai:MaxJobAttempts=2 and
/// Ai:JobLeaseSeconds=1.
/// </summary>
public sealed class JobGrainTests : IClassFixture<OrleansFixture>
{
    private const string QueueKey = "ai-jobs";

    private readonly OrleansFixture _fixture;

    public JobGrainTests(OrleansFixture fixture)
    {
        _fixture = fixture;
    }

    private IJobGrain Job(string id) => _fixture.Cluster.Client.GetGrain<IJobGrain>(id);

    private IAiJobQueueGrain Queue => _fixture.Cluster.Client.GetGrain<IAiJobQueueGrain>(QueueKey);

    [Fact]
    public async Task PoisonJob_BecomesTerminallyFailedAfterMaxAttempts()
    {
        var job = Job("poison-" + Guid.NewGuid().ToString("N"));
        await job.EnqueueAsync("translation", "{\"text\":\"hello\",\"targetLocale\":\"ru\"}");

        Assert.Equal(JobClaimResult.Claimed, await job.TryClaimAsync());
        var firstFailure = await job.FailAsync("provider exploded");
        Assert.Equal(JobStatuses.Queued, firstFailure.Status);
        Assert.Equal(1, firstFailure.Attempts);

        Assert.Equal(JobClaimResult.Claimed, await job.TryClaimAsync());
        var lastFailure = await job.FailAsync("provider exploded again");
        Assert.Equal(JobStatuses.Failed, lastFailure.Status);
        Assert.Equal(2, lastFailure.Attempts);
        Assert.Contains("2 attempts", lastFailure.Error, StringComparison.Ordinal);

        // The budget is spent: no worker can ever claim this job again.
        Assert.Equal(JobClaimResult.Exhausted, await job.TryClaimAsync());
        Assert.Equal(JobStatuses.Failed, (await job.GetAsync()).Status);
    }

    [Fact]
    public async Task StaleInProgressClaim_IsReclaimedAfterTheLease()
    {
        var job = Job("lease-" + Guid.NewGuid().ToString("N"));
        await job.EnqueueAsync("scenario", "{\"json\":\"{}\"}");
        Assert.Equal(JobClaimResult.Claimed, await job.TryClaimAsync());

        // The owner is still inside its lease: nobody else may touch the job.
        Assert.Equal(JobClaimResult.Busy, await job.TryClaimAsync());

        await Task.Delay(TimeSpan.FromSeconds(2));

        // The owner crashed: the claim is stale and another worker reclaims it.
        Assert.Equal(JobClaimResult.Claimed, await job.TryClaimAsync());
        Assert.Equal(2, (await job.GetAsync()).Attempts);
    }

    [Fact]
    public async Task Queue_RedeliversUnacknowledgedJobAfterTheLease()
    {
        var queue = Queue;
        var jobId = "redeliver-" + Guid.NewGuid().ToString("N");
        await queue.EnqueueAsync(jobId);

        Assert.Equal(jobId, await queue.TryDequeueAsync(TimeSpan.FromSeconds(1)));
        Assert.Null(await queue.TryDequeueAsync(TimeSpan.FromSeconds(1)));
        Assert.Equal(1, await queue.GetLengthAsync());

        await Task.Delay(TimeSpan.FromSeconds(2));

        // Still recorded as in-flight, so a crashed worker cannot strand the job.
        Assert.Equal(jobId, await queue.TryDequeueAsync(TimeSpan.FromSeconds(1)));

        await queue.CompleteAsync(jobId);
        Assert.Equal(0, await queue.GetLengthAsync());
        Assert.Null(await queue.TryDequeueAsync(TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public async Task Queue_RetryMovesTheJobBackToPendingAndIgnoresDuplicates()
    {
        var queue = Queue;
        var jobId = "retry-" + Guid.NewGuid().ToString("N");
        await queue.EnqueueAsync(jobId);
        await queue.EnqueueAsync(jobId);
        Assert.Equal(1, await queue.GetLengthAsync());

        Assert.Equal(jobId, await queue.TryDequeueAsync(TimeSpan.FromMinutes(5)));
        await queue.RetryAsync(jobId);
        Assert.Equal(1, await queue.GetLengthAsync());
        Assert.Equal(jobId, await queue.TryDequeueAsync(TimeSpan.FromMinutes(5)));
        await queue.CompleteAsync(jobId);
        Assert.Equal(0, await queue.GetLengthAsync());
    }

    [Fact]
    public async Task SucceededJob_CanBeCompletedAndReadBack()
    {
        var job = Job("success-" + Guid.NewGuid().ToString("N"));
        await job.EnqueueAsync("translation", "{\"text\":\"hello\",\"targetLocale\":\"ru\"}");
        Assert.Equal(JobClaimResult.Claimed, await job.TryClaimAsync());

        var done = await job.CompleteAsync("{\"kind\":\"translation\"}");

        Assert.Equal(JobStatuses.Succeeded, done.Status);
        Assert.Equal(JobStatuses.Succeeded, (await job.GetAsync()).Status);
        Assert.Equal(JobClaimResult.Busy, await job.TryClaimAsync());
    }

    [Fact]
    public async Task SucceededUnacknowledgedJob_IsAcknowledgedOnRedelivery()
    {
        var jobId = "unacked-" + Guid.NewGuid().ToString("N");
        var job = Job(jobId);
        await job.EnqueueAsync("translation", "{\"text\":\"hello\",\"targetLocale\":\"ru\"}");
        await Queue.EnqueueAsync(jobId);

        // The worker finished the job but crashed before acknowledging the queue entry.
        Assert.Equal(jobId, await Queue.TryDequeueAsync(TimeSpan.FromSeconds(1)));
        Assert.Equal(JobClaimResult.Claimed, await job.TryClaimAsync());
        await job.CompleteAsync("{\"kind\":\"translation\"}");
        Assert.Equal(1, await Queue.GetLengthAsync());

        await Task.Delay(TimeSpan.FromSeconds(2));

        var worker = new AiJobWorker(
            _fixture.Cluster.Client,
            null!,
            null!,
            Options.Create(new AiOptions { JobLeaseSeconds = 1 }),
            NullLogger<AiJobWorker>.Instance);

        Assert.True(await worker.ProcessOneAsync(CancellationToken.None));

        Assert.Equal(0, await Queue.GetLengthAsync());
        var after = await job.GetAsync();
        Assert.Equal(JobStatuses.Succeeded, after.Status);
        Assert.Equal(1, after.Attempts);
    }

    [Fact]
    public async Task CompleteAsync_WhenTheStoreRejectsTheWrite_DoesNotReportSucceeded()
    {
        var job = Job("write-failure-" + Guid.NewGuid().ToString("N"));
        await job.EnqueueAsync("translation", "{}");
        Assert.Equal(JobClaimResult.Claimed, await job.TryClaimAsync());
        var versionBefore = await _fixture.ScalarAsync(
            "SELECT max(Version) FROM OrleansStorage WHERE GrainIdExtensionString = @id",
            ("id", job.GetPrimaryKeyString()));

        // The durable write must fail: the Orleans storage table disappears for the duration of the call
        // (unquoted identifiers: the Orleans scripts create the table with PostgreSQL's lowercase folding).
        await _fixture.ExecuteAsync("ALTER TABLE OrleansStorage RENAME TO OrleansStorageOffline");
        Exception? failure = null;
        try
        {
            try
            {
                await job.CompleteAsync("{\"ok\":true}");
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        }
        finally
        {
            await _fixture.ExecuteAsync("ALTER TABLE OrleansStorageOffline RENAME TO OrleansStorage");
        }

        Assert.NotNull(failure);

        // Durable state is untouched: the same storage version, still InProgress.
        Assert.Equal(versionBefore, await _fixture.ScalarAsync(
            "SELECT max(Version) FROM OrleansStorage WHERE GrainIdExtensionString = @id",
            ("id", job.GetPrimaryKeyString())));
        var payload = (string)(await _fixture.ScalarAsync(
            "SELECT encode(PayloadBinary, 'escape') FROM OrleansStorage WHERE GrainIdExtensionString = @id",
            ("id", job.GetPrimaryKeyString())))!;
        Assert.Contains("in-progress", payload, StringComparison.Ordinal);
        Assert.DoesNotContain("succeeded", payload, StringComparison.Ordinal);

        // The next read never reports a phantom Succeeded: the rolled-back grain is deactivated and
        // reloads the durable state.
        var after = await job.GetAsync();
        Assert.Equal(JobStatuses.InProgress, after.Status);
        Assert.Null(after.OutputJson);
        Assert.Equal(1, after.Attempts);
    }
}
