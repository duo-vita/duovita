# @duovita/client

Synthetic demo client for the DuoVita 001 platform foundation (FR-002, FR-003, FR-004).
React 19 + Vite + TypeScript strict, TanStack Query, Zustand, React Router, Tailwind v4,
i18next ICU (RU/EN), Phaser 3 apartment scene, Workbox PWA and Capacitor shells.

## Commands

```powershell
pnpm install
pnpm --filter @duovita/client dev        # http://localhost:5173
pnpm --filter @duovita/client typecheck
pnpm --filter @duovita/client test       # Vitest + Testing Library (jsdom)
pnpm --filter @duovita/client lint
pnpm --filter @duovita/client build      # production build + Workbox service worker
pnpm --filter @duovita/client preview    # http://127.0.0.1:4173
pnpm --filter @duovita/client e2e        # Playwright, chromium + firefox, mocked API
pnpm --filter @duovita/client e2e:install
```

## Backend

The client consumes only the approved contract (`contracts/openapi.json`) through the
Orval-generated `@duovita/api-client`. The dev server proxies `/api` and `/hubs` to
`VITE_API_PROXY_TARGET` (default `http://localhost:56932`, the API launch profile).
No endpoint is invented; a contract change requires regenerating the client.

Synthetic identities: `alice`, `bob` (participants of `demo-world-1`), `mallory` (outsider, 403),
`admin` (used by the admin console). The seeded Feature 002 chapter `first-home-alice-bob`
(arrival stage, alice/bob pair) is reachable from the worlds list; the chapter routes live under
`src/pages/FirstHomeChapterPage.tsx` and `src/pages/ChapterCompletePage.tsx`. Pair invitations
(#50) accept a manually entered one-time token on `src/pages/PairInvitationPage.tsx`; the token
is never read from or written to a navigation URL.

## Sign-in and session state

`App.tsx` guards the world routes with `RequireSession`; a missing or rejected session redirects to
`/login`. The "session expired" notice (`auth.sessionExpired`) appears only when a session really
existed: React Query still holds the previous authenticated response, or the tab-scoped
`sessionStorage` marker `duovita.session.seen` (`src/lib/sessionMarker.ts`, no user data) remembers
one across a full reload. First-time visitors and network/5xx failures get the plain form. An
explicit sign-out clears the marker; the notice is delivered once (the redirect reason is consumed
from `history.state`, so reloading `/login` does not repeat it).

## Live updates

`useWorldLiveUpdates` connects to `/hubs/worlds` and invalidates the world and purchase caches on
`purchaseProposed`, `purchaseConfirmed` and `worldUpdated`; while a chapter is open it also
subscribes to `chapterChanged` and refetches the actor-private chapter projection (the
`chapterContract` mock keeps pre-command `expectedWorldVersion` values to mirror the real
staleness rule `stored + 1 == current`). The approved contract documents the
server-side group `world:{worldId}` but **does not define a client-side join invocation**; the
wrapper therefore does not invent one. Pass `joinMethodName` to `createWorldHub` only if the
backend publishes a method name. If the hub is unavailable the UI degrades to the explicit
"Refresh data" action and reports the offline status.

## i18n

All UI copy lives in `src/i18n/locales/{ru,en}.json` and uses ICU plurals
(`{count, plural, one {...} few {...} many {...} other {...}}`). `src/i18n/*.test.ts` enforce key
parity, resolved values, plural rules and the absence of hardcoded Cyrillic in TypeScript sources.

## Phaser scene

`src/game/ApartmentScene.ts` draws an original apartment with Phaser Graphics only (no external or
copyrighted assets): a pet, three household tasks and a sofa. Controls: arrow keys / WASD to move,
`E` to interact, on-screen buttons for touch. The same task list is rendered as accessible buttons
so the state is reachable without the canvas. `prefers-reduced-motion` disables idle tweens.

## PWA

`vite-plugin-pwa` generates a Workbox service worker with the app shell only:

- `runtimeCaching` maps `/api/*` and `/hubs/*` to `NetworkOnly`;
- `navigateFallbackDenylist` excludes `/api/` and `/hubs/`;
- the Phaser chunk is excluded from the precache (`globIgnores`).

No private API response is ever cached. Verify after a build:

```powershell
Select-String -Path dist\sw.js -Pattern 'NetworkOnly' | Select-Object -First 1
Select-String -Path dist\sw.js -Pattern '/api/' | Measure-Object
```

## Base path

The default build is published at `/`. `VITE_BASE_PATH` builds the same client for a base path, e.g.
the shared-host test stand that serves it at `https://test.duovita.ru/app/`:

```powershell
$env:VITE_BASE_PATH = '/app/'; pnpm --filter @duovita/client build; Remove-Item Env:VITE_BASE_PATH
```

The value is normalised to a path that starts and ends with `/` (`/app` and `app/` also mean `/app/`);
URLs and relative paths are rejected. Vite rebases every asset reference in `index.html`, the web
manifest (`id`, `start_url`, `scope`, icons) and the service worker (`registerSW.js` registers
`/app/sw.js` with scope `/app/`, the navigation fallback is `/app/index.html`), and
`App.tsx` passes `import.meta.env.BASE_URL` as the router `basename`. `/api` and `/hubs` stay
origin-relative and are **not** prefixed with the base, so the host must keep serving them at the
origin root. Dev server, `vite preview`, the Capacitor shells and the e2e suite use the default build
and are unaffected. Do not set `VITE_BASE_PATH` for a native (Capacitor) build.

## Capacitor

`capacitor.config.ts` uses `appId: 'app.duovita.client'` as an **approved-placeholder**: it must be
replaced with an approved reverse-DNS identifier before store submission or device signing. No
signing secrets are stored in the repository.

| Platform | Result on this Windows workstation |
| --- | --- |
| `android` | `cap add android` and `cap sync android` succeeded; the platform sources are committed under `android/`. |
| `ios` | `cap add ios` copied the template but failed with `EPERM` creating the Capacitor SPM symlink (`ios/App/CapApp-SPM/symlinks/capacitor-ios`); the incomplete `ios/` directory was removed. Only `ios/README.md` is committed with the one-command macOS setup. Native iOS build: **NOT VERIFIED**. |

### Native API base

Capacitor loads the web build from `https://localhost`, so relative `/api` and `/hubs` paths would hit
the native shell. `src/lib/apiBase.ts` configures `@duovita/api-client` (HTTP mutator and the SignalR
hub URL) with `VITE_API_BASE_URL` at build time; on native platforms it must be an absolute URL,
web builds keep relative paths (`src/lib/apiBase.test.ts` and `packages/api-client/src/http.test.ts`
prove both cases). For development inside the shell you can temporarily set `server.url` in
`capacitor.config.ts` (do not commit it).

Native hardening applied to `android/app/src/main/AndroidManifest.xml`:
`android:allowBackup="false"`, `android:usesCleartextTraffic="false"` and
`android:networkSecurityConfig="@xml/network_security_config"` (system CAs only, cleartext
disabled everywhere). `minSdkVersion` is unchanged.

`android/app/src/main/assets/public/**` is **generated** by `cap sync` and is gitignored
(`apps/client/.gitignore`). Always run
`pnpm --filter @duovita/client build && pnpm --filter @duovita/client cap:sync` before a native
build so the Android project matches the current web build; committed sources never contain a
stale copy of the web bundle.

Prerequisites for native builds (not installed here, so **NOT VERIFIED**):

- Android Studio (or Gradle + Android SDK), JDK 17+, `ANDROID_HOME`; then
  `pnpm --filter @duovita/client build`, `pnpm --filter @duovita/client cap:sync`,
  `pnpm --filter @duovita/client exec cap run android`.
- iOS: macOS with Xcode (SPM); see `ios/README.md` for the exact one-command setup.
- Device checks: secure storage (`@capacitor/preferences`), keyboard/touch controls, safe-area
  layout, offline shell launch, and the same purchase flow against a staging API.

## End-to-end tests

`playwright.config.ts` declares exactly two browser projects: `chromium` and `firefox`.
`e2e/fixtures.ts` installs the contract-faithful `MockApi` with `page.route`, so the suite needs no
backend and no real user data. Covered: sign-in, the session-expired redirect reason, RU/EN switch +
persistence, propose/confirm across two browser contexts with exactly one debit, idempotency headers,
the outsider 403 state, keyboard/input/scroll behaviour with the Phaser scene mounted, dialog focus
return and landscape reflow, and axe WCAG A/AA scans in light and dark themes at 1280x800, 390x800,
360x800 and 568x320. Evidence screenshots are written to the git-ignored
`apps/client/e2e-artifacts/screenshots` (not Playwright's `test-results`, which is wiped at the
start of every run). Service workers are blocked in e2e because
the production Workbox shell would otherwise bypass the route mocks; the SW contract is verified
separately from the build output. `webServer.reuseExistingServer` is `!process.env.CI`, so CI always
builds and starts a fresh server while local runs may reuse one.

### Live smoke against the real API (opt-in)

`e2e/live-api-smoke.spec.ts` is the only spec that exercises the real backend (no route mocks). It is
skipped unless `LIVE_SMOKE=1`; `vite preview` proxies `/api` and `/hubs` to `VITE_API_PROXY_TARGET`:

```powershell
docker compose up -d --build
$env:LIVE_SMOKE = '1'; $env:VITE_API_PROXY_TARGET = 'http://127.0.0.1:8080'
pnpm --filter @duovita/client e2e live-api-smoke
```

It uses the synthetic `alice`/`bob` sessions only and asserts before/after state relatively because
the real database persists between runs.

## Environment

| Variable | Default | Purpose |
| --- | --- | --- |
| `VITE_API_PROXY_TARGET` | `http://localhost:56932` | Dev and preview proxy for `/api` and `/hubs`. |
| `VITE_BASE_PATH` | `/` | Base path the web client is published under (`/app/` on the test stand); applies to assets, manifest, service worker and router. Build-time only; never set for native builds. |
| `VITE_API_BASE_URL` | empty (relative) | Absolute API base for native (Capacitor) builds; must be `https://…` on native platforms (`http://` is rejected when the native shell starts: Android blocks cleartext traffic). |
| `LIVE_SMOKE` | unset | `1` enables `e2e/live-api-smoke.spec.ts` against the real API through the preview proxy. |
