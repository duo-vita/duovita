# @duovita/admin

Read-only admin console for the synthetic DuoVita demo (FR-002, FR-004).

## Commands

```powershell
pnpm --filter @duovita/admin dev        # http://localhost:5174
pnpm --filter @duovita/admin typecheck
pnpm --filter @duovita/admin test
pnpm --filter @duovita/admin lint
pnpm --filter @duovita/admin build
```

## Behaviour

- `POST /api/auth/login` with the synthetic account, then `GET /api/auth/me`.
- `RequireAdmin` checks `session.roles.includes('admin')`; a participant session renders the
  localized 403 page (`forbidden.*`) and never requests the admin endpoint.
- `GET /api/admin/worlds` renders a read-only table (world, version, budget, participants,
  purchases). A 403 from the API is mapped to `errors.forbidden`.
- RU/EN switch persisted in `localStorage`; ICU plurals for purchase counts.

The console is intentionally read-only: there are no mutations against `/api/admin/**`.

## Backend

Same proxy contract as the client: `VITE_API_PROXY_TARGET` (default `http://localhost:56932`).
The only admin endpoint in the approved contract is `GET /api/admin/worlds`.
