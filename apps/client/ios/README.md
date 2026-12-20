# DuoVita iOS shell (Capacitor 9.2.0, Swift Package Manager)

The native iOS project in this directory is **committed**. It was generated from the official Capacitor 9.2.0
SPM template (`cap add ios` + `cap sync ios`, `@capacitor/cli` 9.2.0 with `@capacitor/ios` 9.2.0) on a Windows
workstation using the documented local workaround below. The iOS **build itself is NOT VERIFIED** here (no
macOS/Xcode); confirm it on macOS or through the `native-ios` CI job before any device work.

## What is committed

| Path | Purpose |
|---|---|
| `App/App.xcodeproj/project.pbxproj` | Xcode project: target `App` (Xcode auto-creates the `App` scheme; no shared `.xcscheme` is committed), bundle id `app.duovita.client`, iOS deployment target 16.0 |
| `App/App/App.swift`, `AppDelegate.swift`, `SceneDelegate.swift`, `CapacitorView.swift`, `Info.plist`, `Assets.xcassets/`, `Base.lproj/` | SwiftUI app shell from the template, display name `DuoVita` |
| `App/CapApp-SPM/Package.swift` | Generated SwiftPM package depending on `capacitor-ios`, `CapacitorApp`, `CapacitorPreferences` |
| `App/CapApp-SPM/symlinks/capacitor-ios` | Git symlink entry (mode 120000) -> `../../../../../../node_modules/@capacitor/ios` |
| `.gitignore`, `App/CapApp-SPM/.gitignore` | Template ignores: `App/App/public` (copied web build), `capacitor.config.json`, `config.xml`, `capacitor-cordova-ios-plugins`, `App/build`, `DerivedData`, `Package.resolved`, ... |

Ignored by design because `cap sync ios` regenerates them: `App/App/public/` (the Vite build), `App/App/capacitor.config.json`,
`App/App/config.xml` and `capacitor-cordova-ios-plugins/`. There is no `Podfile` or `Pods/`: Capacitor 9 resolves native
dependencies with Swift Package Manager, so `pod install` is not part of the flow.

## The `symlinks/capacitor-ios` entry

`Package.swift` depends on Capacitor through the relative path `symlinks/capacitor-ios`: a symlink at
`App/CapApp-SPM/symlinks/capacitor-ios` that points at the installed `node_modules/@capacitor/ios`, so the native
runtime always matches the npm version pinned in `apps/client/package.json`. The plugin paths in `Package.swift` (`../../../../../node_modules/@capacitor/...`) assume the repository's hoisted pnpm layout (`.npmrc` `node-linker=hoisted`), which is committed. The CLI recreates the link on every sync;
its target is relative, so it is valid on every machine and safe to commit.

## Building on macOS

```bash
pnpm install
pnpm --filter @duovita/client build                 # add VITE_API_BASE_URL=... for native runs, see below
pnpm --filter @duovita/client exec cap sync ios      # copies dist/ and regenerates Package.swift + the symlink
pnpm --filter @duovita/client exec cap open ios      # Xcode: project App/App.xcodeproj, scheme "App"
```

Simulator build from the command line (the same invocation the `native-ios` CI job runs):

```bash
xcodebuild -project apps/client/ios/App/App.xcodeproj -scheme App -configuration Debug \
  -sdk iphonesimulator -destination 'generic/platform=iOS Simulator' \
  -derivedDataPath apps/client/ios/build CODE_SIGNING_ALLOWED=NO build
```

Prerequisites: macOS with the current Xcode command-line tools (`xcode-select --install`) and Node/pnpm as pinned at
the repository root. When `xcodebuild` is available, `cap sync ios` also runs `xcodebuild -project App.xcodeproj clean`. `xcodebuild -scheme App` works without a committed shared scheme because Xcode auto-creates schemes for the project targets.

## Windows limitations (how this project was generated)

Windows has no Xcode/`xcodebuild`, so simulator and device builds are impossible here. Creating NTFS symlinks needs
Developer Mode or an elevated prompt, so `cap add ios` originally failed with

```text
[error] Error: EPERM: operation not permitted, symlink '..\..\..\..\..\..\node_modules\@capacitor\ios'
  -> 'C:\projects\duovita\apps\client\ios\App\CapApp-SPM\symlinks\capacitor-ios'
```

The committed project was generated with a **local, uncommitted** Node preload shim that turns `fs.symlink`/`fs.symlinkSync`
into a no-op (`NODE_OPTIONS=--require <shim>`, set only for the `cap add ios` and `cap sync ios` commands). Every project
file still comes from the official template and CLI. The single symlink the CLI would have created was then recorded directly
in the Git index with the exact relative target the CLI computes on macOS/Linux
(`git update-index --add --cacheinfo 120000,<blob>,apps/client/ios/App/CapApp-SPM/symlinks/capacitor-ios`), so a checkout on
macOS/Linux recreates the same link. On Windows checkouts (`core.symlinks=false`) the entry appears as a plain file (or is
absent) and `cap sync ios` cannot recreate the link without the shim; run `cap sync ios` on macOS to restore it.

## Native API base (required before running on a device)

Capacitor serves the web build from `https://localhost`, so relative `/api` and `/hubs` paths would
hit the native shell. Build with an absolute backend for native runs:

```bash
VITE_API_BASE_URL=https://<staging-host> pnpm --filter @duovita/client build
pnpm --filter @duovita/client exec cap sync ios
```

`src/lib/apiBase.ts` applies `VITE_API_BASE_URL` on native platforms (`apiBase.test.ts` proves the
native base is absolute while the web build stays relative). For loading a dev server inside the
native shell instead, set `server.url` in `capacitor.config.ts` temporarily (do not commit).

## Signing

`appId: 'app.duovita.client'` is an **approved-placeholder** that must be replaced with an approved
reverse-DNS identifier before device signing or store submission. Signing certificates, provisioning
profiles and App Store credentials never belong in this repository. The CI simulator build runs with
`CODE_SIGNING_ALLOWED=NO`; no team or provisioning profile is configured (the template keeps `CODE_SIGN_IDENTITY = "iPhone Developer"` with automatic signing for later device builds).

## Device checks (NOT VERIFIED)

UI preferences (locale and theme) persisted through `@capacitor/preferences` (UserDefaults on iOS and
SharedPreferences on Android — not encrypted; nothing sensitive is stored there, the session is an
HttpOnly cookie), keyboard/touch controls in the Phaser scene, safe-area layout (notch), offline
shell launch, and the purchase flow against a staging API.