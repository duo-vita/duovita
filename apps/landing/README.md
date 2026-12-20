# @duovita/landing

Static Astro landing page (RU/EN) for DuoVita. Builds and runs without any API.

## Commands

```powershell
pnpm --filter @duovita/landing dev
pnpm --filter @duovita/landing build      # static output in dist/
pnpm --filter @duovita/landing preview
pnpm --filter @duovita/landing typecheck  # astro check
pnpm --filter @duovita/landing test       # scripts/check-content.mjs
```

## Content constraints (enforced by `scripts/check-content.mjs`)

- RU/EN dictionaries in `src/i18n/{ru,en}.mjs` must have identical key sets and no empty values.
- Adults-only copy must be present in both locales (`Только для совершеннолетних` / `Adults only`).
- Forbidden CTAs never appear: `попробовать игровой сценарий`, `поделиться мнением`.
- No research-response consent checkbox (`type="checkbox"`) anywhere in the Astro sources.
- No `fetch(`/`/api/` references: the landing stays static and API-free.
- No fabricated user counts, no "hypothesis" wording and no validity/proven claims.
- Safety copy must not overclaim unimplemented 001 features: present-tense claims such as
  "available immediately" or "reviewed by people" are rejected, and every safety item must state
  its demo/release/planned status explicitly.
- Both locales ship a localized 404 page (`src/pages/404.astro`, `src/pages/en/404.astro`), and the
  header `<nav>` is labelled with `nav.main` instead of the language-switch label.

## 404 pages

`pnpm --filter @duovita/landing build` runs `scripts/postbuild.mjs` after Astro so the output
contains both `dist/404.html` (Russian) and `dist/en/404.html` (English; Astro's directory format
only emits `en/404/index.html`). The server must serve them with a real 404 status: the repository
`infra/Caddyfile` serves them through `handle_errors`: error paths under `/en/*` are rewritten to
`/en/404.html`, every other path to `/404.html`, each with a real 404 status. The production landing
is deployed separately; its vhost must copy the same error routing (documented in
`infra/Caddyfile.prod`).

## Design

Tailwind v4 tokens mirror `packages/ui/src/styles/tokens.css` (the static site does not depend on
the React package). Original inline SVG illustration only — no third-party or fake assets. Dark
mode follows `prefers-color-scheme`; motion respects `prefers-reduced-motion`; focus styles and
skip link are built in. `/` is Russian, `/en/` is English, both cross-linked with `hreflang`.
