using System.Text.Json;
using DuoVita.Application;
using DuoVita.Domain;
using DuoVita.GrainInterfaces;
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
    ILogger<AiJobWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);
    private const string QueueKey = "ai-jobs";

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
        var jobId = await queue.TryDequeueAsync();
        if (string.IsNullOrWhiteSpace(jobId))
        {
            return false;
        }

        var jobGrain = clusterClient.GetGrain<IJobGrain>(jobId);
        if (!await jobGrain.TryClaimAsync())
        {
            return true;
        }

        var job = await jobGrain.GetAsync();
        try
        {
            var result = await ExecuteAsync(job, cancellationToken);
            await jobGrain.CompleteAsync(JsonSerializer.Serialize(result, JsonOptions));
            logger.LogInformation("AI job {JobId} of kind {Kind} succeeded", jobId, job.Kind);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "AI job {JobId} of kind {Kind} failed", jobId, job.Kind);
            await jobGrain.FailAsync(exception.Message);
        }

        return true;
    }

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
