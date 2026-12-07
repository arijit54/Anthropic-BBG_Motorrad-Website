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
| App icon and splash | `src/Mobile/BBG.Mobile/Resources` (logo badge on #0B0D0F) |

Bottom tabs are Rides, My rides, Inbox and Profile: the sections the backend supports today.
The design's Community tab arrives with its service. The live map opens from a ride (ride page and My rides)
rather than from a tab, because it only makes sense on ride day.
Fonts load from Google Fonts with system fallbacks; self-host them for fully offline app use.

## Principles

- **Dark first.** Surfaces step `#0B0D0F → #15191D → #1B2025`; elevation comes from surface
  steps and 1 px borders, not shadows. Glass blur is reserved for panels floating over maps.
- **Amber is for critical actions only**: register, join, primary CTA, active tab. Status uses
  green / amber-yellow / red; SOS is always danger red.
- **Type.** Space Grotesk (uppercase) for display and headings, Inter for body and UI.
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
