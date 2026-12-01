# Level Up — UI rebuild notes

This rebuild includes a product-wide visual refresh, account-scoped encrypted AI settings, and protected page drafts.
Scope: `Components/**`, `Services/AiSettingsService.cs`, `Services/PageMemoryService.cs`, `Program.cs`, `input.css`, generated `wwwroot/css/app.css` (via `npm run css:build`), and the directly related setup docs.

## Guarantees (unchanged)

- Routes identical: `/`, `/plan`, `/assessment`, `/workouts`, `/coach`, `/progress`, `/nutrition`, `/settings`, `/login`, `/register`, `Routes.razor` restoring screen, `NotFound`.
- `InteractiveServer(prerender: false)`, `FocusOnNavigate h1`, `Routes.razor` auth logic untouched.
- `levelUpTheme.isDark` / `levelUpTheme.toggle`, `localStorage 'levelup-theme'`, `.dark`, `color-scheme`, `viewport-fit=cover`, `#blazor-error-ui`, `_framework/blazor.web.js`, `css/app.css`.
- AI settings are stored per account in Supabase; the API key is encrypted on the server with ASP.NET Core Data Protection before database persistence.
- Page drafts are protected and scoped to the signed-in or demo identity. Passwords and unsaved API keys are never persisted.
- AI honesty: no fake AI, offline stays offline, nothing sent when unconfigured, medical disclaimers and provenance wording preserved, explicit-save for plan drafts retained.

## Design system (`input.css`)

Kept semantic token names and utilities; refreshed the mapped colors and typography:

- **Colors:** semantic orange accent, warm neutral light surfaces, deep green-charcoal dark surfaces, accessible status colors and paired light/dark tokens. Protein→accent, carbs→good, fat→warn; water stays distinct.
- **Typography:** Barlow for body copy and Barlow Condensed for headings and metrics.
- **Motion:** `--motion-fast`, `--motion-base`, `--ease`; `@media (prefers-reduced-motion: reduce)` disables animation/transition.
- **Z scale:** `--z-sticky`, `--z-timer`, `--z-toast`, `--z-modal`.
- **Safe area:** `.safe-top/.safe-bottom/.safe-left/.safe-right`; bottom-nav `pb-[env(safe-area-inset-bottom)]`; `pb-28` clearance.
- **Focus:** `:focus-visible` accent outline; `scroll-margin`; `.skip-link`; `.sr-only`.
- **Components:** `.btn-subtle/.btn-icon/.btn-sm/.btn-lg/.btn-block`, `.card-tight/.card-raised`, `.chip-*`, `.form-error`, `.progress/.progress-fill/.progress-thin/.progress-thick/.progress-water/.progress-accent`, `.skeleton/.skeleton-text`, `.page-header/.page-eyebrow`, `.empty-state`, `.streaming-caret`, `.modal-overlay/.modal-panel`, `.sheet-overlay/.sheet-panel`, `.tab`, `.segmented/.segmented-item`, `.toast`. Original `.card/.btn/.btn-primary/.btn-ghost/.btn-danger/.chip/.field/.label/.hint/.choice/.nav-link/.tab-link/.stat-num` unchanged.

## Shared components (`Components/Shared`)

Kept existing contracts. Added additively: `Card`, `PageHeader`, `Button`, `Chip`, `ProgressBar`, `StatTile`, `Tabs`, `SegmentedControl`, `ChoiceCard`, `FormField`, `Skeleton`, `EmptyState`, `ErrorState`, `DemoBanner`, `Modal`, `Sheet`, `ConfirmDialog`, `AiStatusPill`, `StreamingMessage`.
`StatusBanner` reuses `DemoBanner`/`EmptyState`/`ErrorState`, adds optional `SkeletonRows`, keeps API. `ToastHost` restyled, keeps `ToastService.Current`, roles, `aria-live`, dismiss, 5s. `AiEngineModal` restyled + Escape + focus trap/restore, keeps `@bind-IsOpen`, `role=dialog`, `aria-modal`, `aria-labelledby`, strings. `ExerciseCard` v2 restyled, keeps contract. `MacroCard` restyled, keeps contract. `FitnessAssessmentPanel` restyled, `@code` unchanged. `Icon` adds names (`more`, `x`, `alert`, `info`, `check-circle`, `chevron-*`, `plus`, `arrow-right`, `droplet`, `flame`, `star`, `target`, `clock`, `rest`, `send`, `history`, `list`, `utensils`, `eye`, `eye-off`, `menu`), keeps `Name`/`Class`, `aria-hidden`. `AccountSwitcher` is a native disclosure shared by the desktop sidebar and mobile More sheet.

## Shell

`MainLayout`: skip link, sticky mobile top bar (brand + AI pill + **More** sheet), safe-area, `<main id="main">`, `md` sidebar. `NavMenu` keeps the six primary routes and places AI status, theme, Settings, then the account disclosure at the bottom. The account menu shows the active account and offers Add or switch account (single active session; signs out before opening sign-in) and Sign out. The mobile **More sheet** puts Settings directly above the same account menu. `AuthLayout`: brand + `max-w-md` + safe-area.

## Hardening

Focus trap + restore, `Escape`, `aria-modal`, `role=dialog`, `aria-*`, `aria-live`, `aria-busy`, `aria-pressed`, `role=progressbar`, `sr-only`, `role=alert/status`, `h1` focus, keyboard, `focus-visible`, reduced motion, no color-only, 375px no overflow, dark parity.

**ConfirmDialog (D2):** delete weigh-in; remove session key; replace-plan. Same backend calls.
**D3:** Home hydration tile. **D4:** Home getting-started checklist (presentational).
**D5:** generated `app.css` rebuilt; `input.css` kept. **D7:** `--c-water`.

## Build

`dotnet build -o bin\UiUxVerify --no-restore` → 0/0. `npm run css:build`. Dev: `dotnet run` + `npm run css:watch`.
