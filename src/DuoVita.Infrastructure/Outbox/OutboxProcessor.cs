using System.Text.Json;
using DuoVita.Application;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DuoVita.Infrastructure.Outbox;

/// <summary>
/// Relays unpublished outbox rows to SignalR through the in-process event bus. Rows are claimed
/// with SKIP LOCKED; publishing is at-least-once, and consumers are idempotent by world version.
/// </summary>
public sealed class OutboxProcessor(
    IServiceScopeFactory serviceScopeFactory,
    IWorldEventPublisher publisher,
    IOptionsMonitor<OutboxOptions> options,
    ILogger<OutboxProcessor> logger) : BackgroundService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.CurrentValue.Enabled)
        {
            return;
        }

        var interval = TimeSpan.FromMilliseconds(Math.Max(100, options.CurrentValue.PollingIntervalMs));
        using var timer = new PeriodicTimer(interval);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await ProcessBatchAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Graceful shutdown.
        }
    }

    private async Task ProcessBatchAsync(CancellationToken cancellationToken)
    {
        await using var scope = serviceScopeFactory.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IOutboxStore>();
        var ingest = scope.ServiceProvider.GetRequiredService<IProductEventIngest>();
        var current = options.CurrentValue;

        IReadOnlyList<OutboxEventRecord> events;
        try
        {
// The lease doubles as the retry back-off: a failed event is not redelivered before it passes.
            var lease = TimeSpan.FromSeconds(Math.Max(1, current.RetryBackoffSeconds));
            events = await store.ClaimAsync(current.BatchSize, current.MaxAttempts, lease, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Outbox claim failed; will retry on the next tick");
            return;
        }

        foreach (var outboxEvent in events)
        {
            try
            {
                var payload = JsonSerializer.Deserialize<Contracts.SignalRWorldEvent>(outboxEvent.PayloadJson, JsonOptions);
                if (payload is null)
                {
                    await store.MarkFailedAsync(outboxEvent.EventId, "Outbox payload was not a SignalRWorldEvent.", cancellationToken);
                    continue;
                }

                // #54: the same outbox row feeds the product event vocabulary. Idempotent per event id,
                // so relay replays never double-count; unmapped types are never emitted (FR-303/305).
                await ingest.IngestAsync(outboxEvent, cancellationToken);

                await publisher.PublishAsync(payload, cancellationToken);
                await store.MarkPublishedAsync(outboxEvent.EventId, cancellationToken);
                logger.LogInformation(
                    "Published outbox event {EventType} for world {WorldId} version {Version}",
                    outboxEvent.Type,
                    payload.WorldId,
                    payload.Version);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Outbox publish failed for event {EventId}", outboxEvent.EventId);
                await store.MarkFailedAsync(outboxEvent.EventId, ex.Message, cancellationToken);
            }
        }
    }

    /// <summary>Processes one batch on demand; used by integration tests to avoid timer races.</summary>
    public Task RunOnceAsync(CancellationToken cancellationToken) => ProcessBatchAsync(cancellationToken);
}
