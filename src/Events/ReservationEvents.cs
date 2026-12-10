namespace TicketWave.Events;

// ConcertId - це id концерту чи матчу (у домені поле називається EventId).
// Тут воно перейменоване, щоб не плутати з EventId самої події.

/// <summary>Місця заброньовано. Видає CreateReservationUseCase.</summary>
public sealed record SeatsReservedEvent(
    Guid ReservationId,
    Guid ConcertId,
    Guid UserId,
    IReadOnlyList<Guid> SeatIds,
    decimal Total,
    DateTimeOffset ReservedUntil) : IntegrationEvent;

/// <summary>Бронювання скасовано. Видає CancelReservationUseCase.</summary>
public sealed record ReservationCancelledEvent(
    Guid ReservationId,
    Guid ConcertId,
    Guid UserId,
    IReadOnlyList<Guid> SeatIds) : IntegrationEvent;
