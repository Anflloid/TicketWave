using TicketWave.Application.Events;
using TicketWave.Domain;
using TicketWave.Events;

namespace TicketWave.Application.Reservations;

/// <summary>
/// Сценарій «Скасувати бронювання» (DELETE /reservations/{id} з контракту ЛР3).
/// </summary>
public sealed class CancelReservationUseCase(
    IReservationRepository reservations,
    IEventPublisher events,
    TimeProvider clock)
{
    public async Task ExecuteAsync(Guid reservationId, Guid userId, CancellationToken ct = default)
    {
        var reservation = await reservations.GetByIdAsync(reservationId, ct);
        if (reservation is null || reservation.UserId != userId)
            throw new NotFoundException("Бронювання не знайдено.");

        reservation.Cancel();   // правило «скасувати можна тільки активне» перевіряє домен
        await reservations.SaveAsync(reservation, ct);

        await events.PublishAsync(new ReservationCancelledEvent(reservation.Id, reservation.EventId,
            reservation.UserId, reservation.Seats.Select(s => s.Id).ToArray()) { OccurredAt = clock.GetUtcNow() }, ct);
    }
}
