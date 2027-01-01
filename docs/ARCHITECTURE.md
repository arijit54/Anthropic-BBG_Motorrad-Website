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

    WEB -->|HTTPS / REST · WebSocket| GW
    APP -->|HTTPS / REST · WebSocket| GW

    GW[API Gateway<br/>YARP · CORS · rate limiting]

    GW -->|/api/identity| ID[Identity]
    GW -->|/api/members| MEM[Members]
    GW -->|/api/rides| RIDE[Rides]
    GW -->|/api/registrations| REG[Registrations]
    GW -->|/api/notifications| NOTI[Notifications]
    GW -->|/api/tracking · SignalR hub| TRK[Tracking]
    GW -->|/api/community| COM[Community]
    GW -->|/api/gear| GEAR[Gear]

    REG -. REST /internal .-> RIDE
    REG -. REST /internal .-> MEM
    NOTI -. REST /internal .-> MEM
    REG -. REST /internal token .-> ID
    NOTI -. REST /internal token .-> ID
    TRK -. REST /internal .-> RIDE
    TRK -. REST /internal .-> REG
    TRK -. REST /internal token .-> ID
    GEAR -. REST /internal .-> MEM
    GEAR -. REST /internal token .-> ID

    ID --- IDDB[(identity db)]
    MEM --- MEMDB[(members db)]
    RIDE --- RIDEDB[(rides db)]
    REG --- REGDB[(registrations db)]
    NOTI --- NOTIDB[(notifications db)]
    TRK --- TRKDB[(tracking db)]
    COM --- COMDB[(community db)]
    GEAR --- GEARDB[(gear db)]

    RIDE <==>|events| MQ{{RabbitMQ<br/>topic exchange bbg.events}}
    REG <==>|events| MQ
    MQ ==>|events| NOTI
    TRK ==>|SOS events| MQ
    ID ==>|account e-mail events| MQ
    GEAR ==>|gear notification events| MQ
