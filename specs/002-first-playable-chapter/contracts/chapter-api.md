# Chapter API Contract (#51)

## Shared rules

- Cookie authentication required.
- Exactly two active members per chapter.
- No admin gameplay override.
- Every mutation requires `Idempotency-Key` (8–128 chars), actor-scoped.
- State-sensitive mutations require the actor's `expectedVersion`.
- Unknown network result: client refetches before retrying the same idempotency key; never generates a new key for the same action.
- RU/EN display values are data fields; IDs and enums are stable English identifiers.

## Actor-specific read

`GET /api/chapters/{chapterId}` → `ChapterView`

`ChapterView`:
- `chapterId`, `scenarioId`, `scenarioVersion`, `version`, `lifecycle`
- shared `balance`, `currency`, participants, inventory, immutable catalog snapshot
- `self`: private wish state/draft-submission status and valid next actions
- `partner`: readiness/submission status only until reveal
- `revealedWishes`: absent until both submitted; afterward authored immutable lists
- pending proposal and ordered decision history
- finish request and current recap hash/version
- completion/keepsake when completed

No unrevealed partner item IDs/reasons/notes are serialized. No private data is included in API logs.

## Wishes

- `PUT /api/chapters/{id}/wishes` — save explicit server-side submitted list before mutual reveal; body supports 1–2 distinct item IDs with optional approved reason, or `reserveBudget=true`; empty/unsubmitted choice is a 400. This endpoint is not a draft auto-save.
- `DELETE /api/chapters/{id}/wishes` — withdraw submitted wishes while partner has not submitted.

Unsent drafts remain client-local. Once mutual reveal occurs, writes are forbidden.

## Proposals

- `POST /api/chapters/{id}/proposals` — item ID, quantity exactly 1, `expectedVersion`; never debits.
- `POST /api/chapters/{id}/proposals/{proposalId}/confirm` — other participant only; atomic debit/item/event.
- `POST /api/chapters/{id}/proposals/{proposalId}/decline` — other participant only; neutral terminal result.
- `POST /api/chapters/{id}/proposals/{proposalId}/withdraw` — proposer only.
- `POST /api/chapters/{id}/proposals/{proposalId}/suggest-alternative` — other participant only; atomically declines current proposal; response contains no new proposal and the client explicitly opens the catalog.

At most one pending proposal. No timer, expiry or auto-accept in Feature 002 chapters.

## Finish and exit

- `POST /api/chapters/{id}/finish/request` — requires revealed wishes and no pending proposal; captures recap hash/version and the requester's first agreement.
- `POST /api/chapters/{id}/finish/agree` — second participant, same current recap only; creates exactly one completion/keepsake.
- `DELETE /api/chapters/{id}/finish` — requester withdraws, or either participant returns to decisions if current.
- `POST /api/chapters/{id}/exit` — actor-authorized terminal action; cancels pending proposal/finish, blocks later chapter commands and subscriptions, and leaves no reason disclosure.

## Readiness and rate limits

Participant mutation surfaces are rate-limited by authenticated participant when available and by trusted forwarded client address otherwise. Over-limit result is 429 RFC 7807 and never queued. Health, static assets and read-only synthetic demo entry remain usable at the approved low-volume test threshold.

## Live event

`chapterChanged` contains only `{eventId, type, chapterId, version, occurredAtUtc}`. No actor-specific or private state. The client refetches `GET /api/chapters/{id}` and ignores versions lower than the current authoritative version. Group authorization is rechecked on connect/join and after exit by command failure plus reconnect validation.
