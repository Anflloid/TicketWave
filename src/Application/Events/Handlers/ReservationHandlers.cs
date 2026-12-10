using TicketWave.Domain;
using TicketWave.Events;

namespace TicketWave.Application.Events.Handlers;

// ---------- споживачі SeatsReservedEvent ----------

/// <summary>Рахує заброньовані місця для статистики організатора.</summary>
public sealed class SalesStatisticsHandler(IProcessedEventStore processed, ISalesStatisticsStore statistics)
    : IdempotentEventHandler<SeatsReservedEvent>(processed)
{
    protected override Task ProcessAsync(SeatsReservedEvent e, CancellationToken ct) =>
        statistics.AddReservedSeatsAsync(e.ConcertId, e.SeatIds.Count, ct);
}

/// <summary>Надсилає покупцю лист з підтвердженням бронювання.</summary>
public sealed class ReservationEmailHandler(IProcessedEventStore processed, IEmailSender email)
    : IdempotentEventHandler<SeatsReservedEvent>(processed)
{
    protected override Task ProcessAsync(SeatsReservedEvent e, CancellationToken ct) =>
        email.SendAsync(e.UserId, "Бронювання створено",
            $"Заброньовано місць: {e.SeatIds.Count}, сума {e.Total} грн, оплатіть до {e.ReservedUntil:HH:mm}.", ct);
}

/// <summary>Оновлює схему залу в інших покупців (SignalR, тут - лог).</summary>
public sealed class SeatMapReservedHandler(IProcessedEventStore processed, ISeatNotifier notifier)
    : IdempotentEventHandler<SeatsReservedEvent>(processed)
{
    protected override Task ProcessAsync(SeatsReservedEvent e, CancellationToken ct) =>
        notifier.SeatsChangedAsync(e.ConcertId, e.SeatIds, SeatStatus.Reserved, ct);
}

// ---------- споживачі ReservationCancelledEvent ----------

/// <summary>Повертає місця в статистиці після скасування.</summary>
public sealed class SalesStatisticsCancelledHandler(IProcessedEventStore processed, ISalesStatisticsStore statistics)
    : IdempotentEventHandler<ReservationCancelledEvent>(processed)
{
    protected override Task ProcessAsync(ReservationCancelledEvent e, CancellationToken ct) =>
        statistics.AddReservedSeatsAsync(e.ConcertId, -e.SeatIds.Count, ct);
}

/// <summary>Показує на схемі залу, що місця знову вільні.</summary>
public sealed class SeatMapCancelledHandler(IProcessedEventStore processed, ISeatNotifier notifier)
    : IdempotentEventHandler<ReservationCancelledEvent>(processed)
{
    protected override Task ProcessAsync(ReservationCancelledEvent e, CancellationToken ct) =>
        notifier.SeatsChangedAsync(e.ConcertId, e.SeatIds, SeatStatus.Free, ct);
}
