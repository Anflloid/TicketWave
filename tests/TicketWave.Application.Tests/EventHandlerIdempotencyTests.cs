using Moq;
using TicketWave.Application.Events;
using TicketWave.Application.Events.Handlers;
using TicketWave.Events;
using Xunit;

namespace TicketWave.Application.Tests;

public class EventHandlerIdempotencyTests
{
    private static readonly Guid ConcertId = Guid.Parse("9c4e1a7b-2f3d-4e6a-8b1c-7d2e5f9a3c01");

    private readonly SimpleProcessedEventStore _processed = new();
    private readonly Mock<ISalesStatisticsStore> _statistics = new();
    private readonly Mock<IEmailSender> _email = new();

    [Fact]
    public async Task SameEventDeliveredTwice_StatisticsChangedOnce()
    {
        var handler = new SalesStatisticsHandler(_processed, _statistics.Object);
        var e = Reserved(seats: 2);

        await handler.HandleAsync(e, CancellationToken.None);
        await handler.HandleAsync(e, CancellationToken.None);   // повторна доставка

        _statistics.Verify(s => s.AddReservedSeatsAsync(ConcertId, 2, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task TwoConsumers_SameEvent_EachProcessesItOnce()
    {
        var statisticsHandler = new SalesStatisticsHandler(_processed, _statistics.Object);
        var emailHandler = new ReservationEmailHandler(_processed, _email.Object);
        var e = Reserved(seats: 1);

        await statisticsHandler.HandleAsync(e, CancellationToken.None);
        await emailHandler.HandleAsync(e, CancellationToken.None);
        await emailHandler.HandleAsync(e, CancellationToken.None);

        // перевірка дублікатів окрема для кожного споживача
        _statistics.Verify(s => s.AddReservedSeatsAsync(ConcertId, 1, It.IsAny<CancellationToken>()), Times.Once);
        _email.Verify(m => m.SendAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ConsumerFailed_EventIsNotMarkedProcessed_AndCanBeRetried()
    {
        _email.SetupSequence(m => m.SendAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("SMTP server is unavailable"))
            .Returns(Task.CompletedTask);
        var handler = new ReservationEmailHandler(_processed, _email.Object);
        var e = Reserved(seats: 1);

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(e, CancellationToken.None));
        await handler.HandleAsync(e, CancellationToken.None);   // повтор після збою проходить

        _email.Verify(m => m.SendAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    private static SeatsReservedEvent Reserved(int seats) =>
        new(Guid.NewGuid(), ConcertId, Guid.NewGuid(),
            Enumerable.Range(0, seats).Select(_ => Guid.NewGuid()).ToArray(), 1200m * seats,
            DateTimeOffset.UtcNow.AddMinutes(10));

    /// <summary>Просте сховище оброблених подій для тестів, з тим самим правилом, що й справжнє.</summary>
    private sealed class SimpleProcessedEventStore : IProcessedEventStore
    {
        private readonly HashSet<(string, Guid)> _done = new();

        public async Task<bool> TryProcessOnceAsync(string consumer, Guid eventId, Func<Task> process,
            CancellationToken ct = default)
        {
            if (_done.Contains((consumer, eventId)))
                return false;
            await process();
            _done.Add((consumer, eventId));
            return true;
        }
    }
}
