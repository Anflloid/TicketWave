using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using TicketWave.Application.Events;

namespace TicketWave.Infrastructure;

/// <summary>Статистика продажів у пам'яті (кабінет організатора).</summary>
public sealed class InMemorySalesStatistics(ILogger<InMemorySalesStatistics> logger) : ISalesStatisticsStore
{
    private readonly ConcurrentDictionary<Guid, int> _reserved = new();

    public Task AddReservedSeatsAsync(Guid concertId, int delta, CancellationToken ct = default)
    {
        var total = _reserved.AddOrUpdate(concertId, delta, (_, current) => current + delta);
        logger.LogInformation("Statistics: concert {ConcertId} reserved seats {Delta:+#;-#;0} -> {Total}",
            concertId, delta, total);
        return Task.CompletedTask;
    }

    public Task<int> GetReservedSeatsAsync(Guid concertId, CancellationToken ct = default) =>
        Task.FromResult(_reserved.GetValueOrDefault(concertId));
}

/// <summary>Відправка листів. Справжній SendGrid підключу пізніше, поки лист пишеться в лог.</summary>
public sealed class LoggingEmailSender(ILogger<LoggingEmailSender> logger) : IEmailSender
{
    public Task SendAsync(Guid userId, string subject, string body, CancellationToken ct = default)
    {
        logger.LogInformation("Email to user {UserId}: {Subject}. {Body}", userId, subject, body);
        return Task.CompletedTask;
    }
}
