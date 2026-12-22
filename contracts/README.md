# API contract

`openapi.json` is the approved contract for the synthetic vertical slice. The backend implements it and regenerates the document from code; CI fails on a breaking diff. The frontend generates its typed client with Orval from this file.

- Base path: `/api`. Cookie session `duovita.auth` (HttpOnly) issued by `POST /api/auth/login`.
- Synthetic users only: `alice`, `bob` (participants of the active synthetic chapters), `mallory` (outsider, must receive 403), and `admin` (administration-only). Feature 002 never grants `admin` an implicit gameplay override.
- Foundation 001 remains compatible: `demo-world-1` starts at 1000 DV with `groceries` 80, `flowers` 120 and `board-game` 150.
- Feature 002 uses an immutable first-home scenario snapshot under `content/scenarios/first-home/v1/`: bed 350, sofa 300, table/kitchen 200, console 400 and trip voucher 450. Saving the full budget is a valid outcome.
- Existing purchases and Feature 002 proposals never debit. Explicit confirmation by the other participant debits exactly once, updates inventory, bumps the world version and writes durable state plus the outbox event in one PostgreSQL transaction. Actor-scoped `Idempotency-Key` retries and concurrent confirmations cannot create a second debit.
- Feature 002 commands require an active two-member chapter and state-sensitive `expectedVersion`. Actor-specific chapter queries omit unrevealed partner wishes; live transport is invalidation-only (`chapterChanged`) and clients refetch private-safe state.
- Errors use RFC 7807 `application/problem+json`.
- Live updates: SignalR hub `/hubs/worlds`, group `world:{worldId}`. Legacy events are `purchaseProposed`, `purchaseConfirmed` and `worldUpdated`; Feature 002 durable event vocabulary is defined in `DuoVita.Contracts.ChapterEventTypes` and its public live invalidation is `chapterChanged`.
- Health: `/api/health` (aggregate), `/api/health/live`, `/api/health/ready` (database + Orleans).

Detailed phase-specific interface design for Feature 002 lives in `specs/002-first-playable-chapter/contracts/`; this file remains the runtime contract index rather than a duplicate requirements document.
