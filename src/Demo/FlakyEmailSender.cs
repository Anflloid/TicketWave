using Microsoft.Extensions.Logging;
using TicketWave.Application.Events;

namespace TicketWave.Demo;

/// <summary>
/// Пошта для демонстрації: якщо FailNext = true, наступна відправка падає.
/// </summary>
public sealed class FlakyEmailSender(ILogger<FlakyEmailSender> logger) : IEmailSender
{
    private int _sent;

    public bool FailNext { get; set; }

    public int Sent => _sent;

    public Task SendAsync(Guid userId, string subject, string body, CancellationToken ct = default)
    {
        if (FailNext)
        {
            FailNext = false;
            throw new InvalidOperationException("SMTP server is unavailable");
        }

        Interlocked.Increment(ref _sent);
        logger.LogInformation("Email to user {UserId}: {Subject}", userId, subject);
        return Task.CompletedTask;
    }
}
