# Sharing the Android app for free (no Play Store)

The app is published as a signed APK on this repository's **GitHub Releases**, which cost nothing and need no
store account. Riders get it from the website:

- **`https://bbgmotorrad.onrender.com/app`**: the link to share (WhatsApp, posters). On a phone it shows a
  *Download for Android* button and the install steps; on a computer, a QR code to scan with the phone.
- The download itself is always the newest release:
  `https://github.com/arijit54/Anthropic-BBG_Motorrad-Website/releases/latest/download/BBG-Motorrad.apk`
- The app checks for a newer release each time it starts and shows **"BBG Motorrad 1.x is out · Download the
  update"** at the bottom of the screen. Installing over the old version keeps the rider signed in.

Every release must be signed with **the same key**, otherwise Android refuses to install it as an update. So the
key is created once and kept safe, and GitHub signs every build with it.

## 1. Create the signing key (once, on your own computer)

**On a Mac (no Java needed):** open *Terminal* and run these one at a time:

```bash
cd ~/Desktop
openssl req -x509 -newkey rsa:2048 -nodes -keyout bbg-key.pem -out bbg-cert.pem -days 10000 -subj "/CN=BBG Motorrad/O=BBG Motorrad/C=IN"
openssl pkcs12 -export -inkey bbg-key.pem -in bbg-cert.pem -name bbg -out bbg-release.keystore
rm bbg-key.pem bbg-cert.pem
```

The second command asks for an *Export Password* twice: that is the keystore password (nothing shows while you
type). The result is `bbg-release.keystore` on the Desktop, with the alias `bbg`.

**With Java installed** (Android Studio or a JDK, any computer), `keytool` does the same:

```bash
keytool -genkeypair -v -keystore bbg-release.keystore -alias bbg \
  -keyalg RSA -keysize 2048 -validity 10000
```

Keep **the `.keystore` file and the password in a password manager**: if the key is lost, riders must uninstall and
reinstall to move to a new one. Never put the file or the password in the repository or in a chat.

## 2. Add it to GitHub (once)

GitHub → the repository → Settings → Secrets and variables → Actions → **New repository secret**:

| Secret | Value |
|---|---|
| `ANDROID_KEYSTORE_BASE64` | the keystore as text. macOS: `base64 -i bbg-release.keystore \| pbcopy` copies it, then paste (Linux: `base64 -w0 bbg-release.keystore`; Windows PowerShell: `[Convert]::ToBase64String([IO.File]::ReadAllBytes("bbg-release.keystore"))`) |
| `ANDROID_KEYSTORE_PASSWORD` | the keystore password |
| `ANDROID_KEY_ALIAS` | `bbg` |

Optional repository **variables** (same page, *Variables* tab), all public values: `GATEWAY_URL` (default
`https://bbgmotorrad-gateway.onrender.com/`), `ACCOUNT_EMAILS` (`true` once e-mail is set up), and
`FIREBASE_PROJECT_ID`, `FIREBASE_APP_ID`, `FIREBASE_API_KEY`, `FIREBASE_SENDER_ID` for SOS alerts.

The same secrets sign the Google Play bundle (docs/PLAY-STORE.md), if the club ever goes to Play.

## 3. Publish a version

GitHub → **Actions → android-apk → Run workflow**:

- **version**: what riders see, e.g. `1.0`, then `1.1` when there is something new.
- **notes**: one or two lines on what changed (shown on the release page and under *What's new*).

About 15 minutes later the release is on the repository's *Releases* page, marked *Latest*. The `/app` page and
the download link pick it up straight away, and riders' apps offer the update on their next start.

Each run gets a higher build number by itself (minutes since 1 January 2026), so a newer release always installs
as an update.

## 4. Riders who have an older hand-shared APK

The APKs shared before this were signed with throw-away test keys. Android can't update those, and says *"App
not installed"*. They **uninstall BBG Motorrad once** and install from `/app`; from then on updates install
over the top. The `/app` page explains this.

## What riders see when installing

Android protects people from apps outside the Play Store, so the first install asks a few questions; `/app`
walks through them:

1. The browser may warn the file could be harmful: *Download anyway*.
2. *Allow installing unknown apps* from the browser (once): Settings → *Allow from this source*.
3. Play Protect may say it doesn't recognise the app: *More details → Install anyway* (or *Scan app*).

## Where things are

| What | Where |
|---|---|
| The workflow | `.github/workflows/android-apk.yml` |
| Download page | `src/Web/BBG.Web.UI/Pages/GetTheApp.razor` (`/app`, also `/android`) |
| Update notice | `src/Web/BBG.Web.UI/Components/AppUpdateBanner.razor`, checked by `src/Mobile/BBG.Mobile/Services/GitHubAppUpdates.cs` |
| Download link on the website | `ANDROID_APP_URL` and `ANDROID_RELEASES_URL` on the Render static site (`render.yaml`); empty hides the page's button and the menu link |

Builds made without `-p:UpdateRepository=owner/name` (local builds, the Play Store bundle) never check GitHub
for updates.