```

| Service | Owns (single source of truth) | Public REST (via gateway) | Internal REST (service token) | Broker |
|---|---|---|---|---|
| **Identity** | Accounts, password hashes, roles; issues JWTs; e-mail confirmation and password reset (one-time codes, stored hashed) | `POST /api/identity/register`, `/login`, `/verify-email`, `/password/forgot`, `/password/reset`; signed in: `GET /me`, `POST /verify-email/resend`, `/password/change`, `/me/delete`; captains: `GET /accounts` (every account), `POST /accounts/{id}/remove` (erases a rider everywhere; asks for the captain's password) | `POST /internal/identity/token` (client credentials) | publishes `EmailVerificationRequested`, `PasswordResetRequested`, `PasswordChanged` |
| **Members** | Rider profiles, garage (motorcycles and their photos), the riders page, for signed-in members only (every member is listed under a handle made from their name; never their contact details) | `/api/members/me`, `/me/motorcycles` (+ `/{id}/photo`), `PUT /me/showcase` (handle, bio, riding years); `/me/bike-logs` (+ `/{bike}/fills`, `/odometer`, `/reminders`): each bike's private fuel log and reminders; signed in: `GET /api/members/riders`, `/riders/{handle}`; `GET /photos/{id}/{variant}` by unguessable id (for `<img>`, cached privately) | `GET /internal/members/{id}/contact`, `/internal/members/contacts`, `POST /internal/members/roster` (several riders at once), `GET /internal/members/due-reminders` (Notifications tells each rider once) | – |
| **Rides** | Rides, **seat capacity**, seat reservations, ride posters | `GET /api/rides`, `GET /api/rides/{id}`, `POST /api/rides` (admin), `POST /api/rides/{id}/cancel` (admin), `PUT`/`DELETE /api/rides/{id}/poster` (admin), public `GET /api/rides/posters/{id}/{variant}` | `GET /internal/rides/{id}` | consumes `RideRegistrationSubmitted`, `RideRegistrationCancelled`; publishes `RideRegistrationConfirmed/Rejected`, `RideScheduled`, `RideCancelled` |
| **Registrations** | A member's request to join a ride and its status | `POST /api/registrations`, `GET /me`, `GET /{id}`, `POST /{id}/cancel`, `GET /rides/{id}/roster` (who's riding: the ride's captain and admins see every active registration with phone numbers; riders registered for the ride see the confirmed riders' names) | `GET /internal/registrations/rides/{id}/confirmed-members` | publishes `RideRegistrationSubmitted`, `RideRegistrationCancelled`; consumes `Confirmed`, `Rejected`, `RideCancelled` |
| **Notifications** | In-app inbox; e-mail; push (SOS) to the app and website | `GET /api/notifications/me`, `POST /{id}/read`, `PUT /push/devices` | – | consumes `Confirmed`, `Rejected`, `RideScheduled`, `RideCancelled`, `SosRaised`, `SosResolved`, Identity's account e-mail events and the Gear events (no push for gear: the push channel is kept for SOS) |
| **Tracking** | Live sessions, each rider's latest position, SOS alerts, and riders on rides of their own who let others see them | `GET /api/tracking/rides/{id}`, `POST …/session/start` and `…/end` (leader), `POST …/positions`, `POST …/sos`, `POST /api/tracking/sos/{id}/acknowledge` and `/resolve`; `GET /api/tracking/riders-out`, `PUT`/`DELETE …/me`; SignalR hub `/api/tracking/hub` | – | publishes `SosRaised`, `SosResolved` (outbox) |
| **Community** | Gallery photos (shared by riders, published by captains) and brotherhood stories | `GET /api/community/photos`, `POST` (rider), `/mine`, `/pending` and `POST /{id}/publish` (admin), `DELETE /{id}`, public `GET /photos/{id}/{variant}`; `GET /api/community/stories`, `/{id}`, `POST`/`PUT`/`DELETE` (admin) | – | – |
| **Gear** | The gear exchange: riders' listings of riding gear for rent and/or sale, their photos, captain review (pending → approved/rejected → closed), and which riders are interested | Public: `GET /api/gear/listings` (approved only; `category`, `offer`, `search`), `GET /{id}`, `GET /api/gear/photos/{id}/{variant}`. Signed in: `POST`, `PUT /{id}` (back to review), `POST /{id}/close`, `POST`/`DELETE /{id}/photos`, `GET /mine`, `/interested`, `PUT`/`DELETE /{id}/interest`, `GET /{id}/interests` (owner and captains: name, message, phone). Admin: `GET /pending`, `POST /{id}/approve`, `/reject` | calls Members `GET /internal/members/{id}/contact` for the interested rider's name and phone | publishes `GearListingApproved`, `GearListingRejected`, `GearInterestShown` (outbox), consumed by Notifications only (inbox and e-mail to the owner) |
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
   SOS alerts reach riders through this same notification flow (`SosRaised`, `SosResolved`), and so do
   account e-mails (confirm your address, reset your password, password changed) from Identity.
   The Tracking service's SignalR hub is not service-to-service communication: it pushes live
   changes from one service to the clients watching a ride, through the gateway.
5. **Database per service.** Each service has its own PostgreSQL server (separate containers in
   `docker-compose.yml`) and schema. No service reads another's tables.
6. **Shared code is infrastructure only.** `src/BuildingBlocks` contains plumbing (results, HTTP defaults,
   broker adapters, outbox). `src/Contracts` contains only integration-event *schemas*: the published
   language between services. Nothing domain-specific is shared.
7. **One broker port, two adapters.** Services call `AddMessaging(configuration)`
   (`BuildingBlocks.Messaging.Hosting`). It picks **Azure Service Bus** when `ServiceBus:FullyQualifiedNamespace`
   is set, as on Azure:
   - topic `bbg.events`, with the message subject as the event name
   - one subscription per consuming service, whose correlation rules the service keeps in step with its
     handlers at start
   - sign-in with the service's managed identity

   Otherwise it picks **RabbitMQ** (docker compose, the server setup): topic exchange `bbg.events` and one
   queue per service. Publishing (`IMessagePublisher`) and handling (`IIntegrationEventHandler<T>`) are the
   same either way.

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

## 3. Live tracking and SOS

```mermaid
sequenceDiagram
    participant L as Leader app
    participant R as Rider app
    participant T as Tracking
    participant RR as Rides + Registrations
    participant MQ as RabbitMQ
    participant N as Notifications
    L->>T: POST session/start
    T->>RR: REST /internal (roster, cached 30 s)
    R->>T: SignalR JoinRide(rideId) → snapshot
    R->>T: POST positions (1 fix, or an offline batch)
    T-->>R: hub: PositionsChanged (to everyone on the ride)
    R->>T: POST sos
    T->>T: store alert + SosRaised in the outbox (one transaction)
    T-->>L: hub: SosChanged
    T->>MQ: SosRaised (outbox relay)
    MQ->>N: SosRaised → inbox + e-mail with a map link to the leader and every other rider
