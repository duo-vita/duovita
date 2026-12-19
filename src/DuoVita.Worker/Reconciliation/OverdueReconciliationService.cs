using DuoVita.Application;
using DuoVita.GrainInterfaces;
using Microsoft.Extensions.Options;
using Orleans;

namespace DuoVita.Worker.Reconciliation;

/// <summary>
/// Overdue reconciliation. Finds proposals older than the configured TTL and asks the owning world
/// grain to expire them. The grain remains the single durable writer; this service never touches
/// world rows directly.
/// </summary>
public sealed class OverdueReconciliationService(
    IServiceScopeFactory serviceScopeFactory,
    IClusterClient clusterClient,
    IOptions<WorldOptions> worldOptions,
    ILogger<OverdueReconciliationService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        try
        {
            while (!stoppingToken.IsCancellationRequested
                   && await timer.WaitForNextTickAsync(stoppingToken))
            {
                await ReconcileAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Graceful shutdown.
        }
    }

    public async Task ReconcileAsync(CancellationToken cancellationToken)
    {
        await using var scope = serviceScopeFactory.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IReconciliationStore>();
        IReadOnlyList<OverdueProposal> overdue;
        try
        {
            overdue = await store.FindOverdueProposalsAsync(worldOptions.Value.ProposalTtl, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Transient infrastructure failure (for example the database restarting): keep the host
            // alive and retry on the next tick.
            logger.LogWarning(exception, "Overdue proposal lookup failed; will retry on the next tick");
            return;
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
                    "Could not expire proposal {PurchaseId} in world {WorldId}",
                    proposal.PurchaseId,
                    proposal.WorldId);
            }
        }
    }
}
