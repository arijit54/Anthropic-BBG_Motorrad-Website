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
| Navigation | `Shared/MainLayout.razor`: a floating glass bar with pill links on wide screens; below 1100 px a compact header and a full-screen menu; in the app a floating glass tab bar |
| Live map and SOS | `Pages/LiveHub.razor` (/live: your rides on now, live or not, the next ones, SOS alerts opt-in, how it works) · `Pages/LiveRide.razor`, `Components/LiveMap.razor` (dark map: light tiles inverted in CSS), `Components/SosButton.razor` (press and hold, progress ring) |
| SOS alerts (push) | `Components/SosAlertsCard.razor` (profile, and a prompt on the live page) · `wwwroot/push-sw.js` (website notifications) · app: `sos` channel, `ic_stat_sos` status icon |
| About page | `Pages/AboutPage.razor` (/about): story, values, how a ride works, ride code, contact (WhatsApp and e-mail from the `CLUB_*` settings, see `ClubInfo.cs`) |
| Account pages | `Pages/VerifyEmail.razor`, `ForgotPassword.razor`, `ResetPassword.razor` (glass auth card, round result icon) · `Components/AccountSecurityCard.razor` (profile) · `Components/PasswordFields.razor` (show/hide, rules tick as they are met) · `Components/VerifyEmailBanner.razor` (solid floating pill at the bottom, above the app's tab bar) |
| Gear exchange | `Pages/GearPage.razor` (/gear: offer and category chips, search, card grid), `GearListingPage.razor` (/gear/{id}: photos, price panel, interest, owner's interested riders with call and WhatsApp buttons, captain tools), `GearEditor.razor` (/gear/new and edit: form and up to 4 photos), `MyGear.razor`, `GearReview.razor` (captains) · `Components/GearCard.razor` · the "Gear exchange" block in `app.css` |
| The app | Same pages with `html.app`: bottom tab bar, no footer, shorter page headers, opening shot ending above the tab bar (the "The app" block at the end of `app.css`) |
| App icon, splash, system bars | `src/Mobile/BBG.Mobile/Resources` (logo badge on #0A0A0A) · `wwwroot/index.html` boot screen (badge, wordmark, tagline) · `Platforms/Android/Resources/values/colors.xml` and `MainActivity.PaintSystemBars` (black status and navigation bars, light icons) |

App tabs are Home, Rides, Live map (the raised centre tab), Community and Profile (Sign in when signed out).
Live map opens the /live page, which lists the rider's rides that are on now; each ride's own map is at
rides/{id}/live. My rides, the inbox, the gallery, riders, the gear exchange and About are in the header (bell, menu).
Fonts load from Google Fonts with system fallbacks; self-host them for fully offline app use.

## Principles

- **Premium glass (v3).** Black stays the canvas (`#0A0A0A`), lit by a soft yellow glow at the top of every page.
  Content sits on glass: translucent panels with a hairline light edge, a faint top highlight, a soft shadow and
  background blur (`--bbg-glass*`, `--bbg-blur`, `--bbg-shadow` in `tokens.css`). The navigation is a floating glass
  bar (clear over a hero until you scroll); the app's tab bar is a floating glass pill.
- **Rounded.** Cards 24 px, inputs 14 px, sheets 28 px; buttons, chips, badges, filters and segmented controls are
  pills. No square corners, diagonal cuts or line textures.
- **Yellow is a signal** (`#FFD400`, about 10%): primary actions (a lit yellow pill with a soft glow), active states,
  route lines, key words (a warm yellow gradient in headlines). Never a background wash. Status uses green / amber / red,
  with amber kept apart from the brand yellow; SOS is always danger red. The one other colour is WhatsApp green, only on
  the "Chat with us on WhatsApp" button.
- **Type.** Inter Tight, bold and tightly tracked, in sentence case for display, headings and big numbers (hero lines
  lit white to silver); Inter for body, labels, nav and buttons. Small all-caps is kept only for section eyebrows,
  which sit in a glass pill with a glowing dot. Dates and places are written normally ("Sat 19 Dec 2026", "Kolkata").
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

## Themes: Dark and Light

Dark is the default. Light ("Himalayan Snow") is each rider's choice for the device they are on: the top bar on
computers, the menu on phones, Profile, or the Themes page (`/themes`). In Light the rider also picks the colour of the
top bar and footer: Midnight Black (default), Himalayan Pine, Night Sky Blue, Badge Maroon, Mountain Slate or Off-white
("Bar colours" in `tokens.css`, `<html data-bar>`). Both are kept in `localStorage` (`bbg-theme`, `bbg-bar`), set before the first paint by
both `index.html` files and switched by `js/chrome.js`, which acts on any element with
`data-theme-set="dark|toggle|<bar colour>"` (`Components/ThemeToggle.razor`, `Components/ThemeCard.razor`).

Rules for new styles (values in `wwwroot/css/tokens.css`, under "Themes"):

- Use the themed names, never a fixed colour: `--bbg-text`, `--bbg-strong`, `--bbg-silver`, `--bbg-bg-card`,
  `--bbg-card-fill`, `--bbg-border`, and `rgb(var(--bbg-lift) / .06)` for a tint.
- Yellow (`--bbg-accent`, black text on it) is for fills and routes. Words, icons and thin lines use `--bbg-ink`:
  yellow in Dark, dark gold `#7A5C00` in Light, because yellow on white is only 1.4:1.
- The logo and the name BBG MOTORRAD never change colour: the yellow stays `#FFD400`, plain.
  Behind it are the top bar, footer and opening screen in the rider's bar colour (`--bbg-bar`, `--bbg-bar-foot`), which
  use the dark theme's text colours. A new dark bar colour needs 7:1 or more against the yellow.
- Everything else follows the theme: menus, tab bar, heroes, cards. Shades between a picture and its words use
  `rgb(var(--bbg-scrim) / …)`; the mountain artwork has a daylight set (`--art-*`). Map pins and captions lying
  on riders' own photos also keep the dark colours (the second selector list in `tokens.css`).
- The phone's status bar has the top bar's colour. Android's navigation bar follows the theme, through `IPhoneBars`.
- Maps: the online tiles are turned dark in Dark; the saved offline map, drawn dark, is turned light in Light.
