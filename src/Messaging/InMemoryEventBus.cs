using System.Collections.Concurrent;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using TicketWave.Application.Events;
using TicketWave.Events;

namespace TicketWave.Messaging;

/// <summary>Шина подій: публікація і підписка.</summary>
public interface IEventBus : IEventPublisher
{
    /// <summary>Підписати споживача THandler на подію TEvent.</summary>
    void Subscribe<TEvent, THandler>()
        where TEvent : IntegrationEvent
        where THandler : class, IEventHandler<TEvent>;
}

/// <summary>
/// In-memory шина на System.Threading.Channels (топологія Broker).
/// Publish тільки кладе подію в канал і одразу повертається,
/// обробники запускає EventDispatcher у фоні, тобто не в стеку виклику сценарію.
/// </summary>
public sealed class InMemoryEventBus(ILogger<InMemoryEventBus> logger) : IEventBus
{
    private readonly Channel<IntegrationEvent> _channel = Channel.CreateUnbounded<IntegrationEvent>();
    private readonly ConcurrentDictionary<Type, List<Type>> _subscriptions = new();
    private readonly ConcurrentQueue<IntegrationEvent> _journal = new();

    internal ChannelReader<IntegrationEvent> Reader => _channel.Reader;

    /// <summary>Журнал усіх опублікованих подій (для демо і повторної доставки).</summary>
    public IReadOnlyCollection<IntegrationEvent> Journal => _journal.ToArray();

    public void Subscribe<TEvent, THandler>()
        where TEvent : IntegrationEvent
        where THandler : class, IEventHandler<TEvent>
    {
        var handlers = _subscriptions.GetOrAdd(typeof(TEvent), _ => new List<Type>());
        lock (handlers)
            handlers.Add(typeof(THandler));
        logger.LogInformation("Subscribed {Handler} to {Event}", typeof(THandler).Name, typeof(TEvent).Name);
    }

    public async Task PublishAsync<TEvent>(TEvent @event, CancellationToken ct = default)
        where TEvent : IntegrationEvent
    {
        logger.LogInformation("Published {Event} {EventId} [thread {Thread}]",
            typeof(TEvent).Name, @event.EventId, Environment.CurrentManagedThreadId);
        _journal.Enqueue(@event);
        await _channel.Writer.WriteAsync(@event, ct);
    }

    internal IReadOnlyList<Type> HandlersFor(Type eventType)
    {
        if (!_subscriptions.TryGetValue(eventType, out var handlers))
            return [];
        lock (handlers)
            return handlers.ToList();
    }
}
