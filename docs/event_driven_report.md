# Звіт про виконання лабораторної роботи №5

## Тема: Подійно-орієнтована взаємодія компонентів (EDA)

**Студент:** Киселевич Андрій Юрійович
**Група:** 3ПР
**Тег у репозиторії:** lr5
**Посилання на репозиторій:** https://github.com/Anflloid/TicketWave

### 1. Каталог подій

Класи подій лежать у `src/Events`. Кожна подія - незмінний `record` з `EventId` (Guid), `OccurredAt` (UTC) і id агрегату `ReservationId`.

| Подія | Видавець | Споживачі | Поля |
|---|---|---|---|
| `SeatsReservedEvent` | `CreateReservationUseCase` | `SalesStatisticsHandler`, `ReservationEmailHandler`, `SeatMapReservedHandler` | EventId, OccurredAt, ReservationId, ConcertId, UserId, SeatIds, Total, ReservedUntil |
| `ReservationCancelledEvent` | `CancelReservationUseCase` | `SalesStatisticsCancelledHandler`, `SeatMapCancelledHandler` | EventId, OccurredAt, ReservationId, ConcertId, UserId, SeatIds |

`ConcertId` - це id концерту. У домені це поле називається `EventId`, у подіях я його перейменував, щоб не плутати з `EventId` самої події.

### 2. Транспорт

Обрав варіант Б - власну in-memory шину на `System.Threading.Channels` у `src/Messaging`. Система - модульний моноліт (ADR-0001), усе працює в одному процесі, тому окремий брокер на цьому етапі зайвий, а запустити демо можна без Docker. Якщо Booking винесу в окремий сервіс, достатньо буде замінити адаптер шини на RabbitMQ, сценарії не зміняться.

Топологія - Broker. Немає центрального оркестратора: видавець кладе подію в шину і не знає, хто її отримає, а кожен споживач сам вирішує, що робити. У коді це видно так:

- `InMemoryEventBus.PublishAsync` тільки записує подію в канал і одразу повертається;
- `EventDispatcher` (фоновий `BackgroundService`) читає канал і запускає кожного споживача окремою задачею, тобто не в стеку виклику сценарію;
- підписки задаються в композиційному корені: `bus.Subscribe<SeatsReservedEvent, SalesStatisticsHandler>()`.

### 3. Видавець і споживачі

Порт `IEventPublisher` лежить в Application. `CreateReservationUseCase` після `SaveAsync` публікує `SeatsReservedEvent`, `CancelReservationUseCase` після скасування публікує `ReservationCancelledEvent`. Сценарії не знають, яка шина під портом. Application не посилається ні на шину, ні на брокер.

| Споживач | Подія | Що змінює |
|---|---|---|
| `SalesStatisticsHandler` | SeatsReserved | +N місць у статистиці організатора |
| `ReservationEmailHandler` | SeatsReserved | надсилає лист покупцю |
| `SeatMapReservedHandler` | SeatsReserved | оновлює схему залу в інших покупців |
| `SalesStatisticsCancelledHandler` | ReservationCancelled | -N місць у статистиці |
| `SeatMapCancelledHandler` | ReservationCancelled | показує місця вільними на схемі |

Кожен споживач запускається окремою задачею, і його помилка ловиться в `EventDispatcher`. Тому падіння одного споживача не зупиняє інших і не відкочує сценарій: у демо (крок 3) лист не відправився, а статистика і схема залу оновились, і сценарій повернув успіх.

Новий споживач додається без зміни видавця: новий клас від `IdempotentEventHandler<T>` і один рядок `Subscribe` у `Program.cs`.

### 4. Ідемпотентність

Оброблені події зберігаються в `InMemoryProcessedEventStore` (`src/Infrastructure`) як пари (споживач, `EventId`). Ключ саме пара, бо кожен споживач обробляє подію один раз незалежно від інших.

Усі споживачі наслідують `IdempotentEventHandler<T>`, який перед зміною стану викликає `TryProcessOnceAsync`:

