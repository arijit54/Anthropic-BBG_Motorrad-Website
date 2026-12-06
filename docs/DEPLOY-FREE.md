# Hosting BBG Motorrad for free

The whole system (website, gateway, six services, six databases, RabbitMQ) runs on **one free virtual
machine**. The design doesn't change: the services stay separate containers, talk REST over a private Docker
network, and use RabbitMQ for registrations and notifications only. They just share one machine.

| What | Free from | Notes |
|---|---|---|
| Server | Oracle Cloud *Always Free* Arm VM (Ampere A1) | Ubuntu, runs every container |
| Web address | [DuckDNS](https://www.duckdns.org) | e.g. `bbg-motorrad.duckdns.org` |
| HTTPS certificate | Let's Encrypt, through Caddy | fetched and renewed automatically |
| Website SOS alerts | Web Push | free, needs HTTPS (above) |
| App SOS alerts | Firebase Cloud Messaging | free |
| E-mail (optional) | a free SMTP plan, e.g. Brevo | without it, mails are only written to the log |
| Android app | an APK file you share | the Play Store has a one-time $25 fee |

**Total: $0 a month.**

## Read this first: what "free" costs you

- **Oracle asks for a credit or debit card** when you sign up, to check you are a real person. Always Free
  resources are not charged.
- **Arm machines are sometimes "out of capacity"** in popular regions. Try again later or try another
  availability domain. Your *home region* is chosen at sign-up and cannot be changed, so pick one near your
  riders.
- **The free Arm allowance has changed before.** For years it was 4 CPUs and 24 GB of memory; reports in 2026
  say Oracle cut it to 2 CPUs and 12 GB. Use whatever the console offers. All 16 containers together use
  about 1 GB of memory while running (building the images needs more for a while), so even 1 CPU with 6 GB
  is enough.
- **Oracle can reclaim idle free machines.** Its rules call a free VM idle when, over 7 days, its CPU use
  (95th percentile) stays under 20%. A club website is usually that quiet. Watch for Oracle's warning e-mail.
  Many users upgrade the account to *Pay As You Go* to stop reclamation: Always Free resources stay free
  after the upgrade. Set a budget alert of $1 when you do, so any accidental paid resource is noticed at once.
- **You are the administrator.** One server means no failover. If it goes down, the site is down until it is
  back. Updates and backups are yours to run; the scripts below make both one command.

## 1. Create the server

1. Sign up at [cloud.oracle.com](https://cloud.oracle.com) (Free Tier).
2. **Compute → Instances → Create instance**:
   - Image: **Canonical Ubuntu 24.04**.
   - Shape: **Ampere → VM.Standard.A1.Flex**, as many CPUs and as much memory as the free allowance shows
     (at least 1 CPU and 6 GB).
   - Networking: keep *Assign a public IPv4 address* on.
   - SSH keys: upload your public key (or let Oracle generate one and download it).
   - Boot volume: 100 GB is fine (200 GB of block storage is free in total).
3. Note the instance's **public IP address**.
4. **Open ports 80 and 443 in Oracle's network firewall**: open the instance's subnet → its *Security List* →
   *Add ingress rules*: source `0.0.0.0/0`, TCP, destination port `80`; and again for `443`.
   (Port 22 for SSH is already open.)

## 2. Get a free web address

1. Sign in at [duckdns.org](https://www.duckdns.org) and add a subdomain, e.g. `bbg-motorrad`.
2. Set its IP to the server's public IP and press *update ip*.

The address must point at the server **before** the first start, or the HTTPS certificate cannot be issued.

## 3. Prepare the server

```bash
ssh ubuntu@<public-ip>
git clone https://github.com/<you>/<repo>.git bbg && cd bbg
sudo deploy/server/install.sh
exit            # log out and back in once, so you can use docker without sudo
```

For a private repository, clone with a read-only fine-grained GitHub token (Settings → Developer settings →
Personal access tokens), or add the server's SSH key to the repository as a read-only *Deploy key*.

`install.sh` installs Docker, caps log sizes, adds swap, opens ports 80/443 in Ubuntu's own firewall
(Oracle's images block them) and schedules a nightly database backup.

## 4. Fill in the settings

```bash
cd bbg
cp .env.example .env
openssl rand -hex 32          # run once per secret and paste the output
nano .env
```

| Setting | Value |
|---|---|
| `JWT_SIGNING_KEY`, `POSTGRES_PASSWORD`, `RABBITMQ_PASSWORD`, the three `*_CLIENT_SECRET` | each a different `openssl rand -hex 32` |
| `ADMIN_EMAIL` | the e-mail you will sign up with; that account becomes the admin |
| `DOMAIN` | your DuckDNS name, e.g. `bbg-motorrad.duckdns.org` (no `https://`) |
| `ACME_EMAIL` | your e-mail, for certificate warnings |
| `WEBPUSH_PUBLIC_KEY`, `WEBPUSH_PRIVATE_KEY` | from `docker run --rm node:22-alpine npx -y web-push generate-vapid-keys` |
| `WEBPUSH_SUBJECT` | `mailto:` plus your e-mail |
| `FCM_PROJECT_ID`, `FCM_SERVICE_ACCOUNT_JSON` | for app alerts; see *SOS push alerts* in the README. Leave empty to start. |
| `EMAIL_PROVIDER` and `SMTP_*` | leave `Log` to start; see *E-mail* below |

Never commit `.env`.

## 5. Start it

```bash
deploy/server/compose.sh up -d --build
```

The first build takes 10–20 minutes on a small Arm machine. Then open `https://<your DOMAIN>`, sign up with
`ADMIN_EMAIL`, and you are the admin.

Check on it with:

```bash
deploy/server/compose.sh ps                  # every service should be "running"
deploy/server/compose.sh logs -f caddy       # certificate problems show here
deploy/server/compose.sh logs -f gateway
```

## The Android app

Build it against your address and share the APK (for example as a GitHub release asset or in the club's
group chat):

```bash
dotnet publish src/Mobile/BBG.Mobile/BBG.Mobile.csproj -c Release -f net10.0-android \
  -p:GatewayUrl=https://<your DOMAIN>/
```

Riders allow *Install unknown apps* once on their phone. Add the Firebase values (README, *SOS push alerts*)
when you want SOS alerts in the app.

## E-mail

With `EMAIL_PROVIDER=Log`, sign-up and ride e-mails are only written to the Notifications log; everything else
works. For real e-mail, take a free SMTP plan (Brevo's free plan sends up to 300 mails a day) and set:

```
EMAIL_PROVIDER=Smtp
EMAIL_FROM=the sender address you verified with the provider
SMTP_HOST=smtp-relay.brevo.com
SMTP_PORT=587
SMTP_USERNAME=...
SMTP_PASSWORD=...
```

Then `deploy/server/compose.sh up -d`.

## Updating

```bash
deploy/server/update.sh
```

It pulls the latest code, rebuilds what changed and restarts it. Data is kept; each service applies its own
database migrations when it starts.

## Backups

`install.sh` runs `deploy/server/backup.sh` every night at 03:15. It writes one file per service database to
`~/bbg-backups` and keeps 14 days. Copy that folder off the server now and then (for example with `scp`), since
a backup on the same disk does not survive losing the server.

Restore one database (Rides as the example):

```bash
deploy/server/compose.sh stop rides-api
deploy/server/compose.sh exec -T rides-db pg_restore -U bbg -d rides --clean --if-exists < ~/bbg-backups/rides-<date>.dump
deploy/server/compose.sh start rides-api
```

## What is reachable from the internet

Only Caddy, on ports 80 and 443. It sends `/api/…` (including the live-map connection) to the gateway and
everything else to the website. The databases, RabbitMQ, the six services and the gateway publish no ports,
and the gateway still has no route to any service's `/internal/…` endpoints. The gateway believes the visitor
address Caddy passes on (for rate limiting) only because the request comes from Caddy's own network.

## Troubleshooting

| Symptom | Likely cause |
|---|---|
| Browser can't connect at all | Port 80/443 rule missing in Oracle's Security List (step 1.4), or `install.sh` not run |
| Caddy log says the certificate failed | DuckDNS doesn't point at the server's IP yet, or port 80 is blocked |
| Location sharing or alerts unavailable | The site was opened over `http://`; both need `https://` |
| A service keeps restarting | `deploy/server/compose.sh logs <service>`; usually a missing value in `.env` |
| Oracle e-mail about an idle instance | See *Read this first* above |

## Why not another free host?

- **Render, Koyeb and similar free plans** put free apps to sleep after a few minutes without traffic; waking up
  takes up to a minute, which is too slow for SOS. Render's free database is deleted after 30 days, and its
  private services (which our six services are) have no free plan.
- **Google Cloud's free VM** (e2-micro) has 1 GB of memory, not enough for 15 containers.
- **Spreading the parts over several free plans** (a free Postgres here, a free RabbitMQ there) means seven or
  more accounts, each with its own limits and sleep rules, and a slower system because every call crosses the
  internet.

When the club outgrows the free server, the same files run unchanged on any paid VM.
