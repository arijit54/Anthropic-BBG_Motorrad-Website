# Publishing the Android app on Google Play

The app riders already use as an APK goes on Google Play from GitHub: the **android-release** workflow builds
a signed App Bundle (`.aab`, the only format Play accepts) and uploads it to a Play track. Everything the
store asks for is in the repository:

| Play asks for | Where it is |
|---|---|
| App Bundle, signed with your upload key | `.github/workflows/android-release.yml` (Actions → **android-release** → Run workflow) |
| Privacy policy URL | `https://bbgmotorrad.onrender.com/privacy` |
| Account deletion URL | `https://bbgmotorrad.onrender.com/delete-account` (also in the app: Profile → Account & security → Delete) |
| App icon, 512 × 512 | `store/google-play/icon-512.png` |
| Feature graphic, 1024 × 500 | `store/google-play/feature-graphic.png` |
| Phone screenshots | `store/google-play/screenshots/` |
| Listing texts | below, ready to paste |

Change `bbgmotorrad.onrender.com` to your own domain once it works.

## 1. Google Play developer account (once)

Sign up at [play.google.com/console](https://play.google.com/console): a one-time fee of 25 USD and an ID check,
which can take a few days.

- **Personal account:** Google requires a **closed test with at least 12 testers for 14 days in a row** before
  the app can go to production. The club's riders are the testers (step 6).
- **Organisation account:** no such test, but it needs a D-U-N-S number for the club.

## 2. Your upload key (once, on your own computer)

If you already publish the APK on GitHub Releases (docs/ANDROID-APK.md), its key and secrets work here too: skip
to step 4.

The app is signed with a key only you hold. Create it with the JDK's `keytool` (Android Studio includes one):

```bash
keytool -genkeypair -v -keystore bbg-upload.keystore -alias bbg-upload \
  -keyalg RSA -keysize 2048 -validity 10000
```

Choose a strong password and keep **the file and the password in a password manager**. With *Play App
Signing* (the default for new apps) Google holds the key that signs what riders install; this one only proves
uploads come from you, and Google can reset it if it is ever lost.

## 3. GitHub secrets (once)

GitHub → the repository → Settings → Secrets and variables → Actions → **New repository secret**:

| Secret | Value |
|---|---|
| `ANDROID_KEYSTORE_BASE64` | the keystore as base64: `base64 -w0 bbg-upload.keystore` (macOS: `base64 -i bbg-upload.keystore`) |
| `ANDROID_KEYSTORE_PASSWORD` | the keystore password |
| `ANDROID_KEY_ALIAS` | `bbg-upload` |
| `PLAY_SERVICE_ACCOUNT_JSON` | added in step 5 |

Optional repository **variables** (same page, *Variables* tab), all public values:
`GATEWAY_URL` (default `https://bbgmotorrad-gateway.onrender.com/`), `ACCOUNT_EMAILS` (`true` once e-mail is
set up), and `FIREBASE_PROJECT_ID`, `FIREBASE_APP_ID`, `FIREBASE_API_KEY`, `FIREBASE_SENDER_ID` for SOS
alerts (from `google-services.json`, see the README).

## 4. Create the app and upload the first bundle by hand

1. Play Console → **Create app**: name *BBG Motorrad*, default language English (India), **App**, **Free**.
2. GitHub → Actions → **android-release** → *Run workflow*, with **Upload to Google Play** unticked. When it
   finishes, download the `BBG-Motorrad-aab-…` artifact from the run's page and unzip it.
3. Play Console → Testing → **Internal testing** → Create new release → upload the `.aab` → Save → Review →
   Start rollout. (Google only lets the API upload once the first bundle has gone in by hand.)

Riders who installed the APK by hand need to **uninstall it once** before installing from Play: the two are
signed with different keys.

## 5. Let GitHub upload (once)

1. In [Google Cloud Console](https://console.cloud.google.com) create a project (e.g. *bbg-play*), enable the
   **Google Play Android Developer API**, then IAM & Admin → Service accounts → **Create**. Open it → Keys →
   Add key → JSON. Paste the whole file into the `PLAY_SERVICE_ACCOUNT_JSON` secret, then delete the file.
2. Play Console → **Users and permissions** → Invite new users → the service account's e-mail → App
   permissions: *BBG Motorrad* → tick **Release to testing tracks** (and *Release to production* if you
   want GitHub to publish to production) → Invite.

From then on: Actions → **android-release** → Run workflow → choose the track. Each run gets the next version
code by itself; set **version** (what riders see, e.g. `1.1`) when there is something new. Keep **status**
at `draft` until Google has reviewed the app once, then use `completed` to roll out straight away.

## 6. Store listing and app content

Play Console → **Grow → Store presence → Main store listing**:

- **App name:** BBG Motorrad
- **Short description** (80 characters):
  `Rides, live ride map and SOS alerts for the BBG MOTORRAD riding brotherhood.`
- **Full description:**

  > BBG MOTORRAD is a motorcycle riding brotherhood from Kolkata. The club's app keeps every ride in one place:
  >
  > • **Expeditions:** see upcoming rides, their routes and stops, and register for a seat (or join the waitlist).
  > • **Live ride map:** on the day, share your position with your group while the app is open, and see where everyone is.
  > • **SOS:** raise an alert in one tap. The ride captains and your group get it straight away, with your location.
  > • **Who's riding:** see the riders on your ride; captains can call or WhatsApp everyone registered.
  > • **Riders and garages:** member profiles with the motorcycles they ride.
  > • **Gallery and stories:** photos and ride stories from the brotherhood.
  > • **Gear exchange:** rent or sell helmets, jackets and luggage to other riders. Every listing is checked by a ride captain.
  >
  > The app is for club members: join in the app, fill in your rider profile, and ride.
  >
  > Adventure. Brotherhood. Freedom.

- **Graphics:** the icon, feature graphic and phone screenshots from `store/google-play/`.
- **Category:** Maps & Navigation (or Lifestyle) · **Contact e-mail:** the club's address · **Website:** the club's site.

Play Console → **Policy and programs → App content**:

| Section | Answer |
|---|---|
| Privacy policy | `https://bbgmotorrad.onrender.com/privacy` |
| Ads | No ads |
| App access | *All or some functionality is restricted*: add a test member account (an e-mail and password you create for Google's reviewers), with the note "Sign in with these details. Rides, live map and gear are for members." |
| Content rating | Fill in the questionnaire: no violence, no user-to-user chat, users can share photos and their location with other members. Expect *Everyone* / *PEGI 3*. |
| Target audience | 18 and over |
| News app | No |
| Data safety | see below |
| Government app / Financial features / Health | No / None / No |

### Data safety answers

Collected: **yes**. Shared with third parties: **no** (the hosting and push services are *service providers*,
which Google does not count as sharing). Encrypted in transit: **yes**. Users can ask for deletion: **yes**,
with the URL `https://bbgmotorrad.onrender.com/delete-account`.

| Data type | Collected | Optional? | Purpose |
|---|---|---|---|
| Location → Precise location | Yes | Optional (only when sharing on a live ride or raising an SOS; recorded routes stay on the phone) | App functionality |
| Personal info → Name | Yes | Required | App functionality, Account management |
| Personal info → E-mail address | Yes | Required | Account management |
| Personal info → Phone number | Yes | Required for rides | App functionality |
| Personal info → Other info (city, bio) | Yes | Optional | App functionality |
| Photos and videos → Photos | Yes | Optional | App functionality |
| App activity → Other user-generated content (stories, gear listings, messages to gear owners) | Yes | Optional | App functionality |
| Device or other IDs (push token) | Yes | Optional (SOS alerts) | App functionality |

Not collected: financial info, health, contacts, messages (SMS/e-mail), web history, app usage analytics,
crash logs, advertising IDs.

### The closed test (personal accounts)

Play Console → Testing → **Closed testing** → create a track, add testers by e-mail (a Google Group of club
riders is easiest), and run **android-release** with track `alpha`. Testers open the opt-in link, install from
Play, and keep the app installed. After 14 days with at least 12 testers, Play Console → Dashboard → **Apply for
production**. Google reviews the app (usually a few days), then run the workflow with track `production`.

## What the build sets

- **Version code:** minutes since 1 January 2026 when the build ran, the same scheme as the GitHub Releases APKs,
  so it always goes up. Play refuses a code it has already seen; a rerun gets a new one.
- **Target SDK:** Android 16 (API 36), from .NET 10. Play requires the latest or the one before.
- **Permissions:** internet, notifications, and location while the app is open or while the rider records a ride: a
  foreground service of type *location*, started by tapping **Start ride** (no background location permission).
  Play Console asks for a declaration for it: App content → **Foreground service permissions** → *Location* →
  user-initiated, "records the rider's own route until they tap Finish", with a short screen recording.
