# Architectural Design Document (ADD)

## Система: TicketWave - сервіс бронювання квитків на події

**Студент:** Киселевич Андрій Юрійович
**Група:** 3ПР
**Тег у репозиторії:** lr6
**Посилання на репозиторій:** https://github.com/Anflloid/TicketWave

Документ зібраний за шаблоном arc42. Він не переписує попередні роботи, а посилається на них. У тексті розрізняються дві речі: цільова архітектура (як система має виглядати в продакшені) і поточна реалізація (що вже є в коді і запускається через `docker-compose.yml`).

### 1. Вступ та цілі системи

TicketWave - вебплатформа продажу квитків на концерти і спортивні події з інтерактивною схемою залу і захистом від перекупників. Головна складність - старт продажів популярної події, коли одночасно заходять десятки тисяч людей.

Цілі:

1. Не продати одне місце двічі.
2. Витримати пік на старті продажів.
3. Не дати ботам скупити квитки.
4. Дати організатору статистику продажів.

Стейкхолдери і межі системи: [docs/1_system_description.md](docs/1_system_description.md).

### 2. Архітектурні обмеження та NFR (ISO 25010)

Обмеження:

- проєкт веде одна людина;
- стек C# / .NET 10 (ASP.NET Core), Angular для фронтенду;
- обмежений бюджет на інфраструктуру;
- на поточному етапі сховище і шина подій працюють у пам'яті процесу.

Ключові NFR (повний список - [docs/2_nfr_specification.md](docs/2_nfr_specification.md)):

| NFR | Вимога | Чим забезпечується | Стан |
|---|---|---|---|
| NFR-03 | 50 000 людей у черзі, 3 000 RPS | ADR-0001 (stateless моноліт), ADR-0002 (Redis), розд. 7 | цільове |
| NFR-05 | 0 подвійних продажів | ADR-0002 (атомарний UPDATE), `Reservation.Create`, `InMemoryReservationRepository.SaveAsync` | реалізовано |
| NFR-06 | резерв знімається через 10 хв | `Reservation.HoldDuration` | реалізовано |
| NFR-08 | 0% втрачених платежів | ADR-0001 (події через брокер), розд. 6 | цільове |
| NFR-10 | захист даних, TLS 1.3 | ADR-0003 | цільове |
| NFR-11 | ліміт 4 квитки, rate limit, CAPTCHA | ADR-0003; ліміт 4 квитки в `Reservation.MaxTicketsPerEvent` | частково |
| NFR-14 | тестованість | ADR-0001 (Clean Architecture), 7 модульних тестів | реалізовано |
| NFR-15 | модульність, 0 порушень залежностей | ADR-0001, шари з ЛР4, [docs/dependency_check.log](docs/dependency_check.log) | реалізовано |
| NFR-16 | горизонтальне масштабування | ADR-0004 (поки одна репліка), розд. 7 | цільове |

### 3. Контекст та межі системи (C4 Level 1)

![C4 Context](docs/images/c4_context.png)

З системою працюють покупець, організатор, контролер на вході й адміністратор. Зовнішні системи: LiqPay, SendGrid, FCM, Cloudflare Turnstile, турнікети. Джерело: [diagrams/c4_context.puml](diagrams/c4_context.puml).

### 4. Архітектурна стратегія та ADR

Стратегія: модульний моноліт, усередині Clean Architecture (Domain → Application → Infrastructure / WebAPI), взаємодія між модулями через події. Контракти описані заздалегідь (Contract-First).

| ADR | Рішення | Яку NFR закриває |
|---|---|---|
| [ADR-0001](docs/adrs/0001-architectural-style.md) | модульний моноліт + Clean Architecture | NFR-05, NFR-14, NFR-15 |
| [ADR-0002](docs/adrs/0002-database-strategy.md) | PostgreSQL + Redis, атомарне бронювання | NFR-01, NFR-03, NFR-05 |
| [ADR-0003](docs/adrs/0003-security-framework.md) | OAuth 2.0 / OIDC через Keycloak | NFR-10, NFR-11, NFR-13 |
| [ADR-0004](docs/adrs/0004-deployment-topology.md) | Docker Compose, один контейнер backend-api | розгортання, NFR-16 (обмеження) |

### 5. Структурні діаграми

Цільові контейнери (C4 Level 2):

![C4 Container](docs/images/c4_container.png)

Що з цього вже є в коді:

