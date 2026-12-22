# Implementation Plan: Our First Home / Наш первый дом

**Branch**: `feature/49-first-playable-chapter-spec` | **Date**: 2026-12-22 | **Spec**: [spec.md](./spec.md)

**Issues**: #49 specification/UX/plan, #50 synthetic identity/pair membership, #51 playable chapter. #52 remains outside the runtime slice except for the terminal exit contract.

## Summary

Deliver the first complete synthetic cooperative chapter while preserving the current foundation. The existing `World` aggregate and `WorldGrain` remain the single authoritative owner for chapter lifecycle, pair membership snapshot, private wishes, proposals, budget, inventory, finish consent and completion. A versioned first-home scenario snapshot is persisted into each chapter, so later content changes cannot alter an active chapter. The client receives an actor-specific projection and a minimal live invalidation event, then refetches authoritative state. Runtime delivery is synthetic-only: existing Alice/Bob fixtures, no external onboarding, real data, free text, analytics, chat, public profile or compatibility scoring.

## Technical Context

**Language/Version**: .NET 10 / C# nullable, TypeScript strict with React 19

**Primary Dependencies**: ASP.NET Core minimal APIs, Orleans co-hosted silo, EF Core/Npgsql, PostgreSQL 17, SignalR, React/Vite, React Router, TanStack Query, Zustand, i18next/ICU, Phaser 3, Workbox, OpenAPI/Orval

**Storage**: PostgreSQL durable chapter state, immutable scenario snapshot, transactional outbox, actor-scoped idempotency; no second business-state store

**Testing**: xUnit, FsCheck, Testcontainers PostgreSQL, Orleans TestingHost, ASP.NET Core integration tests, Vitest/RTL, Playwright chromium/firefox, axe, Python operational checks, Compose smoke

**Target Platform**: Ubuntu-hosted ASP.NET Core/Orleans + PostgreSQL, Caddy and Docker Compose for the shared synthetic test stand; React PWA at `/app/`

**Project Type**: Existing modular-monolith backend plus React client and static Astro landing

**Performance Goals**: Core participant command returns the visible authoritative state/refetch target within 1 second at 95th percentile on the 4 vCPU/6 GB test target under the existing two-participant smoke load; room interaction remains usable at 360 px

**Constraints**: Exactly two active participants; one pending proposal; quantity one; one copy of each chapter item; no negative balance; no time-based acceptance/expiry in Feature 002; actor-specific privacy; external participant access blocked by #46/#52; no unapproved telemetry or free text; one durable writer per chapter

**Scale/Scope**: One isolated synthetic chapter per accepted pair, active test load of a small operator-controlled fixture set; six catalog options including reserve, four chapter beats, RU/EN, mobile and desktop

## Constitution Check

*Gate before Phase 0 and re-check after Phase 1.*

- **Specification first**: PASS. Issue #49 is owner-approved; AC-01..AC-12 are preserved in `spec.md`; runtime work is traced to #50/#51.
- **Server authority and modularity**: PASS. `WorldGrain` remains sole durable writer for chapter state; domain stays framework-independent; commands, outbox and idempotency commit atomically.
- **Safety and privacy**: PASS for the approved synthetic slice. No real users, free text, chat, analytics, intimate inference or public keepsake; exit terminates chapter writes. Block/report and external safeguards remain #52.
- **Internationalization**: PASS. RU/EN content is versioned, UI strings use ICU, locale-independent IDs are persisted.
- **Reliability and economics**: PASS. PostgreSQL transaction, restart recovery, idempotency and no double spending; test stand only; no production/deletion action.
- **Verification**: PASS if task gates require domain/property, PostgreSQL/Orleans, API authorization, UI/two-context Playwright and deployment checks.
- **Multi-agent delivery**: PASS. Disjoint backend/persistence/frontend scopes are delegated only after contract freeze; coordinator alone owns shared contracts, migrations, generated client and `tasks.md`.
- **Two-stage acceptance**: PASS if exact staged tree/base is independently accepted before commit, and resulting commit receives green required CI before Product Acceptance.

**Result**: no justified violation is required. Do not add a separate chapter/economy writer, external identity provider, event-store platform or new orchestration service.

## Architecture Decisions

### One durable authority

`WorldGrain` owns chapter and economy state. A second chapter aggregate is rejected because budget/inventory/proposal/finish races would require distributed coordination. Existing world IDs remain grain keys; the aggregate gains a `ScenarioDefinitionId` and chapter lifecycle. Foundation worlds without a Feature 002 scenario retain their current behavior.

### Synthetic membership from #50

A stable synthetic participant identity is represented by the existing `SyntheticUser` plus a chapter membership snapshot owned by the world. An internal invitation/pair fixture may activate two existing synthetic users for a new chapter, but this plan does not create real accounts, external registration or profile collection. Every chapter query, command and live subscription re-checks active membership.

### Versioned immutable scenario

`first-home` version `1` is checked into `content/scenarios/first-home/v1/scenario.json`, validated by a chapter-specific schema, and copied into the immutable backend image. At chapter creation the content hash, localized catalog, start balance and scene placement are snapshotted. Confirmation always uses the persisted snapshot, not current files or a live catalog.

### Actor-specific query and live updates

`GET /api/chapters/{chapterId}` returns shared state plus the caller's private state. Unrevealed partner wishes are not serialized to HTML, JavaScript state, logs or live events. SignalR broadcasts only `{ type, chapterId, version, eventId, occurredAtUtc }`; the client refetches the actor-specific projection. Stale or lower versions are ignored.

### Explicit commands and idempotency

Mutations require an actor session, valid membership, a state-specific expected version and `Idempotency-Key`. The key remains scoped to `(chapterId, operation, key, actor)` and records a canonical payload fingerprint and result. A failed/unknown network response must be followed by refetch; clients never generate a replacement key to repeat the side effect.

