using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TicketWave.Application.Events;
using TicketWave.Events;

namespace TicketWave.Messaging;

/// <summary>
/// Фоновий диспетчер: читає події з каналу і запускає кожного споживача окремою задачею.
/// Падіння одного споживача ловиться тут і не зачіпає інших споживачів і видавця.
/// </summary>
public sealed class EventDispatcher(
    InMemoryEventBus bus,
    IServiceScopeFactory scopes,
    ILogger<EventDispatcher> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var @event in bus.Reader.ReadAllAsync(stoppingToken))
        {
            foreach (var handlerType in bus.HandlersFor(@event.GetType()))
                _ = Task.Run(() => DispatchAsync(@event, handlerType, stoppingToken), stoppingToken);
        }
    }

    private async Task DispatchAsync(IntegrationEvent @event, Type handlerType, CancellationToken ct)
    {
        try
        {
            // окремий scope на кожну доставку, як окремий HTTP-запит
            await using var scope = scopes.CreateAsyncScope();
            var handler = ActivatorUtilities.CreateInstance(scope.ServiceProvider, handlerType);
            var handle = typeof(IEventHandler<>).MakeGenericType(@event.GetType()).GetMethod("HandleAsync")!;

            logger.LogInformation("{Handler} <- {Event} {EventId} [thread {Thread}]",
                handlerType.Name, @event.GetType().Name, @event.EventId, Environment.CurrentManagedThreadId);

            await (Task)handle.Invoke(handler, [@event, ct])!;
        }
        catch (Exception ex)
        {
            var error = ex is System.Reflection.TargetInvocationException { InnerException: { } inner } ? inner : ex;
            logger.LogError("{Handler} failed on {EventId}: {Error}. Other consumers are not affected",
                handlerType.Name, @event.EventId, error.Message);
        }
    }
}
