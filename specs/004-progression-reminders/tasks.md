# Tasks: Chapter progression and opt-in reminders (#53)

**Input**: specs/004-progression-reminders (spec.md, plan.md) | **Branch**: feature/bundle-52-53-54-55-47-48
**Depends on**: #52 terminal-contact flag (003 T008) for reminder suppression; #54 vocabulary entry reminder_opt_in_changed (005 T002) for the opt-in event — coordinated by coordinator at integration.

## Phase 3.1 Setup

- [X] T001 NodaTime 3.2.2 central reference + ProgressionOptions/ReminderOptions (ValidateOnStart). [Directory.Packages.props, src/DuoVita.Application]
- [X] T002 EF entities + migration `20261222225552_AddProgressionReminders` (scaffolded, Designer present) incl. seeded core-v1 sequence (first-home, approved snapshot hash); Up/Down round-trip on throwaway Postgres :55433.

## Phase 3.2 Tests first (TDD)

- [X] T003 [P] Transition tests: ≥20-race exactly-one, restart-mid-transition, exhausted→neutral, ≥50-trigger determinism (144/144 Grains.Tests green).
- [X] T004 [P] Reminder tests: default off, 50-firings→1, quiet 0-inside/1-after, opt-out/exit/block→0, pause defer/unpause deliver, 12-interval backlog→1, crash-mid-catch-up == uninterrupted.
- [X] T005 [P] Time-zone tests: Berlin DST gap/overlap, fixed-offset, Moscow sanity; UTC storage unchanged.

## Phase 3.3 Core implementation

- [X] T006 Transition engine: pure selection in Application (framework-free), grain orchestration, idempotency key (pairKey|fromChapterId|sequenceVersion) as PairTransitions PK; sequence data seeded as approved rows.
- [X] T007 Reminder scanner: Orleans ADO.NET reminders (1-min min period), per-delivery checks (opt-in/quiet defer/pause/contact-prevention via #52 flag), unique (participant, pendingItem, kind) idempotency, backlog consolidation.
- [X] T008 Delivery: in-app persisted item + SignalR progressionReminderDelivered via outbox relay; message KEYS only (client renders RU/EN).
- [X] T009 API: GET /api/progress, GET/PUT /api/reminders/settings (+ additive GET /api/reminders); strict predicate; opt-in event emission wired by #54 T002 integration.
- [X] T010 Contracts + openapi regen (pure superset, info preserved, drift PASS) + Orval regen.

## Phase 3.4 Client

- [X] T011 Worlds view: ProgressionPanel next step / sequence-complete / paused (axe + 360px checked).
- [X] T012 Reminder settings: /reminders/settings page, opt-in default off, IANA zone select (Intl, no new dep), quiet hours, 400 mapping neutral.
- [X] T013 In-app reminders: RemindersPanel + live signal, "Life Agent (system)" identity, hidden while opted out.

## Phase 3.5 Integration + E2E

- [X] T014 Live E2E (coordinator): chapter completed → scanner transitioned exactly once (1 PairTransitions row); both participants see identical sequenceComplete state; settings default off → opt-in (Europe/Moscow + quiet hours) → invalid zone 400 → opt-out; reminder_opt_in_changed event emitted on each actual change.
- [X] T015 Localization parity RU/EN (client 365=365 then 373=373 with feedback keys; keys/no-hardcoded suites green); ProgressionPanel/RemindersPanel axe + 360px checks in e2e.
- [X] T016 Full suite green (CI-equivalent battery, see 003 T018).

## Dependencies

T002→T003-T005→T006-T009; #52 T008 blocks T007 delivery checks; T010→T011-T013; all→T014-T016.
