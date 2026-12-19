using DuoVita.Contracts;

namespace DuoVita.Application;

/// <summary>In-process pub/sub used to decouple the outbox relay from SignalR and other consumers.</summary>
public interface IEventBus
{
    IDisposable Subscribe(Func<SignalRWorldEvent, CancellationToken, Task> handler);

    Task PublishAsync(SignalRWorldEvent worldEvent, CancellationToken cancellationToken);
}

/// <summary>Publishes one world event. Implemented in-process by the API and via Orleans by the worker.</summary>
public interface IWorldEventPublisher
{
    Task PublishAsync(SignalRWorldEvent worldEvent, CancellationToken cancellationToken);
}
