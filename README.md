# BBG Motorrad

Website and Android/iOS app for the **BBG Motorrad** motorcycle riding community: plan rides,
register for them, manage your rider profile and garage, and get notified.

Built in **C# / .NET 10 (LTS)** as **microservices**. Each service has its own database. Services talk to
each other over **REST**, and use a **message broker (RabbitMQ) only for ride registrations and notifications**.
Inside each service, the code follows **SOLID** and Clean Architecture.

➡️ **Read [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md)** for the design, patterns and rules.
➡️ **Read [docs/design/DESIGN-SYSTEM.md](docs/design/DESIGN-SYSTEM.md)** for the UI design system and where it lives in the code.

## Repository layout

```
src/
  BuildingBlocks/        cross-cutting plumbing only (no business logic)
    BBG.BuildingBlocks.Common                     Result/Error, CQRS handler abstractions
    BBG.BuildingBlocks.Web                        JWT auth, problem details, health, endpoint modules
    BBG.BuildingBlocks.Http                       resilient, authenticated service-to-service REST clients
    BBG.BuildingBlocks.Messaging.Abstractions     integration events, outbox port, handler interface
    BBG.BuildingBlocks.Messaging.RabbitMQ         broker adapter (publisher, consumer, DLQ)
    BBG.BuildingBlocks.Messaging.Outbox.EntityFrameworkCore   transactional outbox
  Contracts/BBG.Contracts   integration-event schemas (the published language between services)
  Services/
    Identity/       accounts, login, JWT and machine tokens
    Members/        rider profiles, garage and the public rider showcase
    Rides/          rides, seat capacity and ride posters
    Registrations/  ride registrations (saga participant)
    Notifications/  in-app inbox and e-mail
    Tracking/       live ride tracking (REST + SignalR) and SOS
    Community/      gallery photos and brotherhood stories
    Gear/           gear exchange: riders list gear for rent or sale, captains approve, riders show interest
      each = <Svc>.Domain / .Application / .Infrastructure / .Api
  Gateway/BBG.Gateway        YARP API gateway (the only public entry point)
  Web/
    BBG.Web.UI      Razor class library: pages, styles + API clients (shared by website and app)
    BBG.Web         Blazor WebAssembly host (the website)
  Mobile/
    BBG.Mobile      .NET MAUI Blazor Hybrid app (Android and iPhone/iPad)
tests/
  BBG.<Service>.UnitTests    domain and use-case tests
  BBG.Web.UI.UnitTests       live-map state, position sharing, rider handles, contact links, waking services
  BBG.ArchitectureTests      enforces service boundaries and layering
deploy/                      Dockerfiles, nginx config, website build, Azure (deploy/azure/)
tools/photos/prepare.sh      turns a club photo into the site's photo-slot files (see "Club photos")
docker-compose.yml           everything, with one PostgreSQL per service
```

## Run it

### Everything in Docker

```bash
cp .env.example .env     # then change every value
docker compose up --build
```

- Website: http://localhost:5200
- API gateway: http://localhost:5100
- RabbitMQ management: http://localhost:15672 (user `bbg`, password from `.env`)

The account whose e-mail matches `ADMIN_EMAIL` becomes a ride captain (admin) when it signs up,
and can plan and cancel rides.

Sign-up e-mails a link to confirm the address; "Forgot password?" e-mails a reset link (Profile → Account &
security changes the password). The website and app only show these once switched on (`ACCOUNT_EMAILS=true` for
the website build, `-p:AccountEmails=true` for the app); see *Sending e-mail* in docs/DEPLOY-RENDER.md. With `EMAIL_PROVIDER=Log`, the default, these e-mails are written to the log
instead of sent: `docker compose logs notifications-api` shows them with their links. Links open `WEBSITE_URL`.

### Put it online for free

- **Azure:** [docs/DEPLOY-AZURE.md](docs/DEPLOY-AZURE.md) runs each service as its own Azure Container App
  (only the gateway is public) and the website as a free Static Web App, deployed by the `Azure` workflow on
  every push to `main` (`deploy/azure/`), with Azure Database for PostgreSQL and Azure Service Bus as the
  database and broker. Idle services stop and start again in seconds. About 10 US dollars a month in the first
  year (the broker), more once the database's free year ends.
