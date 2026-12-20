# DuoVita iOS shell (NOT VERIFIED here)

The native iOS project is **not committed**: this workstation is Windows without macOS/Xcode, and
`pnpm --filter @duovita/client cap:add:ios` fails after copying the template with

```text
× update ios - failed!
[error] Error: EPERM: operation not permitted, symlink '..\..\..\..\..\..\node_modules\@capacitor\ios'
  -> 'C:\projects\duovita\apps\client\ios\App\CapApp-SPM\symlinks\capacitor-ios'
```

(Windows symlink creation needs Developer Mode or an elevated prompt, and the SPM project can only
be built on macOS.) The incomplete `ios/` directory was removed instead of being fabricated.
`@capacitor/ios` is pinned in `apps/client/package.json` and `capacitor.config.ts` is platform
agnostic, so the project is generated from the official template on a Mac.

## One-command setup on macOS

```bash
pnpm install
pnpm --filter @duovita/client build
pnpm --filter @duovita/client cap:add:ios      # runs `cap add ios` + `cap sync ios`
pnpm --filter @duovita/client exec cap open ios
```

Prerequisites: macOS with the current Xcode command-line tools (`xcode-select --install`) and
Node/pnpm as pinned at the repository root. Generated web assets (`ios/App/App/public`) and
`capacitor.config.json` are git-ignored by the template.

## Native API base (required before running on a device)

Capacitor serves the web build from `https://localhost`, so relative `/api` and `/hubs` paths would
hit the native shell. Build with an absolute backend for native runs:

```bash
VITE_API_BASE_URL=https://<staging-host> pnpm --filter @duovita/client build
pnpm --filter @duovita/client cap:sync
```

`src/lib/apiBase.ts` applies `VITE_API_BASE_URL` on native platforms (`apiBase.test.ts` proves the
native base is absolute while the web build stays relative). For loading a dev server inside the
native shell instead, set `server.url` in `capacitor.config.ts` temporarily (do not commit).

## Signing

`appId: 'app.duovita.client'` is an **approved-placeholder** that must be replaced with an approved
reverse-DNS identifier before device signing or store submission. Signing certificates, provisioning
profiles and App Store credentials never belong in this repository.

## Device checks (NOT VERIFIED)

UI preferences (locale and theme) persisted through `@capacitor/preferences` (UserDefaults on iOS and
SharedPreferences on Android — not encrypted; nothing sensitive is stored there, the session is an
HttpOnly cookie), keyboard/touch controls in the Phaser scene, safe-area layout (notch), offline
shell launch, and the purchase flow against a staging API.
