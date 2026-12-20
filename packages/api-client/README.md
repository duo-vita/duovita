# @duovita/api-client

Typed DuoVita API client generated with **Orval 8** from the approved contract
(`contracts/openapi.json`) plus a SignalR hub wrapper and contract-faithful test utilities.

## Commands

```powershell
pnpm --filter @duovita/api-client generate   # regenerate src/generated from ../../contracts/openapi.json
pnpm --filter @duovita/api-client typecheck
pnpm --filter @duovita/api-client test
pnpm --filter @duovita/api-client build      # emits declarations to dist/
```

`src/generated/**` is committed and must never be edited by hand. A contract change is a
regeneration, not a code edit.

## Structure

| Path | Purpose |
| --- | --- |
| `src/http.ts` | Custom Orval mutator: fetch with `credentials: 'include'`, `{data,status,headers}` envelope, RFC 7807 `ApiError`. |
| `src/purchases.ts` | Typed adapters that add the required `Idempotency-Key` header and unwrap the envelope. |
| `src/signalr/worldHub.ts` | `/hubs/worlds` wrapper for `purchaseProposed`, `purchaseConfirmed`, `worldUpdated` with automatic reconnect and status callbacks. |
| `src/testing/` | `ContractState` (in-memory contract invariants), `MockApi` (fetch/route mock) and fixtures. Synthetic only. |
| `src/generated/` | Orval output: `auth/`, `worlds/`, `admin/`, `health/`, `model/`. |

## Contract notes

- **Idempotency-Key**: the contract declares a required header (8–128 chars) on
  `POST /api/worlds/{worldId}/purchases` and `POST /api/worlds/{worldId}/purchases/{purchaseId}/confirm`.
  Orval 8.54 resolves the `$ref` into `IdempotencyKeyParameter` but does not thread it through the
  generated signatures, so `proposePurchase` / `confirmPurchase` add it explicitly and
  `isValidIdempotencyKey` validates the length. The contract itself was not modified.
- **SignalR group**: the contract documents group `world:{worldId}` but no client join invocation.
  `createWorldHub` only invokes a method when `joinMethodName` is provided; otherwise it relies on
  server-side group assignment. This is a contract clarification point, not an invented endpoint.
- Responses use the Orval `{ data, status, headers }` envelope; `unwrapData` narrows a successful
  envelope to its payload after non-2xx responses have thrown `ApiError`.

## Test utilities

`ContractState` implements the approved invariants (proposal never debits, confirmation debits
exactly once, only the partner confirms, no negative budget). `MockApi` routes the full contract
with a synthetic `duovita.auth` cookie and is shared by Vitest (`installFetchMock`) and Playwright
(`page.route`). Never use these against real data.