- **No card, no computer:** [docs/DEPLOY-RENDER.md](docs/DEPLOY-RENDER.md) uses Render's free plan
  (`render.yaml`) with a free Neon database and a free CloudAMQP broker, all set up from a phone browser.
  Services sleep when idle, so the first visit after a quiet spell takes a minute or two.
- **Always on:** [docs/DEPLOY-FREE.md](docs/DEPLOY-FREE.md) runs the whole system on one free Oracle Cloud VM,
  with a free DuckDNS address and an automatic HTTPS certificate (`deploy/server/`). Oracle asks for a card
  to verify sign-up.

Either way the site is served over HTTPS, which browsers need for location sharing and SOS alerts.

### From your IDE (debugging)

Start only the infrastructure in Docker, then run the services with their `Development` launch profiles
(ports 5101–5108, gateway 5100, website 5200):

```bash
docker compose up -d identity-db members-db rides-db registrations-db notifications-db tracking-db community-db gear-db rabbitmq
dotnet run --project src/Services/Identity/BBG.Identity.Api
dotnet run --project src/Services/Members/BBG.Members.Api
dotnet run --project src/Services/Rides/BBG.Rides.Api
dotnet run --project src/Services/Registrations/BBG.Registrations.Api
dotnet run --project src/Services/Notifications/BBG.Notifications.Api
dotnet run --project src/Services/Tracking/BBG.Tracking.Api
dotnet run --project src/Services/Community/BBG.Community.Api
dotnet run --project src/Services/Gear/BBG.Gear.Api
dotnet run --project src/Gateway/BBG.Gateway
dotnet run --project src/Web/BBG.Web
```

Development settings (`appsettings.Development.json`) contain **development-only** secrets and run
database migrations on startup. To make yourself a captain locally, set `Bootstrap__AdminEmails__0=<your e-mail>`
for the Identity service before signing up.

Each service has Swagger UI at `/swagger` in Development.

### Mobile app

The app shows the same pages as the website inside a native shell, and stores the
sign-in token in the device keystore. It has its own solution, because it needs the MAUI workload:

```bash
dotnet workload install maui-android     # once; also install the Android SDK (e.g. via Android Studio)
dotnet build src/Mobile/BBG.Mobile -f net10.0-android -t:Run   # runs on a connected device/emulator
```

The live ride map asks for location permission the first time a rider shares their position or
raises an SOS.

Debug builds call the gateway at `http://10.0.2.2:5100/`, which is your machine as seen from the Android
emulator. For a real phone or a release build, pass the gateway's public HTTPS address:
`-p:GatewayUrl=https://api.your-domain/`. CI builds the Android app on every push, and the iPhone app
on a Mac whenever the app or its pages change on `main`.

**Sharing the app for free:** see [docs/ANDROID-APK.md](docs/ANDROID-APK.md): the *android-apk* workflow
publishes a signed APK on GitHub Releases, riders download it from the website's `/app` page, and the app tells
them when a new version is out.

**Google Play:** see [docs/PLAY-STORE.md](docs/PLAY-STORE.md): the upload key, the *android-release*
workflow that builds the signed App Bundle and uploads it, the store listing and the Data safety answers.

**iPhone and iPad:** riders add the website to their Home Screen (free, full screen, SOS alerts from iOS 16.4);
see [docs/IOS.md](docs/IOS.md), which also covers the native app for later (Apple Developer Program, TestFlight
from GitHub Actions).

### Offline map and trail mode

Riders download a detailed map along a ride's route and ride by it without signal: position, distance to the next stop, a warning when off the route, and a recorded track to find the way back. Switching the map on: [docs/OFFLINE-MAP.md](docs/OFFLINE-MAP.md).

### SOS push alerts

Riders turn alerts on per device (Profile → *SOS alerts on this device*, or the prompt on the live map).
Development needs nothing more: the website uses the development VAPID key in
`appsettings.Development.json`, and app (FCM) pushes are written to the Notifications log. For a deployment:

1. **Website (Web Push).** Generate a VAPID key pair once, e.g. `npx web-push generate-vapid-keys`.
   Put it in `WEBPUSH_PUBLIC_KEY` / `WEBPUSH_PRIVATE_KEY` (see `.env.example`). Web Push needs HTTPS.
   No Node.js? `bash deploy/generate-vapid-keys.sh` makes the same pair with `openssl`.
