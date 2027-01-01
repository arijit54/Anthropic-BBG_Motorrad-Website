# The app on iPhone and iPad

## Now: the free Home Screen app (no Apple account)

iPhone riders use the website as an app: they open **`https://bbgmotorrad.onrender.com/app`** in Safari, tap
**Share → Add to Home Screen**, and from then on BBG Motorrad opens from its own icon, full screen, with the same
tab bar and pages as the Android app. It costs nothing, needs no App Store review, and is always up to date (every
launch loads the latest website).

| | Home Screen app (now) | Native app (later, below) |
|---|---|---|
| Cost | free | Apple Developer Program, 99 USD a year |
| Install | Safari → Share → Add to Home Screen | TestFlight, then App Store |
| Updates | instant, every launch | each build through Apple |
| Rides, live map, SOS button, gear, riders | yes | yes |
| SOS push alerts | yes, iOS 16.4 or newer, once added to the Home Screen | yes |
| Location | while the app is open | while the app is open |

What makes it work (all in `src/Web/BBG.Web`):

- `wwwroot/manifest.webmanifest` and `wwwroot/icons/`: the name, icon and full-screen display. The icons are
  the app icon's artwork, scaled evenly onto the brand black.
- `wwwroot/index.html`: Apple's Home Screen tags, and a small script that marks the page `html.app home-screen`
  when it is opened from the Home Screen (the app's layout and tab bar), and `html.ios` / `html.android` so the
  `/app` page shows each phone its own steps.
- In Safari on an iPhone, a one-time hint suggests *Add to Home Screen* (`Components/HomeScreenHint.razor`), and
  the SOS alerts card explains that alerts need the Home Screen app (iPhones don't deliver web push to a Safari tab).

### SOS alerts on iPhone (once)

iPhones receive SOS alerts through standard Web Push, the same as the website in Chrome or Firefox. The
notifications service needs a Web Push (VAPID) key pair:

1. On your Mac, in Terminal, from a copy of this repository (or paste the script's few lines):
   `bash deploy/generate-vapid-keys.sh`. It prints a public and a private key. Keep the private key secret:
   paste it only into Render, never into a chat or a file in the repository.
2. Render dashboard → **Environment Groups → bbgmotorrad-secrets** → add:
   - `Push__WebPush__PublicKey`: the public key
   - `Push__WebPush__PrivateKey`: the private key
   - `Push__WebPush__Subject`: `mailto:` and the club's e-mail, e.g. `mailto:hello@your-club.com` (Apple refuses
     pushes without a real contact)
3. Save, then redeploy **bbgmotorrad-notifications**.

Riders then turn alerts on in the Home Screen app: *Profile → SOS alerts → Turn on → Allow*. If the keys ever
change, everyone turns alerts on again.

### Riding with the phone in a pocket

iPhones stop a website's GPS as soon as they are locked or another app is opened. No setting or code changes that; only a
native app may go on. So while a ride is recorded or shared, the pages offer a **dark screen** (`Components/PocketScreen.razor`,
`js/pocket.js`): black, deaf to touches, the phone unlocked underneath. After a lock it says from when to when the location
was missing. Before iOS 18.4 a Home Screen website can't keep the phone awake: the dark screen then asks the rider to set
Auto-Lock to *Never*. The live page offers it in the Android app too, because a club ride's sharing is foreground only there.

## Later: the native app (Apple Developer Program)

The native iPhone/iPad app is the same .NET MAUI app as the Android one (`src/Mobile/BBG.Mobile`): the same
pages, sign-in, live ride map, SOS button, gear exchange and rider pages. Only the shell is Apple-specific
(`Platforms/iOS`), and SOS alerts go through Apple's own push service instead of Firebase. It is on hold: the
Home Screen app covers riders until the club wants an App Store listing.

Apple does not allow installing an app from a file the way an Android APK can be. Every native iPhone build
reaches riders through Apple: **TestFlight** for testing (up to 10,000 testers by e-mail or a public
link, no review for internal testers) and then the **App Store**. Both need an Apple Developer Program
membership (99 USD a year, in the club's name or yours).

### What is in the repository

| | |
|---|---|
| `Platforms/iOS/AppDelegate.cs` | Starts the app; receives the push token; opens the right page when an alert is tapped. |
| `Platforms/iOS/Info.plist` | Dark system UI and light status bar, the permission prompts (location for live rides, camera and photos for uploads), iPhone and iPad. |
| `Platforms/iOS/Entitlements.plist` | Push notifications, and *time-sensitive* alerts so an SOS breaks through Focus. |
| `Platforms/iOS/PrivacyInfo.xcprivacy` | Apple's privacy manifest: no tracking; name, e-mail, phone, photos and location used for the app only. |
| `Platforms/iOS/Push/ApnsRegistration.cs` | Asks iOS for this phone's push token. |
| Notifications `ApnsPushSender` | Sends SOS alerts straight to Apple (HTTP/2, signed with the team's .p8 key). |
| `.github/workflows/ios.yml` | Builds the app on a Mac for every change to the app or its pages on `main`; by hand, signs it and uploads it to TestFlight. |

### One-time set-up with Apple

Do these in a browser at [developer.apple.com](https://developer.apple.com/account) and
[App Store Connect](https://appstoreconnect.apple.com), signed in with the club's Apple account.

1. **Join the Apple Developer Program** (Account → Membership). An organisation account needs a
   D-U-N-S number; an individual account is quicker and shows your name as the seller.
2. **Register the app id.** Certificates, Identifiers & Profiles → Identifiers → **+** → App IDs → App.
   Bundle ID (explicit): `com.bbgmotorrad.app`. Tick **Push Notifications** and **Time Sensitive
   Notifications**.
3. **Create the app** in App Store Connect → Apps → **+** → New App: iOS, name *BBG Motorrad*, the bundle
   id above, SKU `bbg-motorrad`.
4. **Push key (for the server).** Certificates, Identifiers & Profiles → Keys → **+**, tick *Apple Push
   Notifications service (APNs)*, download the `.p8` file (Apple lets you download it once) and note its
   **Key ID** and your **Team ID** (top right of the developer site). On Render, open
   `bbgmotorrad-notifications` → Environment and add:

   | Key | Value |
   |---|---|
   | `Push__Apns__KeyId` | the 10-character Key ID |
   | `Push__Apns__TeamId` | the 10-character Team ID |
   | `Push__Apns__PrivateKey` | the whole contents of the `.p8` file, including the `BEGIN`/`END` lines |

   Save; the service restarts and the app's *SOS alerts on this device* switch works on iPhones.
   (Builds installed from Xcode use Apple's sandbox: for those only, also set `Push__Apns__UseSandbox` = `true`.)

### Sending a build to TestFlight from GitHub

The `ios` workflow signs and uploads the app for you; no Mac needed. It needs these repository secrets
(GitHub → Settings → Secrets and variables → Actions → New repository secret):

| Secret | What it is |
|---|---|
| `IOS_DISTRIBUTION_CERTIFICATE_P12` | An *Apple Distribution* certificate with its private key, exported as `.p12`, then base64 (`base64 -i cert.p12`). |
| `IOS_DISTRIBUTION_CERTIFICATE_PASSWORD` | The password chosen when exporting the `.p12`. |
| `IOS_APPSTORE_PROVISIONING_PROFILE` | An *App Store Connect* provisioning profile for `com.bbgmotorrad.app` with that certificate, base64. |
| `APP_STORE_CONNECT_KEY_ID` | App Store Connect → Users and Access → Integrations → Team keys → **+** (role *App Manager*): its Key ID. |
| `APP_STORE_CONNECT_ISSUER_ID` | The Issuer ID shown on the same page. |
| `APP_STORE_CONNECT_KEY_P8` | The contents of that key's `.p8` file. |

Making the certificate without a Mac: create a private key and signing request with
`openssl req -new -newkey rsa:2048 -nodes -keyout dist.key -out dist.csr -subj "/CN=BBG Motorrad"`,
upload `dist.csr` at Certificates → **+** → *Apple Distribution*, download `distribution.cer`, then
`openssl x509 -inform DER -in distribution.cer -out dist.pem` and
`openssl pkcs12 -export -legacy -inkey dist.key -in dist.pem -out cert.p12`.
Then Profiles → **+** → *App Store Connect* → `com.bbgmotorrad.app` → that certificate → download.

Then: GitHub → Actions → **ios** → *Run workflow* → tick *Also sign the app and upload it to TestFlight*.
After about 20 minutes the build appears in App Store Connect → TestFlight (Apple takes a few more
minutes to process it). Add testers there; they install the free **TestFlight** app and get the
BBG Motorrad app through it. Each run gets the next build number automatically. The gateway address
defaults to `https://bbgmotorrad-gateway.onrender.com/`; set a repository *variable* `GATEWAY_URL` to change it.

For the App Store itself: in App Store Connect fill in the listing (screenshots, description, privacy
policy URL, the privacy answers matching `PrivacyInfo.xcprivacy`), choose a TestFlight build, and submit
for review. Apple's reviewers need a sign-in to look around: give them a member account in *App Review
Information*.

### Building on a Mac

```bash
dotnet workload install maui-ios            # once; needs the current Xcode
dotnet build src/Mobile/BBG.Mobile -f net10.0-ios -p:IosOnly=true -t:Run   # iOS simulator
```

Debug builds call `http://10.0.2.2:5100/` (the Android emulator's address); in the simulator pass
`-p:GatewayUrl=http://localhost:5100/`. Push alerts need a real iPhone and a signed build.

### How iPhones get SOS alerts

1. The rider switches alerts on. iOS asks *"BBG MOTORRAD would like to send you notifications"*; if
   allowed, the app gets this phone's APNs token and registers it with the Notifications service as
   platform `apns`.
2. On an SOS, Notifications sends the alert to `api.push.apple.com` as **time-sensitive** with sound,
   so it shows on the lock screen and through Focus. *"Asha is safe"* replaces *"Asha needs help"*
   (same `apns-collapse-id`).
3. Tapping the alert opens the ride's live map. A token Apple reports as gone (app deleted) is forgotten.
