# API contract

`openapi.json` is the approved contract for the 001 synthetic vertical slice. The backend implements it and regenerates the document from code; CI fails on a breaking diff. The frontend generates its typed client with Orval from this file.

- Base path: `/api`. Cookie session `duovita.auth` (HttpOnly) issued by `POST /api/auth/login`.
- Synthetic users only: `alice`, `bob` (participants of `demo-world-1`), `mallory` (outsider, must receive 403), `admin` (role `admin`).
- Shared budget starts at 1000 DV. Catalog: `groceries` 80, `flowers` 120, `board-game` 150.
- A proposal never debits. Confirmation by the other participant debits exactly once, updates inventory, bumps the world version and writes the outbox event in the same PostgreSQL transaction. Retries with the same `Idempotency-Key` and concurrent confirmations must not create a second debit.
- Errors use RFC 7807 `application/problem+json`.
- Live updates: SignalR hub `/hubs/worlds`, group `world:{worldId}`, events `purchaseProposed`, `purchaseConfirmed`, `worldUpdated` (payload `SignalRWorldEvent`).
- Health: `/api/health` (aggregate), `/api/health/live`, `/api/health/ready` (database + Orleans).
