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

## Design

Tailwind v4 tokens mirror `packages/ui/src/styles/tokens.css` (the static site does not depend on
the React package). Original inline SVG illustration only — no third-party or fake assets. Dark
mode follows `prefers-color-scheme`; motion respects `prefers-reduced-motion`; focus styles and
skip link are built in. `/` is Russian, `/en/` is English, both cross-linked with `hreflang`.
