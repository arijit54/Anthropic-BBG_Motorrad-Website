# BBG Motorrad – Architecture

This document explains how the platform is split into microservices, how they talk to each other,
and where SOLID and the chosen microservice patterns show up in the code. Read it before adding
a feature: most "where does this go?" questions are answered here.

## 1. System overview

```mermaid
flowchart LR
    subgraph Clients
        WEB[Website<br/>Blazor WebAssembly]
        APP[Mobile app<br/>.NET MAUI Blazor Hybrid]
    end

    WEB -->|HTTPS / REST| GW
    APP -->|HTTPS / REST| GW

    GW[API Gateway<br/>YARP · CORS · rate limiting]

    GW -->|/api/identity| ID[Identity]
    GW -->|/api/members| MEM[Members]
    GW -->|/api/rides| RIDE[Rides]
    GW -->|/api/registrations| REG[Registrations]
    GW -->|/api/notifications| NOTI[Notifications]

    REG -. REST /internal .-> RIDE
    REG -. REST /internal .-> MEM
    NOTI -. REST /internal .-> MEM
    REG -. REST /internal token .-> ID
    NOTI -. REST /internal token .-> ID

    ID --- IDDB[(identity db)]
    MEM --- MEMDB[(members db)]
    RIDE --- RIDEDB[(rides db)]
    REG --- REGDB[(registrations db)]
    NOTI --- NOTIDB[(notifications db)]

    RIDE <==>|events| MQ{{RabbitMQ<br/>topic exchange bbg.events}}
    REG <==>|events| MQ
    MQ ==>|events| NOTI
```

| Service | Owns (single source of truth) | Public REST (via gateway) | Internal REST (service token) | Broker |
|---|---|---|---|---|
| **Identity** | Accounts, password hashes, roles; issues JWTs | `POST /api/identity/register`, `/login` | `POST /internal/identity/token` (client credentials) | – |
| **Members** | Rider profiles, garage (motorcycles) | `/api/members/me`, `/me/motorcycles` | `GET /internal/members/{id}/contact`, `/internal/members/contacts` | – |
| **Rides** | Rides, **seat capacity**, seat reservations | `GET /api/rides`, `GET /api/rides/{id}`, `POST /api/rides` (admin), `POST /api/rides/{id}/cancel` (admin) | `GET /internal/rides/{id}` | consumes `RideRegistrationSubmitted`, `RideRegistrationCancelled`; publishes `RideRegistrationConfirmed/Rejected`, `RideScheduled`, `RideCancelled` |
| **Registrations** | A member's request to join a ride and its status | `POST /api/registrations`, `GET /me`, `GET /{id}`, `POST /{id}/cancel` | – | publishes `RideRegistrationSubmitted`, `RideRegistrationCancelled`; consumes `Confirmed`, `Rejected`, `RideCancelled` |
| **Notifications** | In-app inbox; e-mail delivery | `GET /api/notifications/me`, `POST /{id}/read` | – | consumes `Confirmed`, `Rejected`, `RideScheduled`, `RideCancelled` |
| **Gateway** | Nothing (no business logic) | Routes `/api/**` only | – | – |

## 2. Communication rules

These are the rules agreed for this project. The architecture tests in `tests/BBG.ArchitectureTests`
enforce the structural ones, so a violation fails the build.

1. **Clients talk only to the gateway.** The website and the app never call a service directly.
2. **Service-to-service calls are REST only.** No shared libraries containing business logic, no shared
   database, no gRPC. A service calls another only through a typed client behind a port interface
   (for example `IRideCatalog`), on `/internal/**` endpoints that the gateway does **not** route.
3. **Internal calls are authenticated.** The caller obtains a short-lived machine token from Identity
   (client-credentials) and the callee requires the `service` role.
4. **The message broker is used only for ride registrations and notifications.** Those are the
   flows where the work is naturally asynchronous: the seat decision, its compensation, and fan-out to riders.
5. **Database per service.** Each service has its own PostgreSQL server (separate containers in
   `docker-compose.yml`) and schema. No service reads another's tables.
6. **Shared code is infrastructure only.** `src/BuildingBlocks` contains plumbing (results, HTTP defaults,
   RabbitMQ adapter, outbox). `src/Contracts` contains only integration-event *schemas*: the published
   language between services. Nothing domain-specific is shared.

### A note on synchronous REST

REST between services is easy to reason about, but every synchronous call couples the caller's
availability to the callee's. A chain of REST calls on a request path would make the services fail together
(a "distributed monolith"). The design limits that risk:

- **One hop at most.** No request path calls a service that then calls another.
- **REST only for reads that give fast feedback.** Registrations checks "does the rider have a profile?" and
  "is the ride open?" over REST so the rider gets an immediate error. The decision that matters
  (reserving a seat) happens asynchronously in the Rides service, which owns capacity.
