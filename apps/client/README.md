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
`admin` (used by the admin console).

## Live updates

`useWorldLiveUpdates` connects to `/hubs/worlds` and invalidates the world and purchase caches on
`purchaseProposed`, `purchaseConfirmed` and `worldUpdated`. The approved contract documents the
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

## Capacitor

`capacitor.config.ts` uses `appId: 'app.duovita.client'` as an **approved-placeholder**: it must be
replaced with an approved reverse-DNS identifier before store submission or device signing. No
signing secrets are stored in the repository.

| Platform | Result on this Windows workstation |
| --- | --- |
| `android` | `cap add android` and `cap sync android` succeeded; the platform is committed under `android/`. |
| `ios` | `cap add ios` created the Xcode project but failed with `EPERM` creating the Capacitor SPM symlink; the incomplete `ios/` directory was removed. iOS requires macOS + Xcode. |

Prerequisites for native builds (not installed here, so **NOT VERIFIED**):

- Android Studio (or Gradle + Android SDK), JDK 17+, `ANDROID_HOME`; then
  `pnpm --filter @duovita/client build`, `pnpm --filter @duovita/client cap:sync`,
  `pnpm --filter @duovita/client exec cap run android`.
- iOS: macOS with Xcode and CocoaPods/SPM; `cap sync ios`, open `ios/App/App.xcworkspace`.
- Device checks: secure storage (`@capacitor/preferences`), keyboard/touch controls, safe-area
  layout, offline shell launch, and the same purchase flow against a staging API.

## End-to-end tests

`playwright.config.ts` declares exactly two browser projects: `chromium` and `firefox`.
`e2e/fixtures.ts` installs the contract-faithful `MockApi` with `page.route`, so the suite needs no
backend and no real user data. Covered: sign-in, RU/EN switch + persistence, propose/confirm across
two browser contexts with exactly one debit, idempotency headers, the outsider 403 state, axe
WCAG A/AA scans and screenshots (`e2e/screenshots/`). Service workers are blocked in e2e because
the production Workbox shell would otherwise bypass the route mocks; the SW contract is verified
separately from the build output.

## Environment

| Variable | Default | Purpose |
| --- | --- | --- |
| `VITE_API_PROXY_TARGET` | `http://localhost:56932` | Dev proxy for `/api` and `/hubs`. |
