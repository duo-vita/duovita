using System.Text.Json;
using DuoVita.Application;
using DuoVita.Domain;
using DuoVita.GrainInterfaces;
using Microsoft.Extensions.Options;
using Orleans;
using Orleans.Runtime;

namespace DuoVita.Worker.Ai;

/// <summary>
/// Drains the persisted AI job queue. Job state lives in the Orleans storage provider, so a worker
/// restart resumes queued and in-flight jobs without losing the record. The provider is always the
/// deterministic mock in this slice; no external AI call is made.
/// </summary>
public sealed class AiJobWorker(
    IClusterClient clusterClient,
    ITranslationService translationService,
    IScenarioSchemaValidator scenarioValidator,
    IOptions<AiOptions> aiOptions,
    ILogger<AiJobWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);
    private const string QueueKey = "ai-jobs";

    private TimeSpan Lease => TimeSpan.FromSeconds(Math.Max(1, aiOptions.Value.JobLeaseSeconds));

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        try
        {
            while (!stoppingToken.IsCancellationRequested
                   && await timer.WaitForNextTickAsync(stoppingToken))
            {
                await ProcessOneSafelyAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Graceful shutdown.
        }
    }

    /// <summary>
    /// Processes one job. Transient cluster outages (for example the API silo restarting while the
    /// queue grain is unavailable) are logged and retried on the next tick: the queue is durable, so
    /// stopping the host would only add a restart. Program errors still propagate.
    /// </summary>
    public async Task<bool> ProcessOneSafelyAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await ProcessOneAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is OrleansException or TimeoutException)
        {
            logger.LogWarning(exception, "AI job queue is unavailable; retrying on the next tick");
            return false;
        }
    }

    public async Task<bool> ProcessOneAsync(CancellationToken cancellationToken)
    {
        var queue = clusterClient.GetGrain<IAiJobQueueGrain>(QueueKey);
        var jobId = await queue.TryDequeueAsync(Lease);
        if (string.IsNullOrWhiteSpace(jobId))
        {
            return false;
        }

        var jobGrain = clusterClient.GetGrain<IJobGrain>(jobId);
        var claim = await jobGrain.TryClaimAsync();
        if (claim == JobClaimResult.Busy)
        {
            // Another worker owns the job; the queue redelivers it if that worker never acknowledges.
            // A job that is already terminal was finished but its acknowledgement was lost (for example
            // a crash between completion and the ack): acknowledge it now so it is not redelivered forever.
            if (IsTerminal((await jobGrain.GetAsync()).Status))
            {
                await queue.CompleteAsync(jobId);
            }

            return true;
        }

        if (claim == JobClaimResult.Exhausted)
        {
            await queue.CompleteAsync(jobId);
            logger.LogWarning("AI job {JobId} exhausted its attempts and is terminally failed", jobId);
            return true;
        }

        var job = await jobGrain.GetAsync();
        try
        {
            var result = await ExecuteAsync(job, cancellationToken);
            await jobGrain.CompleteAsync(JsonSerializer.Serialize(result, JsonOptions));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "AI job {JobId} of kind {Kind} failed", jobId, job.Kind);

            // Never overwrite a job that is already Succeeded (for example when the completion call
            // threw after the state was written): acknowledge the queue instead of executing it again.
            if (string.Equals((await jobGrain.GetAsync()).Status, JobStatuses.Succeeded, StringComparison.Ordinal))
            {
                await queue.CompleteAsync(jobId);
                return true;
            }

            var failed = await jobGrain.FailAsync(exception.Message);
            if (string.Equals(failed.Status, JobStatuses.Failed, StringComparison.Ordinal))
            {
                await queue.CompleteAsync(jobId);
            }
            else
            {
                // Attempts remain: make the job pending again instead of waiting for the lease.
                await queue.RetryAsync(jobId);
            }

            return true;
        }

        // Acknowledge only after the job is durably Succeeded and outside the execution try: a transient
        // queue failure here must not requeue or fail the finished job. The unacknowledged id is
        // redelivered after the lease and then acknowledged through the terminal-job branch above.
        await queue.CompleteAsync(jobId);
        logger.LogInformation("AI job {JobId} of kind {Kind} succeeded", jobId, job.Kind);
        return true;
    }

    private static bool IsTerminal(string? status) =>
        string.Equals(status, JobStatuses.Succeeded, StringComparison.Ordinal)
        || string.Equals(status, JobStatuses.Failed, StringComparison.Ordinal);

    private async Task<object> ExecuteAsync(JobDto job, CancellationToken cancellationToken)
    {
        using var document = JsonDocument.Parse(job.InputJson);
        var root = document.RootElement;

        switch (job.Kind)
        {
            case "translation":
            {
                var text = root.GetProperty("text").GetString() ?? string.Empty;
                var targetLocale = root.GetProperty("targetLocale").GetString() ?? string.Empty;
                var result = await translationService.TranslateAsync(text, targetLocale, cancellationToken);
                return new
                {
                    kind = job.Kind,
                    result.OriginalText,
                    result.TranslatedText,
                    result.TargetLocale,
                    result.ModelId,
                };
            }

            case "scenario":
            {
                var scenarioJson = root.GetProperty("json").GetString() ?? string.Empty;
                var validation = await scenarioValidator.ValidateAsync(scenarioJson, cancellationToken);
                return new
                {
                    kind = job.Kind,
                    validation.IsValid,
                    validation.Errors,
                };
            }

            default:
                throw new Domain.DomainException(
                    Domain.DomainErrorCode.Validation,
                    $"Unknown AI job kind '{job.Kind}'.");
        }
    }

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
}
