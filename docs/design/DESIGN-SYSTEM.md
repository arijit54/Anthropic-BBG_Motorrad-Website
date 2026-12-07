# BBG MOTORRAD design system

The high-fidelity design lives on a design canvas:
**https://claude.ai/artifact/9CevXvhibktxiw8MCsbUHc** (private to the owner until shared).

| Canvas page | Boards |
|---|---|
| Website | Homepage (desktop 1440), Ride detail (West Sikkim Grand Expedition), Live tracking, Community · Gallery · Membership, Homepage at tablet 768 and mobile web 390 |
| Mobile app | Splash, Home, Ride discovery, Registration (new / pending / waitlist / confirmed / cancelled), Live Ride Mode, SOS, Profile, Community feed |
| Design system | Logo usage, colour, type, spacing, buttons, inputs, badges, cards, avatars, map markers, navigation, modal, bottom sheet, toast, skeleton |

## In the code

The website (Blazor WebAssembly) and the app (MAUI Blazor Hybrid) render the same pages from
`BBG.Web.UI`, so the design is implemented once:

| Piece | Where |
|---|---|
| Tokens | `wwwroot/css/tokens.css` (loaded by both host pages) |
| Styles | `wwwroot/css/app.css`, built only from the tokens |
| Logo badge | `wwwroot/brand/bbg-motorrad-patch.png` (generated from the original; artwork unaltered) · `Components/LogoPatch.razor` |
| Hero art | `Components/MountainScene.razor` |
| Home page | `Pages/Home.razor`: opening shot (slow push-in, next-departure countdown), rolling route ticker, rides, calendar numbers, philosophy scene, latest photos, stories and riders (swipe rows on phones). Every figure is live data; an empty scene is not shown |
| Ride cards, availability | `Components/RideCard.razor`, `Components/RideAvailability.razor` |
| Registration states | `Components/RegistrationStatusPanel.razor`, `Components/StatusBadge.razor` |
| Icons | `Components/Icon.razor` (inline stroke SVG) |
| Navigation | `Shared/MainLayout.razor`: top bar on wide screens; below 760 px, and so always in the app, a compact header and a bottom tab bar |
| Live map and SOS | `Pages/LiveHub.razor` (/live: your rides on now, live or not, the next ones, SOS alerts opt-in, how it works) · `Pages/LiveRide.razor`, `Components/LiveMap.razor` (dark map: light tiles inverted in CSS), `Components/SosButton.razor` (press and hold, progress ring) |
| SOS alerts (push) | `Components/SosAlertsCard.razor` (profile, and a prompt on the live page) · `wwwroot/push-sw.js` (website notifications) · app: `sos` channel, `ic_stat_sos` status icon |
| About page | `Pages/AboutPage.razor` (/about): story, values, how a ride works, ride code, contact (WhatsApp and e-mail from the `CLUB_*` settings, see `ClubInfo.cs`) |
| The app | Same pages with `html.app`: bottom tab bar, no footer, shorter page headers, opening shot ending above the tab bar (the "The app" block at the end of `app.css`) |
| App icon, splash, system bars | `src/Mobile/BBG.Mobile/Resources` (logo badge on #0A0A0A) · `wwwroot/index.html` boot screen (badge, wordmark, tagline) · `Platforms/Android/Resources/values/colors.xml` and `MainActivity.PaintSystemBars` (black status and navigation bars, light icons) |

App tabs are Home, Rides, Live map (the raised centre tab), Community and Profile (Sign in when signed out).
Live map opens the /live page, which lists the rider's rides that are on now; each ride's own map is at
rides/{id}/live. My rides, the inbox, the gallery, riders and About are in the header (bell, menu).
Fonts load from Google Fonts with system fallbacks; self-host them for fully offline app use.

## Principles

- **Black first.** Surfaces step `#0A0A0A → #141414 → #1C1C1C` (about 75% of the screen); elevation comes from
  surface steps and 1 px borders, not shadows. Glass blur is reserved for panels floating over imagery and maps.
- **Yellow is a signal** (`#FFD400`, about 10%): primary actions, active states, route lines, key words. Never a
  background wash. Status uses green / amber / red, with amber kept apart from the brand yellow; SOS is always danger red.
  The one other colour is WhatsApp green, only on the "Chat with us on WhatsApp" button.
- **Type.** Bebas Neue (uppercase) for display and headings, Oswald for labels, nav, buttons and numbers, Inter for body.
- **Motion.** Slow and filmic: headline lines rise, sections fade up as they scroll in, the opening shot pushes in.
  Everything stops for visitors who ask for reduced motion.
- **Imagery.** Cinematic Himalayan and Bengal road photography. The canvas uses layered
  mountain silhouettes as art direction stand-ins; final photography is to be shot or licensed.
- **Accessibility.** 4.5:1 text contrast, 44 px touch targets, visible focus rings,
  status changes announced (`role="status"` / `aria-live`).

## Logo

`src/Web/BBG.Web.UI/wwwroot/brand/bbg-motorrad-logo.jpg` is the official artwork, unaltered.
It has a white background, so on dark surfaces it sits on a white circular "patch" with a
silver ring. Never redraw, recolour, crop or stretch it. Minimum size 32 px; clear space 25%
of the patch diameter. A transparent SVG/PNG master would let it sit directly on imagery.

## Placeholder content

Values in `[BRACKETS]` (member counts, distances, prices, seats, names, dates of sample rides)
are placeholders, not real data. The West Sikkim Grand Expedition dates and route are real;
the other rides (Ajodhya Hills, Mandarmani, Dooars) are sample content.

## Implementation notes

The design is stack-agnostic and is implemented in this repo's C# stack (Blazor WebAssembly
website, .NET MAUI Blazor Hybrid app), not React / React Native. Live tracking and SOS are served
by the Tracking service (REST writes, SignalR hub pushes); see docs/ARCHITECTURE.md §3.
