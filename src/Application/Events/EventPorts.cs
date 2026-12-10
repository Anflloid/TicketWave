using TicketWave.Events;

namespace TicketWave.Application.Events;

/// <summary>
/// Порт видавця. Сценарій віддає сюди подію і не знає, яка шина під ним і хто її отримає.
/// </summary>
public interface IEventPublisher
{
    Task PublishAsync<TEvent>(TEvent @event, CancellationToken ct = default) where TEvent : IntegrationEvent;
}

/// <summary>Споживач однієї події.</summary>
public interface IEventHandler<in TEvent> where TEvent : IntegrationEvent
{
    Task HandleAsync(TEvent @event, CancellationToken ct);
}

/// <summary>
/// Порт сховища оброблених подій. Пам'ятає пари (споживач, EventId).
/// </summary>
public interface IProcessedEventStore
{
    /// <summary>
    /// Виконати process тільки якщо цей споживач ще не обробляв цю подію.
    /// EventId позначається обробленим тільки після успішного process.
    /// Повертає false, якщо подія вже була оброблена (дублікат).
    /// </summary>
    Task<bool> TryProcessOnceAsync(string consumer, Guid eventId, Func<Task> process, CancellationToken ct = default);
}

/// <summary>Порт статистики продажів для кабінету організатора.</summary>
public interface ISalesStatisticsStore
{
    Task AddReservedSeatsAsync(Guid concertId, int delta, CancellationToken ct = default);

    Task<int> GetReservedSeatsAsync(Guid concertId, CancellationToken ct = default);
}

/// <summary>Порт відправки листів.</summary>
public interface IEmailSender
{
    Task SendAsync(Guid userId, string subject, string body, CancellationToken ct = default);
}

/// <summary>
/// Базовий споживач з перевіркою EventId. Нащадок пише тільки ProcessAsync,
/// а перевірку дублікатів робить сховище оброблених подій.
/// </summary>
public abstract class IdempotentEventHandler<TEvent>(IProcessedEventStore processedEvents) : IEventHandler<TEvent>
    where TEvent : IntegrationEvent
{
    public async Task HandleAsync(TEvent @event, CancellationToken ct)
    {
        await processedEvents.TryProcessOnceAsync(GetType().Name, @event.EventId, () => ProcessAsync(@event, ct), ct);
    }

    protected abstract Task ProcessAsync(TEvent @event, CancellationToken ct);
}
