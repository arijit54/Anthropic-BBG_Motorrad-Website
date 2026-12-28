# Putting BBG Motorrad online with Render's free plan

> Moving to Azure? See [DEPLOY-AZURE.md](DEPLOY-AZURE.md). It keeps the same Neon database and CloudAMQP broker.

This puts the website online at `https://bbgmotorrad.onrender.com` (and at your own domain, see
*Your own domain*) so you can share it with friends. It
costs nothing and needs no credit card or computer: every step works in a phone browser.

Three free services do the work:

| Service | What it runs | Free plan |
|---|---|---|
| [Render](https://render.com) | the website, the gateway and the eight services | free web services and a free static site |
| [Neon](https://neon.tech) | the PostgreSQL database | 1 GB per project, no expiry, no card |
| [CloudAMQP](https://www.cloudamqp.com) | the message broker (registrations and notifications) | free shared plan |

The design doesn't change. Every service is still deployed on its own, the services still talk to each other
over REST, and the broker still carries only registrations and notifications.

## What to expect from free

- **Services sleep.** Render stops a free service after 15 minutes without visitors. The first visit after a
  quiet spell takes **about 1–2 minutes** while everything wakes; keep the page open. After that the site is
  quick, and it stays awake while people use it: the gateway wakes all the services together.
- **SOS works, with a caveat.** While the site is being used, an SOS reaches everyone immediately. If the site
  has been idle, the SOS is stored safely and goes out once the services are awake again, which can take a
  couple of minutes. Fine for trying the app with friends; not something to rely on in an emergency yet.
- **750 free hours a month.** Render counts hours per running service, so with all 9 web services (the gateway
  and 8 services; the website itself is free) awake the hours go about 9 times as fast: roughly 80 hours of
  actual use a month (around 2.5 hours a day). If they run
  out, Render pauses the services until the next month.
- **One shared database.** All services use one Neon database, each in its own schema with its own tables and
  migrations. (On a real server each service gets its own database server; see `docs/DEPLOY-FREE.md`.)
- **Photos live in the database.** Gallery photos, bike photos, gear photos and ride posters are stored in Neon, about
  0.5 MB each (a phone-size and a large copy, prepared in the browser before upload). Neon's free plan holds
  0.5 GB, so roughly 800 photos alongside the rest of the data. Watch **Storage** in the Neon console; when it
  gets close, remove old photos in the gallery or move to a paid plan.
- **Service addresses are public.** Render's free services can't receive private traffic, so the services
  call each other over HTTPS. Their `/internal` endpoints still require a service token, so outsiders can't
  use them.

## Step 1: the database (Neon), about 3 minutes

1. Open [neon.tech](https://neon.tech) and sign up (*Continue with Google* or GitHub).
2. Create a project: name `bbg-motorrad`, Postgres version as offered, region **AWS Asia Pacific (Singapore)**.
3. On the project dashboard, press **Connect**. Turn **Connection pooling off** and tap the **eye icon** so
   the real password shows (it starts with `npg_`; copied while hidden, it is just `********`). Then copy only
   the connection string itself (not the `.env` snippet with `DATABASE_URL=` lines). It looks like
   `postgresql://neondb_owner:...@ep-something.ap-southeast-1.aws.neon.tech/neondb?sslmode=require`.
   Keep it somewhere safe for step 3; it is a password.

## Step 2: the message broker (CloudAMQP), about 3 minutes

1. Open [cloudamqp.com](https://www.cloudamqp.com) and sign up.
2. **Create new instance**: any name (e.g. `bbg-motorrad`), the **free** plan (a "Lemur" or "Lemming"
   plan; either works), region **AWS ap-southeast-1 (Singapore)** or **ap-south-1 (Mumbai)**.
3. Open the instance and copy the **AMQP URL**. It starts with `amqps://`. Also a password.

## Step 3: the shared secrets (Render), about 3 minutes

1. Open [render.com](https://render.com) and sign up **with GitHub**, so Render can see the repository.
2. In the dashboard, open **Environment Groups → New Environment Group**.
3. Name it exactly **`bbgmotorrad-secrets`** and add these three variables:

   | Key | Value |
   |---|---|
   | `DATABASE_URL` | the Neon connection string from step 1 |
   | `RabbitMq__Uri` | the CloudAMQP AMQP URL from step 2 |
   | `Bootstrap__AdminEmails__0` | the e-mail you'll sign up with; that account becomes the ride captain (admin) |

4. Save.

## Step 4: everything else (Render Blueprint), 5 minutes plus about 30 minutes of building

1. In the dashboard, **New → Blueprint**.
2. Pick the repository **Anthropic-BBG_Motorrad-Website** and the branch **`main`**.
3. Render reads `render.yaml` and lists `bbgmotorrad` (the website), `bbgmotorrad-gateway`,
   the eight `bbgmotorrad-…` services and the group `bbgmotorrad-shared`. Press **Apply**.
4. Render builds everything. The first build takes roughly 20–40 minutes; each service shows **Live** when done.
   Render generates the remaining secrets itself (the sign-in key and the services' own passwords).

**Check the addresses.** Open each service and look at its address under the name. They must be exactly
`https://bbgmotorrad.onrender.com` (website) and `https://bbgmotorrad-<name>.onrender.com` (the others). If
Render added extra letters to any of them (because someone else already uses that name), the services won't
find each other: the prefix in `render.yaml` needs changing to one of your own.

## Step 5: use it

1. Open **https://bbgmotorrad.onrender.com** on your phone. The first time, give it a minute or two.
2. Sign up with the e-mail you put in `Bootstrap__AdminEmails__0`; you're the ride captain and can plan rides.
3. Share the address with your friends. In Chrome, **⋮ → Add to Home screen** puts it on the phone like an app.

## Your own domain (bbgmotorrad.com)

`render.yaml` already asks Render for these addresses:

| Address | Goes to |
|---|---|
| `bbgmotorrad.com` | the website (`www.bbgmotorrad.com` redirects to it) |
| `api.bbgmotorrad.com` | the gateway, for the Android app |

The website keeps calling the gateway at `bbgmotorrad-gateway.onrender.com`, so it works on the new domain
as soon as the domain itself is connected. All that's left is pointing the domain at Render, in GoDaddy:

1. In Render, open **bbgmotorrad** → **Settings → Custom Domains**. It lists `bbgmotorrad.com` and
   `www.bbgmotorrad.com` with the records it expects. Use the values shown there if they differ from below.
2. In GoDaddy, open **My Products → bbgmotorrad.com → DNS** (*Manage DNS*), and set:

   | Type | Name | Value | Notes |
   |---|---|---|---|
   | A | `@` | `216.24.57.1` | edit GoDaddy's existing `@` record (often "Parked"); there must be only one `A @` |
   | CNAME | `www` | `bbgmotorrad.onrender.com` | edit the existing `www` record, which points to `@` |
   | CNAME | `api` | `bbgmotorrad-gateway.onrender.com` | add it |

   Delete any **AAAA** record for `@`; Render uses IPv4 only and a leftover AAAA record breaks it.
3. Back in Render, press **Verify** next to each domain (on `bbgmotorrad` for the first two, on
   `bbgmotorrad-gateway` for `api`). DNS changes take from a few minutes to a few hours; Render then issues the
   HTTPS certificates by itself.

When `https://bbgmotorrad.com` opens the site, share that address. The `onrender.com` addresses keep working.

## Planning rides on the map

Nothing to set up. When you plan or edit a ride, you put its start, stops and finish on the map, and the Rides
service measures the distance along the roads using OpenStreetMap's free route and place servers. Place
search keeps to India (`Maps__CountryCodes` on `bbgmotorrad-rides`). If the route server is busy, the
distance is a straight-line estimate and the planner says so; save again later for the road distance.

## Updating

Every push to the branch makes Render rebuild only the parts that changed (the `buildFilter` sections in
`render.yaml`), and each service applies its own database changes when it starts.

## Contact details and WhatsApp

The About page's contact section and the footer show the club's WhatsApp, e-mail, phone and social pages.
Each is optional; anything left empty is simply not shown. In the Render Dashboard open the **bbgmotorrad**
static site, then **Environment**, add any of these, and choose **Manual Deploy → Deploy latest commit**:

| Variable | Example | Shown as |
|---|---|---|
| `CLUB_WHATSAPP` | `+91 98300 12345` (international form) or a group invite link `https://chat.whatsapp.com/...` | "Chat with us on WhatsApp" button on the About page, plus a footer link. A number also gets the topic buttons, which open the chat with a message already typed |
| `CLUB_EMAIL` | `hello@bbgmotorrad.com` | "Email us" button in the About page contact section (opens a new e-mail with a subject filled in), plus the footer. Without a WhatsApp number it becomes the main contact button |
| `CLUB_PHONE` | `+91 98300 12345` | Phone link |
| `CLUB_INSTAGRAM`, `CLUB_FACEBOOK`, `CLUB_YOUTUBE` | full page links | Footer icons |

These are public on the website, so use the club's number, not a personal one, unless that is intended.

## Optional: SOS alerts on phones (Web Push)

Push alerts need a VAPID key pair: run `bash deploy/generate-vapid-keys.sh` on your own computer (it needs only
`openssl`, built into macOS). These keys also deliver SOS alerts to iPhones using the Home Screen app (docs/IOS.md). Add `Push__WebPush__PublicKey`, `Push__WebPush__PrivateKey` and
`Push__WebPush__Subject` (`mailto:` plus your e-mail) to `bbgmotorrad-secrets`, then redeploy
`bbgmotorrad-notifications`. Without them everything else works, and alerts still show in the site's inbox.

## Sending e-mail (sign-up confirmation, password reset)

The site can e-mail new members a link to confirm their address, and offer "Forgot password?" on the sign-in
page. Both are **switched off** until e-mail is set up, so members are never promised an e-mail that doesn't
come. Changing the password from the profile works either way.

To send real e-mail, take a free SMTP plan (Brevo's free plan sends up to 300 mails a day; verify the sender
address it asks for), then in Render open **bbgmotorrad-notifications → Environment** and set:

| Key | Value |
|---|---|
| `Email__Provider` | `Smtp` |
| `Email__SmtpHost` | e.g. `smtp-relay.brevo.com` |
| `Email__SmtpPort` | `587` |
| `Email__SmtpUserName` | the SMTP login the provider shows |
| `Email__SmtpPassword` | the SMTP key (a secret: only here) |
| `Email__FromAddress` | the sender address you verified, e.g. `rides@bbgmotorrad.com` |

Save; the service restarts. Then switch the e-mail pages on: open **bbgmotorrad → Environment**, add
`ACCOUNT_EMAILS` = `true`, save, and press **Manual Deploy → Deploy latest commit**. For the Android app, build it
with `-p:AccountEmails=true`.

Links in the e-mails open `https://bbgmotorrad.onrender.com` (set by
`AccountLinks__WebsiteUrl` on `bbgmotorrad-identity` in `render.yaml`; change it there once your own domain works).

## Troubleshooting

| Symptom | Likely cause |
|---|---|
| Page loads but sign-in spins for a long time | Services are waking; wait 1–2 minutes and try again |
| "Waking up the club's servers" note, or "still waking up" message | Services were asleep or redeploying (every push to `main` redeploys them). Pages wait up to about 2½ minutes on their own; if the message stays, reload in a minute |
| A service fails to deploy with a database error | `DATABASE_URL` missing or mistyped in `bbgmotorrad-secrets` |
| Log says "password authentication failed" or "hidden password" | The password was copied as `********`; reveal it in Neon and copy again |
| Registrations stay "Pending" | `RabbitMq__Uri` missing or wrong; check the `bbgmotorrad-rides` logs |
| Everything stopped near the end of the month | The 750 free hours ran out; they reset on the 1st |
| No "Forgot password?" link, no confirmation reminder | `ACCOUNT_EMAILS` isn't `true` on `bbgmotorrad` (see *Sending e-mail*) |
| No confirmation or reset e-mail arrives | E-mail isn't set up yet (see *Sending e-mail*): the mail is in the `bbgmotorrad-notifications` log. Otherwise check spam, and that `Email__FromAddress` is verified with the provider |
| Blueprint says the group `bbgmotorrad-secrets` doesn't exist | Create it first (step 3), with that exact name |

When the club wants a site that never sleeps, the same code runs on one small server: see
`docs/DEPLOY-FREE.md`.
