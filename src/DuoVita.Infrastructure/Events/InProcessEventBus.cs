using System.Collections.Concurrent;
using DuoVita.Application;
using DuoVita.Contracts;

namespace DuoVita.Infrastructure.Events;

/// <summary>Thread-safe in-process event bus. Handlers run sequentially; failures propagate to the publisher.</summary>
public sealed class InProcessEventBus : IEventBus
{
    private readonly ConcurrentDictionary<Guid, Func<SignalRWorldEvent, CancellationToken, Task>> _handlers = new();

    public IDisposable Subscribe(Func<SignalRWorldEvent, CancellationToken, Task> handler)
    {
        var id = Guid.NewGuid();
        _handlers[id] = handler;
        return new Subscription(() => _handlers.TryRemove(id, out _));
    }

    public async Task PublishAsync(SignalRWorldEvent worldEvent, CancellationToken cancellationToken)
    {
        foreach (var handler in _handlers.Values)
        {
            await handler(worldEvent, cancellationToken);
        }
    }

    private sealed class Subscription(Action dispose) : IDisposable
    {
        private Action? _dispose = dispose;

        public void Dispose()
        {
            Interlocked.Exchange(ref _dispose, null)?.Invoke();
        }
    }
}

/// <summary>Default in-process publisher used by the API outbox relay.</summary>
public sealed class EventBusWorldEventPublisher(IEventBus eventBus) : IWorldEventPublisher
{
    public Task PublishAsync(SignalRWorldEvent worldEvent, CancellationToken cancellationToken) =>
        eventBus.PublishAsync(worldEvent, cancellationToken);
}
