# @duovita/ui

Shared DuoVita UI primitives and design tokens used by the client and admin apps.

## Usage

```ts
import { Button, Card, Alert, Badge, Input, Label, Progress, Spinner } from '@duovita/ui';
```

```css
@import "tailwindcss";
@import "@duovita/ui/styles/tokens.css";
@source "../../../../packages/ui/src";
```

## Design tokens

`src/styles/tokens.css` defines the Tailwind v4 `@theme` palette (canvas, surface, ink, brand,
accent, danger, success), typography, radii and shadows. The same custom properties are overridden
under `[data-theme="dark"]`, so theme switching is a data attribute change. Contrast was chosen for
WCAG AA text on surface/canvas; `prefers-reduced-motion` disables transitions globally.

## Components

Radix-based (shadcn patterns) primitives: `Button` (with `asChild` via Radix Slot), `Card`,
`Badge`, `Alert`, `Input`/`Label` (Radix Label), `Progress`, `Spinner`/`Skeleton`. All interactive
elements ship visible focus rings, accessible names and disabled states; consumers provide
localized labels.

## Commands

```powershell
pnpm --filter @duovita/ui typecheck
pnpm --filter @duovita/ui test
pnpm --filter @duovita/ui build
```
