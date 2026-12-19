using DuoVita.Application;
using DuoVita.GrainInterfaces;
using Microsoft.Extensions.Options;
using Orleans;

namespace DuoVita.Worker.Reconciliation;

/// <summary>
/// Overdue reconciliation. Finds proposals older than the configured TTL and asks the owning world
/// grain to expire them. The grain remains the single durable writer; this service never touches
/// world rows directly. Work is bounded per tick and the loop backs off after failed ticks so a
/// struggling dependency is not hammered every interval.
/// </summary>
public sealed class OverdueReconciliationService(
    IServiceScopeFactory serviceScopeFactory,
    IClusterClient clusterClient,
    IOptions<WorldOptions> worldOptions,
    ILogger<OverdueReconciliationService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

    private int BatchSize => Math.Max(1, worldOptions.Value.ReconciliationBatchSize);

    private TimeSpan MaxBackoff => TimeSpan.FromSeconds(Math.Max(0, worldOptions.Value.ReconciliationMaxBackoffSeconds));

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        var consecutiveFailures = 0;
        try
        {
            while (!stoppingToken.IsCancellationRequested
                   && await timer.WaitForNextTickAsync(stoppingToken))
            {
                if (consecutiveFailures > 0 && MaxBackoff > TimeSpan.Zero)
                {
                    var backoff = ComputeBackoff(consecutiveFailures, Interval, MaxBackoff);
                    if (backoff > Interval)
                    {
                        logger.LogInformation("Reconciliation backing off for {Backoff} after {Failures} failed ticks", backoff, consecutiveFailures);
                        try
                        {
                            await Task.Delay(backoff - Interval, stoppingToken);
                        }
                        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                        {
                            return;
                        }
                    }
                }

                var succeeded = await ReconcileAsync(stoppingToken);
                consecutiveFailures = succeeded ? 0 : consecutiveFailures + 1;
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Graceful shutdown.
        }
    }

    /// <summary>
    /// Delay before the next tick after <paramref name="consecutiveFailures"/> failed lookups: doubling
    /// from the regular interval, capped at <paramref name="maxBackoff"/> (no back-off when it is zero).
    /// </summary>
    public static TimeSpan ComputeBackoff(int consecutiveFailures, TimeSpan interval, TimeSpan maxBackoff)
    {
        if (consecutiveFailures <= 0 || maxBackoff <= TimeSpan.Zero)
        {
            return TimeSpan.Zero;
        }

        var multiplier = 1L << Math.Min(consecutiveFailures, 6);
        return TimeSpan.FromTicks(Math.Min(maxBackoff.Ticks, interval.Ticks * multiplier));
    }

    /// <summary>Processes one bounded batch; returns false when the lookup itself failed (triggers back-off).</summary>
    public async Task<bool> ReconcileAsync(CancellationToken cancellationToken)
    {
        await using var scope = serviceScopeFactory.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IReconciliationStore>();
        IReadOnlyList<OverdueProposal> overdue;
        try
        {
            overdue = await store.FindOverdueProposalsAsync(worldOptions.Value.ProposalTtl, BatchSize, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Transient infrastructure failure (for example the database restarting): keep the host
            // alive and retry on the next tick with back-off.
            logger.LogWarning(exception, "Overdue proposal lookup failed; will retry on the next tick");
            return false;
        }

        foreach (var proposal in overdue)
        {
            try
            {
                var grain = clusterClient.GetGrain<IWorldGrain>(proposal.WorldId);
                var response = await grain.ExpireAsync(
                    new ExpirePurchaseCommand(proposal.PurchaseId),
                    cancellationToken);
                logger.LogInformation(
                    "Expired proposal {PurchaseId} in world {WorldId}: {Succeeded}",
                    proposal.PurchaseId,
                    proposal.WorldId,
                    response.Succeeded);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning(
                    exception,
                    "Expiring proposal {PurchaseId} in world {WorldId} failed; it stays pending for the next tick",
                    proposal.PurchaseId,
                    proposal.WorldId);
            }
        }

        return true;
    }
}
