# Tasks: Our First Home / Наш первый дом

**Input**: `specs/002-first-playable-chapter/` (`spec.md`, `plan.md`, `research.md`, `data-model.md`, `ux.md`, `quickstart.md`, `contracts/`)

**Issues**: #49 Spec/UX/plan, #50 synthetic invitation/membership, #51 playable chapter, #46 public test-stand hardening.

**Tests**: Required by the approved acceptance mapping. Add tests before or with each implementation slice and require them to fail/diagnose before the behavior exists where practical.

**Organization**: Setup and foundational contracts precede user stories. US1–US6 map directly to `spec.md`. Parent coordinator is the sole writer of this file and of shared contracts/generated client/migrations.

## Phase 1: Setup (Shared Infrastructure)

- [X] T001 Validate `specs/002-first-playable-chapter/contracts/first-home.v1.json` against `scenario-v1.schema.json` and record the snapshot hash in a deterministic validation test under `tests/DuoVita.Grains.Tests/ScenarioDefinitionTests.cs`
- [X] T002 Copy the approved scenario into the runtime-owned `content/scenarios/first-home/v1/scenario.json` without changing IDs, prices or localized content
- [X] T003 [P] Add the first-home scenario assets directory and original documentable room-upgrade definitions under `content/scenarios/first-home/v1/assets/assets.manifest.json`
- [X] T004 [P] Add a deterministic scenario/schema validator script at `scripts/validate-scenario.py` and wire it to `scripts/tests/test_validate_scenario.py`
- [X] T005 [P] Add `Chapter` event names, API schema vocabulary and generated-client naming notes in `src/DuoVita.Contracts/ApiContracts.cs` and `contracts/README.md`

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: One authoritative world/chapter aggregate, immutable scenario/membership persistence, generated contract and public-stand gates.

