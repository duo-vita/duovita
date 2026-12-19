using Microsoft.Extensions.Diagnostics.HealthChecks;
using Orleans;
using Orleans.Runtime;

namespace DuoVita.Infrastructure.Orleans;

/// <summary>Readiness probe that verifies the local silo is a live cluster member.</summary>
public sealed class OrleansSiloHealthCheck(IGrainFactory grainFactory) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var managementGrain = grainFactory.GetGrain<IManagementGrain>(0);
            var hosts = await managementGrain.GetHosts(onlyActive: true, cancellationToken);
            return hosts.Count == 0
                ? HealthCheckResult.Degraded("Orleans silo has no active hosts.")
                : HealthCheckResult.Healthy();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return HealthCheckResult.Degraded("Orleans silo is unavailable.", exception);
        }
    }
}