- **Resilience on every client** (`BuildingBlocks.Http`): a 2 s attempt timeout, 5 s total budget,
  2 retries with jitter, and a circuit breaker that opens after a few failures. When Rides is down,
  a registration fails in about 0.4 s with `503 registrations.dependency_unavailable`, then in about 20 ms while
  the circuit is open, instead of hanging.
- **Consumers never call REST synchronously on the user path.** Notifications calls Members while
  handling an event; if Members is down, the broker retries the message and then dead-letters it.
  Nothing is lost and no rider waits.

## 3. The ride-registration saga (choreography)

The Rides service is the only authority on capacity, so a registration is a three-step choreographed saga.
There is no central orchestrator: each service reacts to events.

```mermaid
sequenceDiagram
    autonumber
    actor Rider
    participant GW as Gateway
    participant REG as Registrations
    participant MEM as Members
    participant RIDE as Rides
    participant MQ as RabbitMQ
    participant NOTI as Notifications

    Rider->>GW: POST /api/registrations {rideId}
    GW->>REG: forward (JWT)
    REG->>MEM: GET /internal/members/{id}/contact (fast check)
    REG->>RIDE: GET /internal/rides/{id} (fast check: open? seats?)
    REG->>REG: save Registration(Pending) + outbox(RideRegistrationSubmitted) in ONE transaction
    REG-->>Rider: 202 Accepted {status: Pending}
    REG--)MQ: outbox relay publishes RideRegistrationSubmitted
    MQ--)RIDE: RideRegistrationSubmitted
    RIDE->>RIDE: Ride.ReserveSeat() + outbox(Confirmed | Rejected) in ONE transaction
    RIDE--)MQ: RideRegistrationConfirmed / Rejected
    MQ--)REG: update status → Confirmed / Rejected
    MQ--)NOTI: notify rider (in-app + e-mail)
```

**Compensation:**
- A rider withdraws → `RideRegistrationCancelled` → Rides releases the seat.
- A captain cancels a ride → `RideCancelled` → Registrations cancels every active registration, and
  Notifications tells the affected riders.
- The rider cancels while the seat is being reserved → the late `Confirmed` is ignored (the state machine
  refuses Cancelled→Confirmed), and the cancellation event has already released the seat.

**Guarantees and how they are achieved:**

| Concern | Mechanism | Where |
|---|---|---|
| State change and event never diverge | Transactional outbox | `BuildingBlocks.Messaging.Outbox.EntityFrameworkCore` |
| Broker down while riders register | Outbox keeps events; relay retries; RabbitMQ client auto-recovers | `OutboxDispatcher`, `RabbitMqConnection` |
| Message delivered twice (at-least-once) | Idempotent handlers: `ReserveSeat` is idempotent per registration id; state transitions are no-ops when repeated; inbox rows are unique per `(SourceEventId, RecipientId)` | Domain models, `InAppNotificationChannel` |
| Two consumers grab the last seat | Optimistic concurrency on the `Ride` row (PostgreSQL `xmin`). `ReservedSeats` is a column, so *every* reservation updates the row; the loser retries with fresh state and is rejected | `Ride.ReservedSeats`, `RidesDbContext` |
| A member double-books | Domain check, plus a unique `(RideId, MemberId)` index on reservations and a filtered unique index on active registrations | `Ride.ReserveSeat`, both DbContexts |
| Poison message | 3 in-process attempts (each in a fresh DI scope), then dead-letter queue `<queue>.dlq` | `RabbitMqConsumerService` |

## 4. Inside a service (Clean Architecture)

Every service has the same four projects. Dependencies point inwards only.

```
BBG.<Service>.Api             ← composition root: endpoints, Program.cs, DI wiring
   └─ BBG.<Service>.Infrastructure  ← EF Core, REST clients, e-mail, token issuing (adapters)
        └─ BBG.<Service>.Application  ← use cases (command/query handlers), ports (interfaces), event handlers
             └─ BBG.<Service>.Domain   ← aggregates, invariants, errors. No framework references.
```

- **Domain**: aggregates such as `Ride`, `RideRegistration`, `Member` and `UserAccount`, with private setters
  and factory methods. They return `Result`s for business rule violations; exceptions mean bugs.
- **Application**: one handler per use case (`ICommandHandler<,>` / `IQueryHandler<,>`). Ports are
  defined here; write-side repositories are separate from read models (CQRS-lite).
- **Infrastructure**: implements the ports. It is the only layer that knows about PostgreSQL, HTTP or SMTP.
- **Api**: thin endpoint modules (`IEndpointModule`) that map HTTP to commands and `Result`s to
  RFC 7807 problem responses.

## 5. SOLID, concretely

