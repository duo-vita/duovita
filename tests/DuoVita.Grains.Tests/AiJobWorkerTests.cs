using System.Reflection;
using DuoVita.Application;
using DuoVita.GrainInterfaces;
using DuoVita.Worker.Ai;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging.Abstractions;
using Orleans;
using Xunit;

namespace DuoVita.Grains.Tests;

/// <summary>
/// Regression for the compose observation: when the API container (the Orleans silo) is recreated,
/// the worker's job poll used to throw OrleansMessageRejectionException, which stopped the host and
/// triggered a container restart. Transient cluster outages must be retried instead.
/// </summary>
public sealed class AiJobWorkerTests
{
    [Fact]
    public async Task ProcessOneSafely_SwallowsClusterRejectionAndKeepsTheHostAlive()
    {
        var client = DispatchProxy.Create<IClusterClient, ThrowingClientProxy>();
        var worker = new AiJobWorker(client, null!, null!, Options.Create(new AiOptions()), NullLogger<AiJobWorker>.Instance);

        var processed = await worker.ProcessOneSafelyAsync(CancellationToken.None);

        Assert.False(processed);
        Assert.Equal(1, ((ThrowingClientProxy)(object)client).Calls);
    }

    [Fact]
    public async Task ProcessOneSafely_StillPropagatesProgrammingErrors()
    {
        var client = DispatchProxy.Create<IClusterClient, ThrowingClientProxy>();
        ((ThrowingClientProxy)(object)client).Exception = new InvalidOperationException("bug");
        var worker = new AiJobWorker(client, null!, null!, Options.Create(new AiOptions()), NullLogger<AiJobWorker>.Instance);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            worker.ProcessOneSafelyAsync(CancellationToken.None));
    }

    [Fact]
    public async Task QueueAckFailureAfterSuccess_DoesNotRequeueOrFailTheJob()
    {
        var queue = DispatchProxy.Create<IAiJobQueueGrain, FakeQueueProxy>();
        var job = DispatchProxy.Create<IJobGrain, FakeJobProxy>();
        var client = DispatchProxy.Create<IClusterClient, RoutingClientProxy>();
        var routing = (RoutingClientProxy)(object)client;
        routing.Queue = queue;
        routing.Job = job;

        await queue.EnqueueAsync("job-1");
        ((FakeQueueProxy)(object)queue).ThrowOnNextComplete = true;

        var worker = new AiJobWorker(
            client,
            new StubTranslationService(),
            null!,
            Options.Create(new AiOptions { JobLeaseSeconds = 1 }),
            NullLogger<AiJobWorker>.Instance);

        // The job succeeds, but acknowledging the queue fails: it must not be requeued or failed.
        Assert.False(await worker.ProcessOneSafelyAsync(CancellationToken.None));

        var fakeQueue = (FakeQueueProxy)(object)queue;
        var fakeJob = (FakeJobProxy)(object)job;
        Assert.Equal(0, fakeJob.FailCalls);
        Assert.Equal(JobStatuses.Succeeded, fakeJob.Status);
        Assert.Equal(0, fakeQueue.RetryCalls);
        Assert.Equal(1, fakeQueue.InFlightCount);

        // After the lease the unacknowledged id is redelivered, the terminal job is acknowledged, and
        // the queue drains without a second execution.
        await Task.Delay(TimeSpan.FromSeconds(2));
        Assert.True(await worker.ProcessOneSafelyAsync(CancellationToken.None));
        Assert.Equal(0, fakeQueue.InFlightCount);
        Assert.Equal(JobStatuses.Succeeded, fakeJob.Status);
        Assert.Equal(1, fakeJob.Attempts);
        Assert.Equal(0, fakeJob.FailCalls);
    }

    private sealed class StubTranslationService : ITranslationService
    {
        public Task<TranslationResult> TranslateAsync(string text, string targetLocale, CancellationToken cancellationToken) =>
            Task.FromResult(new TranslationResult(text, "translated", targetLocale, "duovita-mock"));
    }

    public class FakeQueueProxy : DispatchProxy
    {
        private readonly List<string> _pending = [];
        private readonly List<(string JobId, DateTimeOffset ClaimedAtUtc)> _inFlight = [];

        public bool ThrowOnNextComplete { get; set; }

        public int RetryCalls { get; private set; }

        public int InFlightCount => _inFlight.Count;

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            switch (targetMethod?.Name)
            {
                case nameof(IAiJobQueueGrain.EnqueueAsync):
                    _pending.Add((string)args![0]!);
                    return Task.CompletedTask;

                case nameof(IAiJobQueueGrain.TryDequeueAsync):
                    var now = DateTimeOffset.UtcNow;
                    var lease = (TimeSpan)args![0]!;
                    var staleIndex = _inFlight.FindIndex(entry => now - entry.ClaimedAtUtc > lease);
                    if (staleIndex >= 0)
                    {
                        var stale = _inFlight[staleIndex];
                        _inFlight[staleIndex] = (stale.JobId, now);
                        return Task.FromResult<string?>(stale.JobId);
                    }

                    if (_pending.Count == 0)
                    {
                        return Task.FromResult<string?>(null);
                    }

                    var jobId = _pending[0];
                    _pending.RemoveAt(0);
                    _inFlight.Add((jobId, now));
                    return Task.FromResult<string?>(jobId);

                case nameof(IAiJobQueueGrain.CompleteAsync):
                    if (ThrowOnNextComplete)
                    {
                        ThrowOnNextComplete = false;
                        throw new OrleansException("queue unavailable");
                    }

                    _inFlight.RemoveAll(entry => string.Equals(entry.JobId, (string)args![0]!, StringComparison.Ordinal));
                    return Task.CompletedTask;

                case nameof(IAiJobQueueGrain.RetryAsync):
                    RetryCalls++;
                    var retriedId = (string)args![0]!;
                    _inFlight.RemoveAll(entry => string.Equals(entry.JobId, retriedId, StringComparison.Ordinal));
                    _pending.Add(retriedId);
                    return Task.CompletedTask;

                case nameof(IAiJobQueueGrain.GetLengthAsync):
                    return Task.FromResult(_pending.Count + _inFlight.Count);

                default:
                    throw new NotSupportedException(targetMethod?.Name);
            }
        }
    }

    public class FakeJobProxy : DispatchProxy
    {
        public string Status { get; private set; } = JobStatuses.Queued;

        public int Attempts { get; private set; }

        public int FailCalls { get; private set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            switch (targetMethod?.Name)
            {
                case nameof(IJobGrain.TryClaimAsync):
                    if (string.Equals(Status, JobStatuses.Succeeded, StringComparison.Ordinal))
                    {
                        return Task.FromResult(JobClaimResult.Busy);
                    }

                    Status = JobStatuses.InProgress;
                    Attempts++;
                    return Task.FromResult(JobClaimResult.Claimed);

                case nameof(IJobGrain.CompleteAsync):
                    Status = JobStatuses.Succeeded;
                    return Task.FromResult(Dto());

                case nameof(IJobGrain.FailAsync):
                    FailCalls++;
                    Status = JobStatuses.Failed;
                    return Task.FromResult(Dto());

                case nameof(IJobGrain.GetAsync):
                    return Task.FromResult(Dto());

                default:
                    throw new NotSupportedException(targetMethod?.Name);
            }
        }

        private JobDto Dto() =>
            new("job-1", "translation", "{\"text\":\"hello\",\"targetLocale\":\"ru\"}", Status, null, null, Attempts, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
    }

    public class RoutingClientProxy : DispatchProxy
    {
        public IAiJobQueueGrain Queue { get; set; } = null!;

        public IJobGrain Job { get; set; } = null!;

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod?.Name == "GetGrain")
            {
                return (args?[0] as string) == "ai-jobs" ? Queue : Job;
            }

            throw new NotSupportedException(targetMethod?.Name);
        }
    }

    public class ThrowingClientProxy : DispatchProxy
    {
        public Exception Exception { get; set; } = new OrleansException("No gateways available");

        public int Calls { get; private set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            Calls++;
            throw Exception;
        }
    }
}