1. якщо пара вже є - пише в лог `duplicate skipped` і виходить без зміни стану;
2. інакше виконує обробку;
3. тільки після успішної обробки записує `EventId`.

Через такий порядок не буває стану «оброблено, але не змінено»: якщо обробка впала, `EventId` не записався, і подію можна доставити ще раз. Одночасні доставки однієї події одному споживачу йдуть по черзі через `SemaphoreSlim` на пару ключів. У справжній БД це була б таблиця з унікальним ключем (consumer, event_id) в одній транзакції зі зміною стану.

Повний лог демонстрації: [`docs/event_demo.log`](event_demo.log). Фрагмент з повторною доставкою (крок 2). Подія з тим самим EventId прийшла всім трьом споживачам, кожен її пропустив, і статистика лишилась 2:

```
13:43:52.349 info: TicketWave.Messaging.InMemoryEventBus[0] Published SeatsReservedEvent e857fab2-5c3b-47f6-8ae1-aa0c18ee752e [thread 8]
13:43:52.350 info: TicketWave.Messaging.EventDispatcher[0] SalesStatisticsHandler <- SeatsReservedEvent e857fab2-5c3b-47f6-8ae1-aa0c18ee752e [thread 8]
13:43:52.350 info: TicketWave.Messaging.EventDispatcher[0] ReservationEmailHandler <- SeatsReservedEvent e857fab2-5c3b-47f6-8ae1-aa0c18ee752e [thread 6]
13:43:52.350 info: TicketWave.Messaging.EventDispatcher[0] SeatMapReservedHandler <- SeatsReservedEvent e857fab2-5c3b-47f6-8ae1-aa0c18ee752e [thread 9]
13:43:52.350 warn: TicketWave.Infrastructure.InMemoryProcessedEventStore[0] SalesStatisticsHandler: event e857fab2-5c3b-47f6-8ae1-aa0c18ee752e was already processed, duplicate skipped
13:43:52.350 warn: TicketWave.Infrastructure.InMemoryProcessedEventStore[0] ReservationEmailHandler: event e857fab2-5c3b-47f6-8ae1-aa0c18ee752e was already processed, duplicate skipped
13:43:52.350 warn: TicketWave.Infrastructure.InMemoryProcessedEventStore[0] SeatMapReservedHandler: event e857fab2-5c3b-47f6-8ae1-aa0c18ee752e was already processed, duplicate skipped
13:43:52.861 info: Demo[0] Reserved seats in statistics: 2 (not changed), emails sent: 1
```

Фрагмент з падінням споживача (крок 3). Пошта впала, а статистика і схема залу оновились, і сценарій повернув результат ще до обробки:

```
13:43:52.863 info: TicketWave.Messaging.InMemoryEventBus[0] Published SeatsReservedEvent b25f42f3-8d44-4f4c-becd-90c3c0f74ab2 [thread 9]
13:43:52.863 info: Demo[0] Use case returned: reservation 7cda11da-ee1b-46a1-b73b-6929a9a95a69 (publisher is not affected)
13:43:52.864 info: TicketWave.Infrastructure.ConsoleSeatNotifier[0] Seat map: concert 9c4e1a7b-2f3d-4e6a-8b1c-7d2e5f9a3c01, 1 seats -> Reserved
13:43:52.865 fail: TicketWave.Messaging.EventDispatcher[0] ReservationEmailHandler failed on b25f42f3-8d44-4f4c-becd-90c3c0f74ab2: SMTP server is unavailable. Other consumers are not affected
13:43:52.865 info: TicketWave.Infrastructure.InMemorySalesStatistics[0] Statistics: concert 9c4e1a7b-2f3d-4e6a-8b1c-7d2e5f9a3c01 reserved seats +1 -> 3
```

Асинхронність видно з номерів потоків: сценарій працює в потоці 2, а споживачі в потоках 6, 8 і 9.

Ідемпотентність також перевіряють модульні тести `EventHandlerIdempotencyTests`: повторна доставка змінює статистику один раз, два споживачі обробляють одну подію кожен по разу, а після збою подію можна обробити повторно.
