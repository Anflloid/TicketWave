using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using TicketWave.Application.Events;

namespace TicketWave.Infrastructure;

/// <summary>
/// Сховище оброблених подій у пам'яті. У справжній системі це таблиця з унікальним ключем
/// (consumer, event_id) у тій самій транзакції, що й зміна стану.
/// </summary>
public sealed class InMemoryProcessedEventStore(ILogger<InMemoryProcessedEventStore> logger) : IProcessedEventStore
{
    private readonly HashSet<(string Consumer, Guid EventId)> _processed = new();
    private readonly ConcurrentDictionary<(string, Guid), SemaphoreSlim> _locks = new();
    private readonly object _sync = new();

    public async Task<bool> TryProcessOnceAsync(string consumer, Guid eventId, Func<Task> process,
        CancellationToken ct = default)
    {
        var key = (consumer, eventId);

        // одна й та сама подія для одного споживача обробляється строго по черзі
        var gate = _locks.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            bool alreadyDone;
            lock (_sync)
                alreadyDone = _processed.Contains(key);

            if (alreadyDone)
            {
                logger.LogWarning("{Consumer}: event {EventId} was already processed, duplicate skipped",
                    consumer, eventId);
                return false;
            }

            // спочатку змінюється стан, і тільки після успіху запам'ятовується EventId.
            // Якщо process впаде, EventId не запишеться і подію можна буде обробити повторно.
            await process();

            lock (_sync)
                _processed.Add(key);

            return true;
        }
        finally
        {
            gate.Release();
        }
    }
}