### Proposal and finish lifecycle

Purchase proposals become `pending -> confirmed | declined | withdrawn | cancelled`. Feature 002 chapters do not expire proposals by timer. Finish uses a unique recap version; one participant requests/first-agrees, the other explicitly agrees, and any state-changing command invalidates the request. Savings-only completion is valid.

### Transaction/outbox boundary

One PostgreSQL transaction commits: world/chapter version, wishes/proposal/finish/keepsake change, idempotency record, durable chapter event and outbox event. A failed transaction changes nothing. A failed notification is retried without re-running the domain command.

## Phase Plan

### Phase 0: Research and contract freeze

1. Confirm the reuse boundary between foundation purchase flow and Feature 002 chapter semantics.
2. Freeze #50 membership snapshot and synthetic invitation/fixture contract.
3. Freeze actor-specific chapter DTOs, command names, expected-version behavior and live invalidation event.
4. Freeze scenario JSON/schema and RU/EN copy inventory.
5. Record exit semantics now; report/block/moderation semantics remain #52.

**Gate**: no unresolved `NEEDS CLARIFICATION`; reviewed scenario and contracts match the accepted `spec.md`.

### Phase 1: Design

- `research.md`: decisions, rationale and rejected alternatives.
- `data-model.md`: entities, validation, state transitions and persistence boundaries.
- `contracts/`: membership fixture, chapter API/DTOs, events and versioned scenario schema.
- `ux.md`: mobile wireframes, state ownership, copy, accessibility and reconnect behavior.
- `quickstart.md`: operator/test steps for local and test-stand synthetic acceptance.

**Gate**: constitution re-check passes and the plan does not change acceptance criteria.

### Phase 2: Implementation (#50/#51)

1. Scenario content/schema validation and membership fixture port.
2. Domain state transitions and scenario-specific invariant tests.
3. EF Core migration, actor-scoped read model, outbox, invitations/membership persistence and indexes.
4. Grain/application commands, API endpoints, authorization and SignalR invalidation.
5. Contract regeneration, Orval client generation and frontend query/mutation state.
6. Chapter UX, room rendering for purchased items, accessible list/control equivalent and RU/EN copy.
7. Two-browser Playwright, domain/property, PostgreSQL/Orleans integration and API privacy tests.
8. Integrated local verification, independent reviews, exact-tree Acceptance Engineer receipt, commit, required CI and synthetic test-stand deploy.

### Delivery Dependencies

- **#50** owns durable synthetic invitation/membership and active-consent fixture; no external onboarding.
- **#51** owns chapter mechanics/UI and synthetic pair verification.
- **#52** owns contextual messaging, block/report/moderation and retention after completion/exit; #51 supplies terminal exit only.
- **#46** continues to block inviting external testers to the public stand.
- **#53/#54** own reminders, next chapters, analytics and persistent private feedback; none are implemented here.

## Project Structure

### Documentation (this feature)

```text
specs/002-first-playable-chapter/
├── spec.md
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── ux.md
├── contracts/
│   ├── chapter-api.md
│   ├── membership-contract.md
│   ├── events.md
│   ├── first-home.v1.json
│   └── scenario-v1.schema.json
├── checklists/requirements.md
└── tasks.md
```

### Runtime source (repository root)

```text
content/scenarios/first-home/v1/scenario.json
src/DuoVita.Domain/
src/DuoVita.Application/
src/DuoVita.GrainInterfaces/
src/DuoVita.Grains/
src/DuoVita.Infrastructure/{Identity,Persistence}
src/DuoVita.Migrations/Migrations/
src/DuoVita.Api/{Endpoints,Hubs,OpenApi,Orleans}
contracts/openapi.json
apps/client/src/{api,components,pages,hooks,i18n,game}
packages/api-client/src/generated/
tests/DuoVita.Domain.Tests/
tests/DuoVita.Grains.Tests/
tests/DuoVita.Api.IntegrationTests/
apps/client/e2e/
```

**Structure Decision**: Extend the existing modular monolith and frontend. Do not add a new service, database, rendering engine or separate contract package.

## Verification Matrix

| Scope | Required evidence |
|---|---|
| Domain | Chapter/wish/proposal/finish state machines, stale version, 100 concurrent/replay probes, savings-only completion |
| Persistence | PostgreSQL transaction rollback, unique pending proposal, one inventory item, one keepsake, idempotency replay/conflict |
| Orleans/API | Restart, actor authorization, outsider/subscription denial, private-wish projection, deterministic exit races |
| Client | RTL route/action tests, reconnect/unknown-result behavior, RU/EN parity, no private response in service worker |
| UX | Two Playwright contexts, 360/desktop, keyboard, reduced motion, axe, direct reload and live refetch |
| Contract | OpenAPI drift clean, Orval generated client clean, scenario schema and scenario snapshot hash verified |
| Deployment | CI success on the exact commit, migrations 0, `/app/` chapter flow on test stand with synthetic Alice/Bob, no external user data |

## Risks and Explicit Non-Goals

- Existing foundation proposal expiry is legacy-only; Feature 002 chapters do not auto-expire proposals.
- Existing UI quantity/note behavior cannot be reused as-is; chapter proposals are quantity one with no free-text reason.
- #50 in this slice activates existing synthetic identities only; no public invitation or real profile is exposed.
- #52 remains required for block/report/moderation and contextual communication. The client may show leave/terminal exit, but must not fabricate those #52 outcomes.
- The immutable scenario snapshot prevents future content from changing price or description in an existing chapter.
- No second chapter, reminder, analytics, chat, real payment, compatibility score or psychological inference is introduced.

## Complexity Tracking

No constitution violations. No additional service, datastore or orchestration runtime is introduced.