```

- **Who can take part.** The ride's leader (its captain) or an admin, plus riders with a **confirmed**
  registration. Tracking reads that roster over REST and caches it for 30 s. If Rides or Registrations
  is unavailable, it keeps using a roster it already has for up to 12 h, so SOS keeps working through
  an outage. Only a ride Tracking has never seen gets `503`.
- **Writes are REST, the hub only pushes.** REST survives flaky mobile connections, retries and
  offline queues. A client that loses signal can post its buffered fixes as one batch when the
  signal returns (the website and app simply keep the newest fix and send that). Only the newest usable fix is applied; older ones never move a rider backwards.
  Fixes more than 6 h old or over 2 min in the future are ignored.
- **SOS never depends on a live session.** Pressing it again updates the open alert (and rings again after 10 quiet minutes) instead of
  alerting everyone twice; a unique index backs that up. Another rider acknowledges the alert. The rider
  ("I'm safe") or the leader closes it.
- **Privacy.** Only the latest fix per rider is stored, with no trail. Every position of a ride is deleted when the
  leader ends the session; a multi-day expedition is ended each evening and started again the next morning.
- **Push is best effort.** The change is committed before it is pushed. A client that reconnects
  calls `JoinRide` (or `GET /api/tracking/rides/{id}`) to catch up.

### Riders out (rides of one's own)

Recording a ride (`/ride-log`) can have a destination and, if the rider ticks it for that ride, be seen by every signed-in member
at `/riders-out` and on the home page (`RidersOutNow`). It shares nothing with club rides: no session, no SOS, its own table `riders_out` with one row per member.
`RideSharer` sends the recorder's newest reading every 10 s (in the Android app with the screen off too), without speed. The row
goes on finishing, switching off or signing out (`DELETE`, tried until it succeeds, also at the next start), and an hour after the last report
(`ForgetSilentRiders`). Pages that show it ask every 15 s, only while visible, so nobody keeps the service awake by accident.
Place search and `GET /api/rides/way` are open to signed-in members for this; planning club routes stays with captains.

### Riding without signal

- **SOS waits on the phone** (`Offline/SosOutbox.cs`): saved before anything else, then sent every 5-15 s, also after the
  app was closed and opened. The phone chooses the alert's id, so a repeat after a lost reply is recognised (`RaiseSosHandler`).
  `PressedAt` tells responders how old it is. After 24 h the rider is asked first. It sends only while the app is open.
- **`WaitingSosBanner`** says "not sent yet" on every page, with an SMS (written by `EmergencyText`) and 112.
- **Saved rides** (`Offline/SavedRides.cs`): the last 3 rides' plan and positions, in localStorage. `RiderDistances.Ahead` works
  out the stretch of road a silent rider may be on, from the ride's planned pace.
- **Silent riders** (`OverdueWatch`, setting `Overdue__After`, 30 min): `RidersOverdue` goes to the leader once per silence (to everyone
  else if it is the leader), then `RiderBackInContact`. It runs while the Tracking service is awake, so at least one phone in
  the group needs signal. A parked phone reports in every 2 min; switching sharing off (`POST .../positions/stop`) ends the watch.
- **The website opens offline** (`wwwroot/offline-sw.js`): network first, with a copy of the last fully loaded release. The app has its files
  built in. Online map tiles are kept only for areas already viewed: OpenStreetMap does not allow bulk downloads. Riders download the offline map for that.
- **Offline map** (`Offline/OfflineMaps.cs`, `js/offline-map.js`): vector tiles along the ride's route, read as byte ranges out of one
  PMTiles file in Azure storage (docs/OFFLINE-MAP.md) and kept in IndexedDB. `GET /api/offline-map` on the gateway says where it is.
  Drawn by the vendored protomaps-leaflet. Borders are left out on purpose.
- **Trail mode** (`Tracking/TrailMode.cs`): GPS only, needs neither signal nor live tracking. `TrailGuide` follows the planned road (off it =
  more than 150 m for 3 fixes) or, for "Take me back", the rider's own track. `TrackRecorder` keeps that track on the phone and never sends it.
- **Sign-in** (`SessionKeeper`, `POST /api/identity/session/renew`): the 8-hour token is renewed while riding, up to 24 h after the password.

### SOS push alerts

Push is one more `INotificationChannel` in the Notifications service, so the broker rule is unchanged:
`SosRaised`, `SosAcknowledged` and `SosResolved` arrive by the broker, and the push channel is registered first.

- **Opt-in per device.** The website (Web Push, VAPID), the Android app (Firebase Cloud Messaging) and the
  iPhone app (APNs, directly)
  register at `PUT /api/notifications/push/devices`. Tokens travel only in request bodies. A token
  registered by someone else moves to them (a shared phone), each member keeps at most 10 devices,
  and signing out removes the device first.
- **Only what is worth interrupting for.** A message is pushed only if its handler gives it
  `PushContent` (SOS today). `SosResolved` reuses the alert's collapse key (`apns-collapse-id`, Android
  tag, Web Push `Topic`), so "Asha is safe" replaces "Asha needs help" on the phone.
- **Fast and loud.** The dispatcher works channel by channel across all recipients, so every phone
  buzzes before e-mail starts. FCM messages are high priority and data-only, so the app shows them itself; APNs alerts are time-sensitive (through Focus), signed with an ES256 token from
  the team's .p8 key and reused for 40 minutes, over HTTP/2. Web Push uses urgency `high`, and the service
  worker keeps an SOS on screen until it is dismissed.
- **Rings until someone responds.** The first "I'm on my way" publishes `SosAcknowledged`, which replaces the
  alert on every phone and ends the ringing. The Android app loops the alarm itself (an insistent notification
  on the `sos-alarm` channel: alarm volume, also on silent), so it needs one push. Browsers and iPhones make one sound
  per push, so `SosRinger` pushes them again every 10 seconds and the service worker sounds each push every
  2 seconds where the phone allows. After 10 minutes without a response every phone goes quiet and says so.
  The repeats are kept in memory (one replica, `cooldownPeriod` 15 minutes); a restart ends only them.
- **Self-cleaning.** A device the push service reports as gone (FCM `UNREGISTERED`, APNs 410 or `BadDeviceToken`, Web Push 404/410)
  is deleted. Other failures are logged; the inbox and e-mail still carry the alert.
- **No SSRF.** A Web Push "token" is a URL the server POSTs to, so only the browsers' push services
  (Google, Mozilla, Apple, Microsoft) are accepted.


**Distances between riders** are worked out on each device from the positions it already has (`RiderDistances`),
so they cost the server nothing: along the ride's planned road when both riders are within 200 m of it, otherwise
in a straight line, and labelled as such. The map joins neighbouring riders by their shortest gaps; the rider list
gives the distance from any one rider to all the others.

The live page (`/rides/{id}/live`, in `BBG.Web.UI`) is shared by the website and the app. It opens
from the ride page and from My rides for the ride's leader and confirmed riders.

| Piece | Role |
|---|---|
| `ITrackingApi` | REST client: snapshot, start/end, positions, SOS, acknowledge, resolve |
| `LiveRideConnection` | SignalR, listen-only. Reconnects for ever (backing off to 30 s) and calls `JoinRide` again after every reconnect. While it is down the page polls the snapshot every 15 s |
| `LiveRideView` | Pure state: the snapshot plus pushes. Late or repeated pushes never move a rider backwards or reopen a closed SOS |
| `ILocationSource` | The device's GPS, supplied by the host: browser geolocation on the website (`BrowserLocationSource`), MAUI `Geolocation` in the app (`MauiLocationSource`). Both keep the screen on while sharing |
| `PositionSharer` | Opt-in. Keeps only the newest fix and sends it every 5 s; on a network failure it retries with whatever is newest by then. It stops by itself when tracking ends |
| `LiveMap` | Leaflet (vendored in `wwwroot/lib/leaflet`, BSD-2) with OpenStreetMap tiles, set through `LiveMapOptions` |
| `SosButton` | Press and hold for 2 s (touch, mouse, or holding Enter/Space), with an optional reason. It uses the position being shared if it is fresh, otherwise asks the GPS for up to 6 s, and sends without a position rather than not at all |

### Account deletion

Google Play and the App Store require that riders can delete their account and data. Identity runs it over
REST (no new broker traffic): `POST /api/identity/me/delete` checks the password again, then calls each
service's internal `DELETE …/members/{id}` (service token only, never routed by the gateway) in turn:
Registrations, Gear, Community, Tracking, Notifications, and Members last. Identity signs that service
token in-process (`SelfIssuedServiceTokens`), as it is the token issuer. Every erasure is idempotent; the
login is deleted only when all of them succeeded, so a failure leaves an account the rider can sign in to and
delete again (`503 identity.erasure_incomplete`).

Registrations doesn't delete rows: it cancels active seats the usual way (`RideRegistrationCancelled`), so
Rides frees them and moves the waitlist up; what remains is ids that point at no one. The others delete with
set-based `ExecuteDelete`, child rows going by foreign-key cascade. The page is `/delete-account`, which is
also the web address given to Google Play.

## 4. The ride-registration saga (choreography)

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
| Broker down while riders register | Outbox keeps events; relay retries; the RabbitMQ and Service Bus clients reconnect | `OutboxDispatcher`, `RabbitMqConnection`, `ServiceBusConnection` |
| Message delivered twice (at-least-once) | Idempotent handlers: `ReserveSeat` is idempotent per registration id; state transitions are no-ops when repeated; inbox rows are unique per `(SourceEventId, RecipientId)` | Domain models, `InAppNotificationChannel` |
| Two consumers grab the last seat | Optimistic concurrency on the `Ride` row (PostgreSQL `xmin`). `ReservedSeats` is a column, so *every* reservation updates the row; the loser retries with fresh state and is rejected | `Ride.ReservedSeats`, `RidesDbContext` |
| A member double-books | Domain check, plus a unique `(RideId, MemberId)` index on reservations and a filtered unique index on active registrations | `Ride.ReserveSeat`, both DbContexts |
| Poison message | 3 in-process attempts (each in a fresh DI scope), then dead-letter: queue `<queue>.dlq` on RabbitMQ, the subscription's dead-letter queue on Service Bus | `RabbitMqConsumerService`, `ServiceBusConsumerService` |

## 5. Inside a service (Clean Architecture)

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

## 6. SOLID, concretely

| Principle | Where to look |
|---|---|
| **S**ingle responsibility | One handler per use case (`SubmitRegistrationHandler`, `CancelRideHandler`, …). `OutboxDispatcher` only relays; `RabbitMqConsumerService` only consumes and dispatches; `GlobalExceptionHandler` only translates faults. Each service owns one business capability. |
| **O**pen/closed | New endpoint → add an `IEndpointModule` class (auto-discovered). New notification channel (SMS, push, WhatsApp) → add an `INotificationChannel` implementation, and the dispatcher is unchanged. New event subscription → one `.Subscribe<TEvent, THandler>()` line. Role assignment (`IRoleAssignmentPolicy`) and password rules (`IPasswordPolicy`) are strategies. |
| **L**iskov substitution | `LoggingEmailSender` and `SmtpEmailSender` are interchangeable behind `IEmailSender`; `LocalStorageTokenStore` (web) can be swapped for a SecureStorage store (mobile) behind `ITokenStore`; the unit tests substitute in-memory fakes for every port with no special cases. |
| **I**nterface segregation | Write repositories (`IRideRepository`) are separate from read models (`IRideReadModel`). Registrations needs only `IRideCatalog.FindRideAsync` and `IMemberDirectory.HasProfileAsync`, not a general "client". The UI has one small API interface per service. Use cases depend on `IIntegrationEventOutbox` (enqueue only), never on the broker. |
| **D**ependency inversion | Application defines ports; Infrastructure implements them; Api wires them up. The architecture tests fail the build if an Application project references EF Core, ASP.NET Core, RabbitMQ or its own Infrastructure. `TimeProvider` is injected everywhere, so time-dependent rules are deterministic in tests. |

## 7. Microservice patterns used

| Pattern | Implementation |
|---|---|
| Decompose by business capability | Identity, Members, Rides, Registrations, Notifications, Tracking, Community, Gear |
| API Gateway | `src/Gateway` (YARP): routing, CORS, per-client rate limits; `/internal/**` not exposed |
| Database per service | 6 PostgreSQL servers; separate schemas and migration histories |
| Saga (choreography) + compensating transactions | Ride registration, see §4 |
| Transactional outbox | `EfCoreOutbox` + `OutboxDispatcher` in Rides, Registrations and Tracking (SOS) |
| Idempotent consumer | Domain-level idempotency, unique indexes |
| Competing consumers | One durable queue per service; scale a service out and its instances share the queue |
| Dead-letter queue | `bbg.events.dlx` → `<service>.dlq` |
| Circuit breaker, retry, timeout | `Microsoft.Extensions.Http.Resilience` on every internal REST client |
| Cache-aside, stale-if-error | Tracking's roster cache: fresh for 30 s, served stale for up to 12 h while Rides or Registrations is down |
| Server push | SignalR hub in Tracking, proxied by the gateway as a WebSocket |
| Access token / client credentials | User JWTs from Identity; machine tokens for service-to-service REST |
| Health check API | `/health/live` (process) and `/health/ready` (includes the database) on each service |
| Externalised configuration | `appsettings` + environment variables; secrets via `.env` / a secret store |
| CQRS (lite) | Separate read models with no-tracking projections |
| Backend for the frontend | Gateway routes; UI view models are independent of service internals |

## 8. Adding a new service (checklist)

1. Create `src/Services/<Name>/` with the four projects (copy the shape of Members).
2. Give it its own database container in `docker-compose.yml` and its own schema in its DbContext.
3. Expose public endpoints under `/api/<name>/**` and add a gateway route; put service-to-service endpoints
   under `/internal/<name>/**` with `RequireAuthorization(Policies.Service)`.
4. To read another service's data: define a port in Application, implement it as a REST client in Infrastructure
   with `AddInternalServiceClient`, and register a client id/secret in Identity's `ServiceClients`.
5. Add the service name to the `Services` array in `tests/BBG.ArchitectureTests`.
6. Add a `<Name>.UnitTests` project for domain and use-case tests.

## 9. Known trade-offs and next steps

- **Symmetric JWT signing key** shared by Identity and the validators keeps setup simple. For production,
  move to an asymmetric key published as JWKS so that only Identity can sign tokens.
- **Outbox relay with several instances** can publish a message twice (consumers are idempotent, so this is safe).
  To avoid the duplicates, claim rows with `SELECT … FOR UPDATE SKIP LOCKED`.
- **E-mail is best effort.** The in-app inbox is the durable record. If e-mail becomes critical, give it its own outbox.
- **Observability.** Add OpenTelemetry tracing across the gateway, REST and RabbitMQ hops, plus centralised logs.
- **Mobile app.** `src/Mobile/BBG.Mobile` hosts the `BBG.Web.UI` pages in a BlazorWebView. It swaps in a
  `SecureStorage`-backed `ITokenStore` and sets the gateway URL at build time. Native features (push
  offline ride details) can be added behind interfaces in the app project, as `MauiLocationSource` (GPS)
  and `MauiPushRegistrar` (Firebase push) are.
- **Runtime support.** Everything targets .NET 10 (LTS, supported until November 2028). MAUI versions
  have a shorter support window than the .NET runtime, so plan to move the app to the next MAUI release
  before MAUI 10 support ends.
- **Live tracking at scale.** The SignalR hub runs in one Tracking instance. To run several, add a
  backplane (Redis or Azure SignalR Service) so a push reaches clients connected to any instance.
- **Roster freshness.** A rider confirmed or withdrawn a moment ago is seen by Tracking within 30 s.
  A rider who withdraws keeps receiving pushes for a ride they already joined until they reconnect.
- **Location with the phone locked.** In the Android app live sharing (`LiveLocationService`) and recording
  (`RideRecordingService`) go on, each as a foreground service with its notification. Live positions are shared while
  the live page is the one open in the app. Browsers, iPhones included, stop the GPS with the screen; see docs/IOS.md.
- **Recorded rides.** An `IRideTape` writes the GPS readings on the phone (IndexedDB, or a file in the Android app),
  `RideMeter` adds them up, `RideBook` keeps the finished rides. Members (`ride_logs`) gets only their numbers: tracks,
  top speed and g-force stay on the phone, unless the rider puts them on a picture (`ride-picture.js`) and shares it. The leaderboard (opt-in, `Member.OnLeaderboard`) comes from Members, its club
  rides from Registrations. G-force and the smoothness score are on trial (derived from GPS speed and heading, see
  `RideForces`); once tuned on real bikes, the score could join the leaderboard. "New places" are counted by the
  phone, so they start over after signing out.
- **Map tiles.** OpenStreetMap's tile servers suit light use only; for a larger club, point `LiveMapOptions`
  at a tile provider or a self-hosted tile server.
- **SOS reach.** SOS goes out as push (app and website), to the in-app inbox and by e-mail. SMS to an
  emergency contact is the next channel (one `INotificationChannel`); emergency contacts would live in Members.
- **Push needs set-up per deployment.** The website needs a VAPID key pair, and the app needs a Firebase
  project (build settings in the app, a service account in Notifications). Without them, that platform
  shows "not set up" and everything else still works. The iPhone app needs an APNs key (docs/IOS.md).
- **FCM token rotation.** A rotated FCM token is re-registered the next time the app starts with the rider
  signed in; until then, pushes to the old token fail and the inbox and e-mail still deliver.
- **Account e-mails.** Identity queues them through its outbox; Notifications sends them straight to the account's
  address (never to the inbox, as the links carry one-time codes). Codes are 256-bit random, stored only as a
  SHA-256 hash, single-use, superseded by a newer one, 24 h (confirm) or 1 h (reset), and resent at most once a
  minute. "Forgot password" answers the same whether or not the address has an account.
- **Unconfirmed members are not blocked.** They see a reminder and can use everything. If the club wants it,
  ride registration can require a confirmed address (Identity would add an `email_verified` claim to the JWT).
- **A password change does not sign out other devices.** JWTs are stateless and last 8 hours. To end other
  sessions at once, add a security stamp claim that services check, or shorter tokens with refresh tokens.
- **Kubernetes manifests / Helm** once the club outgrows a single host.
