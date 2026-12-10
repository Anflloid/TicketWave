using Microsoft.Extensions.Logging;
using TicketWave.Application;
using TicketWave.Domain;

namespace TicketWave.Infrastructure;

/// <summary>
/// Адаптер порту ISeatNotifier. Пізніше тут буде SignalR, зараз - запис у лог.
/// </summary>
public sealed class ConsoleSeatNotifier(ILogger<ConsoleSeatNotifier> logger) : ISeatNotifier
{
    public Task SeatsChangedAsync(Guid eventId, IReadOnlyCollection<Guid> seatIds, SeatStatus newStatus,
        CancellationToken ct = default)
    {
        logger.LogInformation("Seat map: concert {ConcertId}, {Count} seats -> {Status}",
            eventId, seatIds.Count, newStatus);
        return Task.CompletedTask;
    }
}