2. **App (Firebase).** Create a Firebase project and add an Android app with id `com.bbgmotorrad.app`.
   Build the app with the four client values from the `google-services.json` it gives you:
   `-p:FirebaseProjectId=… -p:FirebaseAppId=… -p:FirebaseApiKey=… -p:FirebaseSenderId=…`.
   For the server, create a service account key with the *Firebase Cloud Messaging API Admin* role and
   set `FCM_PROJECT_ID` and `FCM_SERVICE_ACCOUNT_JSON`.
3. **iPhone app (Apple).** No Firebase: the server sends straight to Apple with an APNs key
   (`Push__Apns__KeyId`, `Push__Apns__TeamId`, `Push__Apns__PrivateKey`). See [docs/IOS.md](docs/IOS.md).

### Ride routes

Captains plan a ride by putting its stops on a map (*Plan a ride*, or *Edit ride & route* on a ride's page).
The Rides service measures the route through every stop along the roads with [OSRM](https://project-osrm.org)
(the public demo server first, then FOSSGIS's free OSRM server, then FOSSGIS's [Valhalla](https://valhalla.github.io/valhalla/)
server: free public routers are often busy, so one turning a request away doesn't mean straight lines)
and finds places with [Photon](https://photon.komoot.io) (forgiving of partial and misspelt names) and
[Nominatim](https://nominatim.org) together; all default to OpenStreetMap's free public servers, which suit a
club planning a few rides. For a place OpenStreetMap doesn't know, the captain pastes a **Google Maps link**
(*Share → Copy link*, short `maps.app.goo.gl` links included) or **coordinates** into the search box; the
service follows short links through Google's own hosts only. When the router can't be reached the distance is measured
in straight lines between the stops, and the planner says so. Settings (`Maps__…` on the Rides service):

| Setting | Default |
|---|---|
| `Maps__OsrmBaseUrl` | `https://router.project-osrm.org/` |
| `Maps__OsrmFallbackBaseUrls` | `https://routing.openstreetmap.de/routed-car/` (comma-separated, tried in turn) |
| `Maps__ValhallaBaseUrl` | `https://valhalla1.openstreetmap.de/` (tried last; all three empty: straight lines only) |
| `Maps__NominatimBaseUrl` | `https://nominatim.openstreetmap.org/` (empty: no name search; links, coordinates and tapping the map still work) |
| `Maps__PhotonBaseUrl` | `https://photon.komoot.io/` (empty: Nominatim only) |
| `Maps__CountryCodes` | none; e.g. `in` keeps place search to India |

Riders holding seats are told when a captain changes a ride's time, route or name.

Captains remove a rider under *Manage riders* in the account menu. It erases the rider from every service, like
deleting one's own account; captains can't be removed there.

### Tests

```bash
dotnet test BBGMotorrad.sln
```

### Club photos

The site's large picture areas ("photo slots": `hero`, `about`, `live`, `community`, `membership`, `gallery`,
`expeditions`) show designed mountain artwork until the club's own photos are added:

```bash
tools/photos/prepare.sh ~/Pictures/sikkim-dawn.jpg hero   # writes wwwroot/photos/hero-{640,1280,1920}.{webp,jpg}
```

then add one line for the slot in `src/Web/BBG.Web.UI/SitePhotos.cs` with a description for screen readers.
Photos are resized, compressed and stripped of GPS and other metadata. Riders' own photos go through the
gallery instead (Community → Gallery → Share a photo).

### Database migrations

```bash
dotnet tool restore
dotnet ef migrations add <Name> \
  -p src/Services/Rides/BBG.Rides.Infrastructure \
  -s src/Services/Rides/BBG.Rides.Api \
  -o Persistence/Migrations
```

## Roadmap

- 📱 Publish the app: free APK from GitHub Releases (docs/ANDROID-APK.md) and the iPhone Home Screen app (docs/IOS.md) now; Google Play (docs/PLAY-STORE.md) and the App Store after TestFlight (docs/IOS.md) later
- 🖼️ Photos in object storage (S3/R2) instead of the database, once the gallery outgrows Neon's free 0.5 GB
- 🔔 SMS (emergency contact) and WhatsApp notification channels (new `INotificationChannel` implementations)
- 🔭 OpenTelemetry tracing and central logging
- 🔐 Asymmetric JWT signing (JWKS); secrets in a vault
- ☸️ Kubernetes / Helm deployment
