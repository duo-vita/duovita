# Quickstart / Acceptance Validation

## Prerequisites

- Approved Issues #49/#50/#51; #52 is not required for synthetic chapter/exit; #46 for hardening the public stand before external access.
- .NET 10.0.405, Node/pnpm versions from repository files, Docker with Linux containers, PowerShell 7, uv.
- Synthetic data only. Never set production credentials in local or stand environment.

## Local build and test

```powershell
cd C:\projects\duovita
dotnet restore DuoVita.slnx
dotnet build DuoVita.slnx -c Release --no-restore
dotnet test DuoVita.slnx -c Release --no-build
pnpm install --frozen-lockfile
pnpm -r typecheck
pnpm -r test
pnpm -r build
pnpm --filter @duovita/client lint
```

## Start isolated synthetic stack

```powershell
Copy-Item .env.example .env
# Set a local synthetic POSTGRES_PASSWORD; no production value.
docker compose up --build -d
curl.exe -fsS http://127.0.0.1:8080/api/health/ready
```

Open `http://127.0.0.1:8080/app/`.

## Issue #50 invitation fixture smoke

1. Sign in as `alice` (synthetic only), accept adult/privacy checkboxes and create an internal invitation for `bob`.
2. Copy the one-time token; it must appear once, never in logs.
3. Sign out; sign in as `bob`; accept the same token with explicit adult/privacy/locale.
4. Both users receive one `first-home` chapter with 1,000 DV, no inventory and exactly two active memberships.
5. Replay, wrong-user, expired, revoked and concurrent accept probes return deterministic results and never create a second chapter.
6. `mallory` cannot enumerate the invitation/chapter. `admin` is not a gameplay override.

## Issue #51 chapter acceptance flow

1. In two independent browser contexts, sign in as Alice and Bob and open the same chapter.
2. Alice submits bed + table with neutral reasons; Bob sees only `partner is ready`, no item/reason data.
3. Bob submits sofa + console. Both sessions reveal the authored lists atomically.
4. Alice proposes table. Balance remains 1,000; Alice has no self-confirm action.
5. Bob confirms. Both show 800 DV and exactly one table. Replaying/concurrent confirmation does not debit twice.
6. Bob proposes console; Alice declines. No budget/reward penalty.
7. Alice proposes sofa; Bob confirms. Balance becomes 500, inventory table + sofa.
8. Alice requests finish; Bob receives the current recap and explicitly agrees. Exactly one keepsake appears.
9. Repeat with a fresh pair/chapter, choose reserve and finish with 1,000 DV/zero items; it must be a successful completion.
10. Test reload, reconnect, direct link, stale recap, finish/confirm/exit races and repeated idempotency key.

## Accessibility/UX

```powershell
pnpm e2e
pnpm --filter @duovita/client e2e
```

Required browser projects: chromium and firefox, two contexts. Verify 360x800, desktop, RU/EN, keyboard-only, screen-reader-equivalent scene controls, reduced motion, direct reload, forbidden, offline/reconnecting and stale action states.

## Contract/content gates

```powershell
bash scripts/ops/openapi-drift.sh
pnpm generate:api
python scripts/validate-scenario.py content/scenarios/first-home/v1/scenario.json
```

Expected: OpenAPI drift clean; generated client has no unexpected diff; scenario schema/content and SHA-256 snapshot deterministic.

## Test-stand deployment

Use the existing `infra/test` process and image lock. Build/export only synthetic immutable images through CI. Deploy to the existing `test.duovita.ru` project after exact commit/CI verification; do not touch another site or production infrastructure.

After deploy:
- `https://test.duovita.ru/app/` loads the Feature 002 chapter flow.
- `/api/health/ready` is 200.
- Alice/Bob chapter flow succeeds with strict TLS.
- Public synthetic `admin` login is 403; ordinary synthetic participant login remains 204.
- Approved low-volume API load returns 429 at the configured limit and recovers in the configured window.
- OpenAPI/Swagger/metrics remain non-public.
- Record revision, CI run, image digests, migration result, synthetic operator steps, rollback and NOT VERIFIED items.

## Cleanup

```powershell
docker compose down -v --remove-orphans
```

Do not delete operator worktrees, host co-tenant data, shared Caddy files, PostgreSQL roles or volumes outside the exact DuoVita test project.