| Principle | Where to look |
|---|---|
| **S**ingle responsibility | One handler per use case (`SubmitRegistrationHandler`, `CancelRideHandler`, …). `OutboxDispatcher` only relays; `RabbitMqConsumerService` only consumes and dispatches; `GlobalExceptionHandler` only translates faults. Each service owns one business capability. |
| **O**pen/closed | New endpoint → add an `IEndpointModule` class (auto-discovered). New notification channel (SMS, push, WhatsApp) → add an `INotificationChannel` implementation, and the dispatcher is unchanged. New event subscription → one `.Subscribe<TEvent, THandler>()` line. Role assignment (`IRoleAssignmentPolicy`) and password rules (`IPasswordPolicy`) are strategies. |
| **L**iskov substitution | `LoggingEmailSender` and `SmtpEmailSender` are interchangeable behind `IEmailSender`; `LocalStorageTokenStore` (web) can be swapped for a SecureStorage store (mobile) behind `ITokenStore`; the unit tests substitute in-memory fakes for every port with no special cases. |
| **I**nterface segregation | Write repositories (`IRideRepository`) are separate from read models (`IRideReadModel`). Registrations needs only `IRideCatalog.FindRideAsync` and `IMemberDirectory.HasProfileAsync`, not a general "client". The UI has one small API interface per service. Use cases depend on `IIntegrationEventOutbox` (enqueue only), never on the broker. |
| **D**ependency inversion | Application defines ports; Infrastructure implements them; Api wires them up. The architecture tests fail the build if an Application project references EF Core, ASP.NET Core, RabbitMQ or its own Infrastructure. `TimeProvider` is injected everywhere, so time-dependent rules are deterministic in tests. |

## 6. Microservice patterns used

| Pattern | Implementation |
|---|---|
| Decompose by business capability | Identity, Members, Rides, Registrations, Notifications |
| API Gateway | `src/Gateway` (YARP): routing, CORS, per-client rate limits; `/internal/**` not exposed |
| Database per service | 5 PostgreSQL servers; separate schemas and migration histories |
| Saga (choreography) + compensating transactions | Ride registration, see §3 |
| Transactional outbox | `EfCoreOutbox` + `OutboxDispatcher` in Rides and Registrations |
| Idempotent consumer | Domain-level idempotency, unique indexes |
| Competing consumers | One durable queue per service; scale a service out and its instances share the queue |
| Dead-letter queue | `bbg.events.dlx` → `<service>.dlq` |
| Circuit breaker, retry, timeout | `Microsoft.Extensions.Http.Resilience` on every internal REST client |
| Access token / client credentials | User JWTs from Identity; machine tokens for service-to-service REST |
| Health check API | `/health/live` (process) and `/health/ready` (includes the database) on each service |
| Externalised configuration | `appsettings` + environment variables; secrets via `.env` / a secret store |
| CQRS (lite) | Separate read models with no-tracking projections |
| Backend for the frontend | Gateway routes; UI view models are independent of service internals |

## 7. Adding a new service (checklist)

1. Create `src/Services/<Name>/` with the four projects (copy the shape of Members).
2. Give it its own database container in `docker-compose.yml` and its own schema in its DbContext.
3. Expose public endpoints under `/api/<name>/**` and add a gateway route; put service-to-service endpoints
   under `/internal/<name>/**` with `RequireAuthorization(Policies.Service)`.
4. To read another service's data: define a port in Application, implement it as a REST client in Infrastructure
   with `AddInternalServiceClient`, and register a client id/secret in Identity's `ServiceClients`.
5. Add the service name to the `Services` array in `tests/BBG.ArchitectureTests`.
6. Add a `<Name>.UnitTests` project for domain and use-case tests.

## 8. Known trade-offs and next steps

- **Symmetric JWT signing key** shared by Identity and the validators keeps setup simple. For production,
  move to an asymmetric key published as JWKS so that only Identity can sign tokens.
- **Outbox relay with several instances** can publish a message twice (consumers are idempotent, so this is safe).
  To avoid the duplicates, claim rows with `SELECT … FOR UPDATE SKIP LOCKED`.
- **E-mail is best effort.** The in-app inbox is the durable record. If e-mail becomes critical, give it its own outbox.
- **Observability.** Add OpenTelemetry tracing across the gateway, REST and RabbitMQ hops, plus centralised logs.
- **Mobile app.** `src/Mobile/BBG.Mobile` hosts the `BBG.Web.UI` pages in a BlazorWebView. It swaps in a
  `SecureStorage`-backed `ITokenStore` and sets the gateway URL at build time. Native features (push
  notifications, offline ride details, maps) can be added behind interfaces in the app project.
- **Runtime support.** Everything targets .NET 10 (LTS, supported until November 2028). MAUI versions
  have a shorter support window than the .NET runtime, so plan to move the app to the next MAUI release
  before MAUI 10 support ends.
- **Kubernetes manifests / Helm** once the club outgrows a single host.