| Контейнер C4 | Поточна реалізація |
|---|---|
| Backend API | `src/WebAPI` + шари `src/Domain`, `src/Application`, `src/Infrastructure`; сервіс `backend-api` у compose |
| PostgreSQL | адаптер `InMemoryTicketStore` (порт той самий) |
| RabbitMQ | `InMemoryEventBus` у `src/Messaging` |
| Notification Worker | споживачі подій усередині процесу Backend API |
| Keycloak | поки заголовок `X-User-Id` |
| Web App, Mobile App, API Gateway, Redis | ще не реалізовані |

Модуль Booking (C4 Level 3) і доменна модель: [docs/images/component_booking.png](docs/images/component_booking.png), [docs/images/class_domain.png](docs/images/class_domain.png). Шари і правило залежностей: [docs/clean_architecture_report.md](docs/clean_architecture_report.md).

### 6. Динаміка взаємодії

- Діаграми послідовності: [бронювання і оплата](docs/images/sequence_booking_payment.png), [віртуальна черга](docs/images/sequence_queue_seatmap.png); стани місця: [docs/images/state_event_seat.png](docs/images/state_event_seat.png).
- REST-контракт: [api/openapi.yaml](api/openapi.yaml). У коді реалізовані `POST /reservations` і `DELETE /reservations/{id}`, решту ендпоінтів поки віддає Prism.
- gRPC-контракт модуля Booking: [api/service.proto](api/service.proto).
- Події: `SeatsReservedEvent` (3 споживачі) і `ReservationCancelledEvent` (2 споживачі), доставка через in-memory шину з перевіркою EventId. Деталі і лог: [docs/event_driven_report.md](docs/event_driven_report.md).

Наскрізний сценарій: `POST /reservations` → `CreateReservationUseCase` → `Reservation.Create` → збереження → `SeatsReservedEvent` → статистика, лист і схема залу обробляються асинхронно.

### 7. Фізична архітектура (UML Deployment Diagram)

![Deployment](docs/diagrams/deployment.png)

Джерело: [docs/diagrams/deployment.puml](docs/diagrams/deployment.puml). Діаграма відповідає [docker-compose.yml](docker-compose.yml) і [Dockerfile](Dockerfile).

| Вузол / середовище | Тип | Артефакт | Зв'язок |
|---|---|---|---|
| Хост (ноутбук або Cloud VM) | device | docker-compose.yml, Dockerfile | - |
| Docker Engine | executionEnvironment | - | - |
| Контейнер backend-api | executionEnvironment | образ ticketwave-backend-api:1.0, TicketWave.WebAPI.dll і бібліотеки шарів | HTTP :8080 від клієнта |
| Контейнер event-demo (профіль demo) | executionEnvironment | образ ticketwave-event-demo:1.0, TicketWave.Demo.dll | без мережі, лише лог |
| LiqPay, SendGrid | зовнішні | - | HTTPS :443, адаптери ще не підключені |

Запуск:

```
docker compose up --build
docker compose --profile demo run --rm event-demo
```

Наскрізний сценарій перевірено в контейнері: `POST /reservations` повернув `201 Created`, після чого всі три споживачі обробили `SeatsReservedEvent`, а повторний запит на ті самі місця отримав `409 Conflict`. Лог запуску: [docs/compose_demo.log](docs/compose_demo.log).

Масштабування споживача подій до трьох екземплярів у поточній топології неможливе: споживачі живуть у процесі `backend-api`, а три копії `backend-api` мали б три окремі сховища і три шини. Для цього на діаграмі має з'явитися вузол `rabbitmq` і окремий сервіс `notification-worker` з `deploy.replicas: 3`, які читають одну чергу, а сховище оброблених EventId має переїхати в спільну PostgreSQL (див. ADR-0004).

### 8. Компроміси та ризики

| Компроміс / ризик | Наслідок | Що робити далі |
|---|---|---|
| Модульний моноліт замість мікросервісів | масштабується тільки цілком | винести Booking і споживачів, коли з'явиться брокер |
| Сховище і шина в пам'яті | стан зникає при перезапуску, одна репліка | адаптери PostgreSQL і RabbitMQ (порти вже готові) |
| Подія публікується після збереження без outbox | якщо процес впаде між ними, подія загубиться | патерн Transactional Outbox |
| Автентифікація через заголовок X-User-Id | небезпечно для продакшену | підключити Keycloak за ADR-0003 |
| HTTP без TLS у compose | трафік не шифрується | TLS на API Gateway за ADR-0003 |