- [X] T006 Add `FirstHomeScenario`, `ScenarioCatalogItem`, `ScenarioSnapshot` and validation to `src/DuoVita.Domain/FirstHomeScenario.cs`; enforce `data-model.md` Catalog snapshot item/price/localization/scene/order fields
- [X] T007 [P] Add membership and lifecycle domain values to `src/DuoVita.Domain/WorldMembership.cs`, `ChapterLifecycle.cs` and `ProposalStatus.cs`; cite `data-model.md` Membership fields and Proposal status rules
- [X] T008 [P] Add wish, finish and keepsake value/domain objects in `src/DuoVita.Domain/Wishes.cs`, `FinishRequest.cs` and `ChapterKeepsake.cs`; enforce `data-model.md` WishSubmission, FinishRequest and Completion fields
- [X] T009 Extend `src/DuoVita.Domain/World.cs` with scenario/membership/wish/finish/keepasake ownership while preserving legacy 001 purchase behavior; enforce `data-model.md` World/Chapter state fields
- [X] T010 Add actor-scoped chapter commands, query/gateway response and membership port records to `src/DuoVita.Application/IWorldGateway.cs`, `WorldService.cs` and a new `IChapterMembership.cs`
- [X] T011 Add serialized chapter/wish/finish/invalidation command DTOs to `src/DuoVita.GrainInterfaces/WorldDtos.cs` and interface methods to `GrainInterfaces.cs`; preserve stable Orleans field IDs
- [X] T012 Add world scenario/lifecycle/completion entity fields and owned wish/finish/keepsake tables to `src/DuoVita.Infrastructure/Persistence/Entities.cs`; map constrained fields from `data-model.md` World, WishSubmission, FinishRequest and Completion
- [X] T013 Add synthetic invitation entity and normalized pair uniqueness fields to `src/DuoVita.Infrastructure/Persistence/Entities.cs`; map `data-model.md` SyntheticPairInvitation fields and token-hash-only rule
- [X] T014 Configure EF mappings, indexes, maximum lengths, nullable/enum rules and cascade boundaries in `src/DuoVita.Infrastructure/Persistence/DuoVitaDbContext.cs`
- [X] T015 Generate the EF migration and snapshot under `src/DuoVita.Migrations/Migrations/`; seed only the active Alice/Bob first-home fixture and leave the existing 001 world intact
- [X] T016 Extend `src/DuoVita.Infrastructure/Persistence/WorldStateStore.cs` to atomically synchronize chapter aggregate state, wishes, finish, keepsake, invitation result, outbox and idempotency without a second writer
- [X] T017 Add actor-scoped chapter/invitation read models to `src/DuoVita.Infrastructure/Persistence/WorldReadModel.cs` and private projection helpers; prove unrevealed partner wishes are absent
- [X] T018 Add `AllowSyntheticAdminAuth` and API rate-limit options/validation in `src/DuoVita.Application/Options.cs` and configuration examples in `.env.example` and `infra/test/env.test.example` (#46)
- [X] T019 Add a fixed-window API rate limiter after forwarded-header trust in `src/DuoVita.Api/Program.cs`; partition by authenticated participant when available, otherwise forwarded client address; return RFC 7807 429 without queueing (#46)
- [X] T020 Deny password-less public `admin` synthetic session issuance outside explicit operator opt-in in `src/DuoVita.Application/WorldService.cs`; preserve Alice/Bob/Mallory behavior and add a regression test in `tests/DuoVita.Api.IntegrationTests/AuthSecurityTests.cs` (#46)
- [X] T021 Freeze `contracts/openapi.json` updates for chapter/invitation endpoints, regenerate `packages/api-client/src/generated/`, and add openapi-drift generation evidence

**Checkpoint**: Foundation ready; all chapter commands can rely on one durable writer, actor privacy, #46 safety defaults and the frozen versioned contract.

---

## Phase 3: User Story 1 - Enter a shared first home + #50 pairing (Priority: P1)

**Goal**: Existing synthetic Alice/Bob identities can be paired or use a seeded isolated fixture and enter the same 1,000-DV chapter; outsiders and admin do not receive participant access.

**Independent Test**: Two synthetic sessions receive the same chapter; invitation create/accept is secure and one-time; outsider/admin read, write and subscription probes fail.

- [X] T022 [P] [US1] Add #50 invitation/domain tests in `tests/DuoVita.Domain.Tests/InvitationTests.cs` for token-free domain state, expiry, duplicate acceptance and one active pair
- [X] T023 [P] [US1] Add API integration tests in `tests/DuoVita.Api.IntegrationTests/PairInvitationTests.cs` for Alice invite, Bob-only accept, wrong actor, replay, revoke, expiry and outsider denial
- [X] T024 [US1] Implement cryptographic one-time invitation creation/accept/decline/revoke/expiry in `src/DuoVita.Application/PairInvitationService.cs` and `ISyntheticUserDirectory.cs`; enforce `data-model.md` SyntheticPairInvitation.TokenHash/Status/ExpiresAtUtc/PairKey
- [X] T025 [US1] Implement EF invitation persistence and chapter creation transaction in `src/DuoVita.Infrastructure/Persistence/PairInvitationStore.cs`, `WorldStateStore.cs` and `DependencyInjection.cs`
- [X] T026 [US1] Implement invitation endpoints in `src/DuoVita.Api/Endpoints/PairInvitationEndpoints.cs` with login, adult/privacy/locale validation and no raw token logging
- [X] T027 [US1] Extend `WorldAuthorization.cs` and `SessionContext.cs` to check active chapter membership/consent and never grant admin gameplay override
- [X] T028 [US1] Add `GET /api/chapters/{id}` actor-specific projection in `src/DuoVita.Api/Endpoints/ChapterEndpoints.cs` and `WorldService.cs`
- [X] T029 [US1] Update `src/DuoVita.Api/Hubs/WorldsHub.cs` to authorize chapter groups on connect/join and reject exited/non-member connections
- [X] T030 [P] [US1] Add invitation acceptance UI for synthetic fixtures in `apps/client/src/pages/PairInvitationPage.tsx`, `App.tsx` and localized `ru.json`/`en.json` keys; no external email/profile/password path
- [X] T031 [US1] Add a chapter card/route choice in `apps/client/src/pages/WorldsPage.tsx` and `components/world/WorldCard.tsx` that distinguishes first-home scenario from foundation demo

**Checkpoint**: AC-01 and #50 synthetic-pair criteria pass independently; external onboarding remains unavailable.

---

## Phase 4: User Story 2 - Private wishes and atomic mutual reveal (Priority: P1)

**Goal**: Each participant explicitly submits up to two wishes or reserve; partner content stays private until both submit and reveal is atomic/immutable.

**Independent Test**: First session sees partner readiness only; second submission produces identical authored reveal in two contexts, with no debit.

- [X] T032 [P] [US2] Add wish transition/property tests in `tests/DuoVita.Domain.Tests/ChapterWishTests.cs` for max two, distinct IDs, reserve exclusivity, withdraw and immutable reveal
- [X] T033 [P] [US2] Add private-projection integration tests in `tests/DuoVita.Api.IntegrationTests/ChapterPrivacyTests.cs` proving item/reason absence before reveal for API and SignalR invalidation
- [X] T034 [US2] Implement submit/withdraw/edit/reveal ordering in `src/DuoVita.Domain/World.cs` using `data-model.md` WishSubmission.SelectionIds/ReserveBudget/Reasons/Status/DraftVersion
- [X] T035 [US2] Add wish commands and retry/fingerprint handling in `src/DuoVita.Application/WorldService.cs`, `IWorldGateway.cs`, `src/DuoVita.Grains/WorldGrain.cs` and `WorldDtos.cs`
- [X] T036 [US2] Add wish HTTP endpoints and actor projection in `src/DuoVita.Api/Endpoints/ChapterEndpoints.cs`; update SignalR invalidation to `chapterChanged`
- [X] T037 [US2] Add wish mutations/queries in `apps/client/src/api/mutations.ts` and `queries.ts`, preserving one idempotency key during unknown-result recovery
- [X] T038 [P] [US2] Implement six-card private wish selection, optional neutral reason chips and local unsent draft in `apps/client/src/components/chapter/WishList.tsx`
- [X] T039 [P] [US2] Implement waiting/reveal UI and equal authored cards in `apps/client/src/components/chapter/WishReveal.tsx`
- [X] T040 [US2] Add RU/EN wish/wait/reveal strings to `apps/client/src/i18n/locales/{ru,en}.json` and parity tests in `src/i18n/i18n.test.ts`

**Checkpoint**: AC-02 passes with no partner private-state leak and no debit.

---

## Phase 5: User Story 3 - Shared proposal and atomic purchase (Priority: P1)

**Goal**: One quantity-one item may be proposed, declined/withdrawn/confirmed exactly once; refusal has no penalty and room state updates from authority.

**Independent Test**: A proposes table 200, B confirms once => 800 + one table; concurrent/replayed confirm cannot double-charge; decline/suggest-alternative preserve balance.

- [X] T041 [P] [US3] Add chapter proposal property/concurrency tests in `tests/DuoVita.Domain.Tests/ChapterProposalTests.cs` for one pending, one copy, quantity one, version/price and no negative budget
- [X] T042 [P] [US3] Add PostgreSQL atomicity/race tests in `tests/DuoVita.Grains.Tests/ChapterStoreAtomicityTests.cs` and update existing `WorldStateStoreAtomicityTests.cs`
- [X] T043 [US3] Implement pending/declined/withdrawn/cancelled chapter transitions in `src/DuoVita.Domain/PurchaseStatus.cs`, `Purchase.cs` and `World.cs`; retain legacy expiry only for foundation worlds
- [X] T044 [US3] Add decline/withdraw/suggest-alternative grain commands, application methods and actor checks in `IWorldGateway.cs`, `WorldService.cs` and `WorldGrain.cs`
- [X] T045 [US3] Add chapter proposal endpoints in `ChapterEndpoints.cs`; validate persisted scenario snapshot price/version and prohibit free-text chapter proposals
- [X] T046 [US3] Replace overdue expiry in Feature 002 chapter flows by checking scenario policy in `src/DuoVita.Worker/Reconciliation/OverdueReconciliationService.cs` and `OutboxStore.cs`
- [X] T047 [US3] Add role-specific proposal decision UI in `apps/client/src/components/chapter/ProposalCard.tsx` with confirm/decline/suggest/withdraw actions and no self-confirm
- [X] T048 [US3] Add one-item chapter catalog/preview UI in `apps/client/src/components/chapter/ChapterCatalog.tsx` and disable unaffordable/owned choices without misrepresenting proposals
- [X] T049 [US3] Update Phaser room rendering and accessible item list in `apps/client/src/game/ApartmentScene.ts`, `components/world/ApartmentGame.tsx` and chapter room components to reflect server inventory positions
- [X] T050 [US3] Add focused RTL tests in `apps/client/src/pages/FirstHomeChapterPage.test.tsx` for proposal no-debit, partner confirm, decline and suggest-another

**Checkpoint**: AC-03, AC-04 and AC-05 pass with exact balance/item invariants.

---

## Phase 6: User Story 4 - Mutual finish and keepsake (Priority: P1)

**Goal**: Two explicit agreements to the same current recap complete once, including 1,000-DV/zero-purchase savings-only outcome, and create one private keepsake.

**Independent Test**: One participant requests finish, stale recap is rejected after state change, two current agreements create one completion; savings-only produces identical completion status.

- [X] T051 [P] [US4] Add finish/recap/keepsake domain tests in `tests/DuoVita.Domain.Tests/ChapterCompletionTests.cs` for stale versions, one completion, and savings-only success
- [X] T052 [P] [US4] Add Orleans restart and race tests in `tests/DuoVita.Grains.Tests/ChapterCompletionGrainTests.cs` for finish vs proposal/confirm/exit ordering
- [X] T053 [US4] Implement finish request, withdrawal, return-to-decisions, second agreement and unique keepsake in `src/DuoVita.Domain/World.cs`, `FinishRequest.cs` and `ChapterKeepsake.cs`; enforce `data-model.md` FinishRequest.RecapVersion/Hash/Snapshot and Completion uniqueness
- [X] T054 [US4] Add finish commands/endpoints/gateway mapping in `WorldService.cs`, `WorldGrain.cs`, `WorldDtos.cs` and `ChapterEndpoints.cs`
- [X] T055 [US4] Persist finish request/keepsake/event in `WorldStateStore.cs` and projection in `WorldReadModel.cs` within the same transaction
- [X] T056 [P] [US4] Add recap/finish UI in `apps/client/src/components/chapter/FinishRecap.tsx` and stale-recap recovery copy
- [X] T057 [P] [US4] Add completion/keepsake and private non-persisted continuation placeholder in `apps/client/src/pages/ChapterCompletePage.tsx`; do not reveal partner feedback
- [X] T058 [US4] Add RU/EN completion strings and tests for savings-only messaging in `apps/client/src/i18n/locales/{ru,en}.json` and `ChapterCompletePage.test.tsx`

**Checkpoint**: AC-06 and AC-07 pass, including zero purchases and 1,000 DV.

---

## Phase 7: User Story 5 - Pause, return, terminal exit and safe recovery (Priority: P2)

**Goal**: Reconnect reconstructs state; exit deterministically terminates chapter work; no later write/contact/notification succeeds.

**Independent Test**: Disconnect/reload/restart mid-proposal/finish preserves state; exit/confirm race yields one ordered result and no later action.

- [X] T059 [P] [US5] Add exit/reconnect domain and Orleans tests in `tests/DuoVita.Domain.Tests/ChapterExitTests.cs` and `tests/DuoVita.Grains.Tests/ChapterExitGrainTests.cs`
- [X] T060 [P] [US5] Add API/SignalR security tests in `tests/DuoVita.Api.IntegrationTests/ChapterExitSecurityTests.cs` for exited-member denial and stale subscription failure
- [X] T061 [US5] Implement terminal exit/cancellation in `World.cs`, `WorldGrain.cs`, `WorldService.cs` and `ChapterEndpoints.cs`; retain #52-only block/report as excluded
- [X] T062 [US5] Invalidate group reads/commands after exit and emit only private-safe `chapterEnded` invalidation in `WorldsHub.cs` and `SignalRWorldEventPublisher.cs`
- [X] T063 [US5] Add reconnect/unknown-result refetch logic and lower-version ignore in `apps/client/src/hooks/useWorldLiveUpdates.ts`, `useChapterState.ts` and query keys in `api/queries.ts`
- [X] T064 [P] [US5] Add `Pause`, `Leave chapter` and terminal exit screen in `apps/client/src/components/chapter/SafetyMenu.tsx` and `ChapterEndedPage.tsx`
- [X] T065 [US5] Add explicit recovery states for forbidden, unavailable, offline, stale decision and scene failure in `FirstHomeChapterPage.tsx` and `feedback/` components

**Checkpoint**: AC-08 and AC-09 pass; #52 remains the owner of block/report/moderation semantics.

---

## Phase 8: User Story 6 - Accessible RU/EN mobile chapter (Priority: P2)

**Goal**: The complete chapter is usable at 360 px and desktop with keyboard, screen-reader-equivalent controls, reduced motion and RU/EN.

**Independent Test**: Two browser contexts complete RU/EN flow, direct reload, reduced motion and axe checks; room state is readable without Phaser.

- [X] T066 [P] [US6] Add the first-home route shell and current-action presenter in `apps/client/src/pages/FirstHomeChapterPage.tsx` and `components/chapter/ChapterShell.tsx`
- [X] T067 [P] [US6] Add accessible item/room alternative and focus/live-region behavior in `apps/client/src/components/chapter/ChapterRoom.tsx` and `ApartmentGame.tsx`
- [X] T068 [US6] Add RU/EN chapter copy, locale-aware DV formatting and number/plural tests in `apps/client/src/i18n/locales/{ru,en}.json`, `lib/format.ts` and `i18n/*.test.ts`
- [X] T069 [US6] Add mobile/landscape/reduced-motion styling in `apps/client/src/styles/app.css` without hardcoded scene-only contrast tokens
- [X] T070 [P] [US6] Add Playwright two-context flow and isolated fixtures in `apps/client/e2e/first-home.spec.ts` and `e2e/fixtures.ts`
- [X] T071 [US6] Add Playwright checks for 360x800, desktop, keyboard, axe, reload, stale action, reduced motion, RU/EN and no partner leak in `apps/client/e2e/first-home.spec.ts`
- [X] T072 [P] [US6] Add service-worker/cache regression proof in `apps/client/vite.config.ts` and `apps/client/src/lib/apiBase.test.ts` proving chapter/private/invitation responses are NetworkOnly

**Checkpoint**: AC-10 passes; AC-11 privacy/no-scoring/no-free-text is tested in UI and API.

---

## Phase 9: #46 Test-Stand Safety and Operational Gate (Parallel, disjoint infrastructure slice)

- [X] T073 [P] Add rate-limit/auth-option tests in `tests/DuoVita.Api.IntegrationTests/RateLimitTests.cs` and `AuthSecurityTests.cs`: participant flow stays available, admin is 403, approved burst returns 429/recovery (#46)
- [X] T074 Update `infra/test/env.test.example`, `infra/test/compose.test.yaml` and `infra/README.md` to set/describe disabled public admin and low-volume API limit without exposing private values (#46)
- [X] T075 Add operational safety checks and rollback evidence to `scripts/ops/deploy-test.sh` for admin denial, rate limit 429, TLS, exact revision and co-tenant isolation (#46)
- [X] T076 [P] Add Python contract/property tests for the new deploy checks in `scripts/tests/test_deploy_test_script.py` and `scripts/tests/test_shared_host_test_stand.py` (#46)

**Checkpoint**: #46 can be accepted independently after its own local/remote/staging evidence, without depending on chapter gameplay.

---

## Phase 10: Integrated Verification, Reviews, Acceptance and Deployment

- [X] T077 Run scenario validation, OpenAPI drift, Orval generation and `git diff --check` for the exact integrated candidate
- [X] T078 Run full .NET restore/build/test with AC-01..AC-11 domain, persistence, Orleans, API and scenario tests; record exact failures and results
- [X] T079 Run `pnpm -r typecheck/test/build`, client/admin lint, Chromium+Firefox two-context Playwright and accessibility checks
- [X] T080 Run Docker Compose synthetic stack, migrations, live chapter smoke, #46 rate-limit/admin gates and two-browser live test on an isolated database
- [X] T081 Run native Android/iOS build gates or document exact NOT VERIFIED prerequisites; do not claim a pass without evidence
- [X] T082 Update `apps/client/README.md`, `contracts/README.md`, `infra/README.md` and root `README.md` with the deployed chapter entry, synthetic access and residuals
- [X] T083 Run independent Code Reviewer, security review and UI Reviewer concurrently on the integrated diff; fix all BLOCKER/HIGH findings and repeat affected checks
- [X] T084 Stage the exact candidate, run `scripts/commit_gate.py snapshot`, rerun locally runnable CI-equivalent checks against the staged tree, and dispatch Acceptance Engineer for AC-01..AC-12 and #46 criteria
- [X] T085 After independent acceptance only: commit through the installed hook, verify `HEAD^{tree}`, push and wait for required remote CI success
- [X] T086 Export/download the accepted push-run image artifact, transfer with `SHA256SUMS`, run `scripts/ops/deploy-test.sh` on the existing stand, verify migrations/health/routes/synthetic chapter and #46 gates, and record revision/digests/rollback/NOT VERIFIED
- [ ] T087 Publish the exact-candidate engineering reports for Issues #49/#50/#51/#46 and transition to Product Acceptance only after green required CI and verified test-stand evidence

---

## Dependencies & Execution Order

- T001–T005 establish immutable content and contract terminology.
- T006–T021 are blocking foundation for all runtime stories.
- #50 entry (US1) depends on T010–T017 and invitation persistence; US2–US6 depend on US1 chapter identity and projection.
- US3 depends on US2 and the scenario snapshot; US4 depends on US3 authority; US5 can integrate after proposal/finish transitions; US6 consumes the frozen contract and can parallelize component/layout work after T021.
- #46 T073–T076 is parallel with chapter UI after T018–T020 and T074; it must not rewrite chapter contracts/migrations.
- T083–T087 are strictly serial acceptance/deploy/handoff gates.

## Parallel Opportunities

- T002/T003/T004 can run in parallel after scenario contract freeze.
- T006/T007/T008 are disjoint domain files but converge before T009.
- #46 T073/T076 may run in parallel with US5/US6 after shared options are merged.
- UI components T030/T038/T039/T047/T048/T056/T057/T064/T066/T067 can be parallel only if they own disjoint files and import frozen generated types.
- Shared files `World.cs`, `WorldGrain.cs`, `WorldService.cs`, migrations, `contracts/openapi.json`, generated client, `tasks.md` and lockfiles are single-owner.

## Implementation Strategy

### MVP first

1. Complete T001–T021.
2. Complete US1 + US2 with Alice/Bob privacy fixture.
3. Validate the pair/reveal slice independently before proposals.
4. Add US3, then US4, then terminal exit and accessibility.
5. Integrate #46 before public stand deployment.

### Incremental integrated release

- Slice A: Spec/UX/plan + generated #50 membership contract.
- Slice B: Invitation/fixture + arrival + private wish reveal.
- Slice C: Shared proposal/room update.
- Slice D: Mutual finish/keepsake and terminal exit.
- Slice E: #46 hardening, full CI, exact-tree acceptance, deploy and product handoff.
