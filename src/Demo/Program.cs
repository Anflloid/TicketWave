using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TicketWave.Application;
using TicketWave.Application.Events;
using TicketWave.Application.Events.Handlers;
using TicketWave.Application.Reservations;
using TicketWave.Demo;
using TicketWave.Domain;
using TicketWave.Events;
using TicketWave.Infrastructure;
using TicketWave.Messaging;

// Окремий виконуваний файл - окремий композиційний корінь з тими самими реєстраціями, що у WebAPI.
// Відрізняється тільки поштою: FlakyEmailSender уміє один раз «впасти» для демонстрації.
var builder = Host.CreateApplicationBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddSimpleConsole(o =>
{
    o.SingleLine = true;
    o.TimestampFormat = "HH:mm:ss.fff ";
});
builder.Logging.AddFilter("Microsoft", LogLevel.Warning);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<InMemoryTicketStore>();
builder.Services.AddScoped<IEventSeatRepository, InMemoryEventSeatRepository>();
builder.Services.AddScoped<IReservationRepository, InMemoryReservationRepository>();
builder.Services.AddTransient<ISeatNotifier, ConsoleSeatNotifier>();
builder.Services.AddScoped<CreateReservationUseCase>();
builder.Services.AddScoped<CancelReservationUseCase>();

builder.Services.AddSingleton<InMemoryEventBus>();
builder.Services.AddSingleton<IEventBus>(sp => sp.GetRequiredService<InMemoryEventBus>());
builder.Services.AddSingleton<IEventPublisher>(sp => sp.GetRequiredService<InMemoryEventBus>());
builder.Services.AddHostedService<EventDispatcher>();
builder.Services.AddSingleton<IProcessedEventStore, InMemoryProcessedEventStore>();
builder.Services.AddSingleton<ISalesStatisticsStore, InMemorySalesStatistics>();
builder.Services.AddSingleton<FlakyEmailSender>();
builder.Services.AddSingleton<IEmailSender>(sp => sp.GetRequiredService<FlakyEmailSender>());

using var host = builder.Build();

var bus = host.Services.GetRequiredService<IEventBus>();
bus.Subscribe<SeatsReservedEvent, SalesStatisticsHandler>();
bus.Subscribe<SeatsReservedEvent, ReservationEmailHandler>();
bus.Subscribe<SeatsReservedEvent, SeatMapReservedHandler>();
bus.Subscribe<ReservationCancelledEvent, SalesStatisticsCancelledHandler>();
bus.Subscribe<ReservationCancelledEvent, SeatMapCancelledHandler>();

await host.StartAsync();

var log = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Demo");
var statistics = host.Services.GetRequiredService<ISalesStatisticsStore>();
var flakyEmail = host.Services.GetRequiredService<FlakyEmailSender>();
var concert = InMemoryTicketStore.DemoEventId;
var userA = Guid.Parse("a1b2c3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d");
var userB = Guid.Parse("b2c3d4e5-f6a7-4b8c-9d0e-1f2a3b4c5d6e");
Guid[] seatsA = [Guid.Parse("3f8a2c1d-6e4b-4a9f-b2d7-1c5e8f0a9b22"), Guid.Parse("7a1b9e3c-2d4f-4b8a-9c6e-0f1d2e3a4b55")];
Guid[] seatsB = [Guid.Parse("c2d9f4a1-8b3e-4f6c-9a7d-5e1b2c3d4e66")];

// ---------- 1. сценарій публікує подію ----------
log.LogInformation("===== STEP 1: user A reserves 2 seats =====");
var resultA = await RunAsync<CreateReservationUseCase, CreateReservationResult>(host,
    uc => uc.ExecuteAsync(new CreateReservationCommand(userA, concert, seatsA, false)));
log.LogInformation("Use case returned: reservation {Id}, total {Total} [thread {Thread}]",
    resultA.ReservationId, resultA.Total, Environment.CurrentManagedThreadId);
await Task.Delay(500);
log.LogInformation("Reserved seats in statistics: {Count}", await statistics.GetReservedSeatsAsync(concert));

// ---------- 2. повторна доставка тієї самої події ----------
log.LogInformation("===== STEP 2: the same SeatsReservedEvent is delivered again =====");
var sameEvent = ((InMemoryEventBus)bus).Journal.OfType<SeatsReservedEvent>().Last();
await bus.PublishAsync(sameEvent);
await Task.Delay(500);
log.LogInformation("Reserved seats in statistics: {Count} (not changed), emails sent: {Emails}",
    await statistics.GetReservedSeatsAsync(concert), flakyEmail.Sent);

// ---------- 3. один споживач падає ----------
log.LogInformation("===== STEP 3: email server is down, user B reserves 1 seat =====");
flakyEmail.FailNext = true;
var resultB = await RunAsync<CreateReservationUseCase, CreateReservationResult>(host,
    uc => uc.ExecuteAsync(new CreateReservationCommand(userB, concert, seatsB, false)));
log.LogInformation("Use case returned: reservation {Id} (publisher is not affected)", resultB.ReservationId);
await Task.Delay(500);
log.LogInformation("Reserved seats in statistics: {Count}, emails sent: {Emails}",
    await statistics.GetReservedSeatsAsync(concert), flakyEmail.Sent);

// ---------- 4. друга подія ----------
log.LogInformation("===== STEP 4: user A cancels the reservation =====");
await RunAsync<CancelReservationUseCase, bool>(host, async uc =>
{
    await uc.ExecuteAsync(resultA.ReservationId, userA);
    return true;
});
await Task.Delay(500);
log.LogInformation("Reserved seats in statistics: {Count}", await statistics.GetReservedSeatsAsync(concert));

log.LogInformation("===== DONE =====");
await host.StopAsync();

// кожен виклик сценарію - у своєму scope, як HTTP-запит
static async Task<TResult> RunAsync<TUseCase, TResult>(IHost host, Func<TUseCase, Task<TResult>> action)
    where TUseCase : notnull
{
    await using var scope = host.Services.CreateAsyncScope();
    return await action(scope.ServiceProvider.GetRequiredService<TUseCase>());
}
