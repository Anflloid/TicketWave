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

Повний лог демонстрації: [`docs/event_demo.log`](event_demo.log). Фрагмент з повторною доставкою (крок 2):

```
(фрагмент буде вставлено з docs/event_demo.log)
```

Ідемпотентність також перевіряють модульні тести `EventHandlerIdempotencyTests`: повторна доставка змінює статистику один раз, два споживачі обробляють одну подію кожен по разу, а після збою подію можна обробити повторно.
