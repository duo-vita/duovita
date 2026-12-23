# Tasks: Safe contextual communication and participant exit (#52)

**Input**: specs/003-participant-safety (spec.md, plan.md) | **Branch**: feature/bundle-52-53-54-55-47-48
**Tests**: xUnit (grain/persistence), Playwright (UI flows), contract tests for cross-participant privacy.

## Phase 3.1 Setup

- [X] T001 [P] Add `ChapterMessages`, `ChapterReports`, `OperatorAuditEntries` entities + EF configuration and migration `20261222222145_AddChapterCommunication` (scaffolded, Designer.cs present), Up/Down round-trip verified on throwaway Postgres. [src/DuoVita.Migrations, src/DuoVita.Infrastructure]
- [X] T002 [P] `ChapterCommunicationOptions` (600, reason codes, rate limit 5/24h, retention) + 4 approved disallowed classes with stable pattern ids, ValidateOnStart.

## Phase 3.2 Tests first (TDD)

- [X] T003 [P] Grain tests: ordering, validation, 4 filter classes, stale-consent/exited/outsider parity, replay idempotency — ChapterMessagingGrainTests + ChapterSafetyFilterTests (Grains.Tests 93 passed).
- [X] T004 [P] Contact-prevention grain tests: exit AND block terminal for both parties, replayed old key rejected `contact_prevented`, concurrent send+exit deterministic — ChapterContactPreventionGrainTests.
- [X] T005 [P] API tests: report flow + reason enum + rate limit 6th→409, non-admin 403 on all admin endpoints, audited evidence/resolve, 404 unknown — ChapterCommunicationApiTests (Api.IntegrationTests 70 passed after drift fix).
- [X] T006 [P] Persistence tests: retention content removal + minimal record + ContentRemoved marker, chapter-deletion cascade vs kept report — ChapterCommunicationPersistenceTests.

## Phase 3.3 Core implementation

- [X] T007 WorldGrain: SendChapterMessage (contact check before replay, seq assignment, filters), BlockChapter; Application services for reports/moderation with atomic store commits. [src/DuoVita.Grains, src/DuoVita.Application]
- [X] T008 Contact prevention: `ContactPreventedUtc` set by exit AND block; consumed by ListWorldsAsync, ListLiveWorldIdsAsync (subscriptions), GetChapterAsync, message history, feedback (coordinator-verified in diff). [src/DuoVita.Grains, src/DuoVita.Infrastructure, src/DuoVita.Domain]
- [X] T009 Deterministic safety filters on send; LogWarning(patternId) only, no content (verified in diff). [src/DuoVita.Grains]
- [X] T010 API: messages GET/POST, reports POST, block POST; admin reports/evidence/resolve with audit entries, RequireAuthorization("Admin"). [src/DuoVita.Api]
- [X] T011 Contracts + openapi.json regenerated (info block "DuoVita API" 0.2.0 preserved; drift PASS) + Orval api-client regen (17/17 tests). [contracts, packages/api-client]
- [X] T012 Retention/deletion: ChapterCommunicationRetentionService + periodic sweep hosted service. [src/DuoVita.Infrastructure]

## Phase 3.4 Client

- [X] T013 Message list + composer (600 counter aria-live), neutral states, RU/EN (43 keys, parity 331=331). [apps/client]
- [X] T014 Report flow: keyboard-accessible per-message entry + ReportDialog, ack + 409/403 localized. [apps/client]
- [X] T015 SignalR chapterMessagePosted listener → authorized refetch; reload reconstructs from server (e2e verified). [apps/client]

## Phase 3.5 Integration + E2E

- [X] T016 Live Compose E2E (coordinator, integrated tree): 3 messages ordered 1-2-3 across sessions; replay same-body 201 / diff-body 409; mallory outsider 403 on read/send/report; admin endpoints 403 non-admin; report ack + rate limit (5 cap, 6th→409); block with expectedVersion → both parties 403 on read/send/chapter + old-key replays rejected `contact_prevented`. SignalR delivery covered by mock-overlay e2e (48→62 passed).
- [X] T017 Localization parity RU/EN: client 373=373 keys, admin 122=122; keys/no-hardcoded suites green in 133-test run.
- [X] T018 Full suite green on integrated tree: dotnet Release build 0W/0E; tests 33+7+84+156=280 passed (incl. OpenAPI drift PASS); pytest/unittest 129 OK (1 skip); pnpm typecheck/lint/build green; unit 2+17+21+133=173; Playwright 62 passed / 4 skipped (opt-in live smoke).

## Dependencies

T001→T003/T004/T006; T002→T009; T003-T006→T007-T012; T011→T013-T015; all→T016-T018. Terminal-contact (T008) is a hard dependency for #53 reminder suppression.
