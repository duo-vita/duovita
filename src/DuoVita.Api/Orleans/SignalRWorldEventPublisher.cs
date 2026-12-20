using DuoVita.Api.Hubs;
using DuoVita.Application;
using Microsoft.AspNetCore.SignalR;

namespace DuoVita.Api.Orleans;

/// <summary>
/// Subscribes to the in-process event bus and pushes every world event to the SignalR group
/// world:{worldId}. The worker reaches this path through the Orleans notification grain.
/// </summary>
public sealed class SignalRWorldEventPublisher(
    IEventBus eventBus,
    IHubContext<WorldsHub> hubContext,
    ILogger<SignalRWorldEventPublisher> logger) : IHostedService
{
    private IDisposable? _subscription;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _subscription = eventBus.Subscribe(async (worldEvent, token) =>
        {
            logger.LogInformation(
                "Publishing {EventType} for world {WorldId} version {Version}",
                worldEvent.Type,
                worldEvent.WorldId,
                worldEvent.Version);
            await hubContext.Clients
                .Group($"world:{worldEvent.WorldId}")
                .SendAsync(worldEvent.Type, worldEvent, token);
        });

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _subscription?.Dispose();
        _subscription = null;
        return Task.CompletedTask;
    }
}
