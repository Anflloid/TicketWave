namespace TicketWave.Events;

/// <summary>
/// Базовий клас події: факт, який уже стався. Незмінний (record з init).
/// </summary>
public abstract record IntegrationEvent
{
    /// <summary>Унікальний id події, за ним споживачі відкидають дублікати.</summary>
    public Guid EventId { get; init; } = Guid.NewGuid();

    /// <summary>Коли подія сталася (UTC).</summary>
    public DateTimeOffset OccurredAt { get; init; } = DateTimeOffset.UtcNow;
}
