# Tasks: Completion feedback and privacy-safe measurement (#54)

**Input**: specs/005-completion-measurement (spec.md, plan.md) | **Branch**: feature/bundle-52-53-54-55-47-48
**Depends on**: #52 (messages exist to verify telemetry hygiene), #53 (reminder_opt_in_changed vocabulary entry). Independent implementation; coordinator integrates.

## Phase 3.1 Setup

- [X] T001 EF migration `20261222234231_AddFeedbackMeasurement` (scaffolded, Designer present): unique partial active-answer index, unique idempotencyKey; Up/Down round-trip on :55434.
- [X] T002 ProductEventVocabulary: 9 approved events, per-event field allow-lists, unknown name/field rejected (incl. compatibility_score/leaderboard), salted SHA-256 pseudonymous refs.
- [X] T003 MeasurementOptions: retention 30d feedback / 90d events, MinimumCohortSize=5, day granularity, ValidateOnStart.

## Phase 3.2 Tests first (TDD)

- [X] T004 [P] Feedback tests: choice-set validation, skip→no row/event, ≥30 resubmissions→1 active answer, partner-cannot-read (contract test: no GET exists + OpenAPI exposes PUT only), retention-close 409, contact-prevented 403.
- [X] T005 [P] Event tests: vocabulary enforcement, ≥25 replay/restart→exactly-once ingestion, day-granularity ordering.
- [X] T006 [P] Privacy tests: live scan of captured logs + all payloads for message/wish content + participantRef≠userName; retention/orphan deletion; aggregate reproducibility; min-cohort (5 exposed / 2 withheld).

## Phase 3.3 Core implementation

- [X] T007 PUT /api/chapters/{chapterId}/feedback: grain choice-set validation, atomic supersede, retention/contact-prevention rejection.
- [X] T008 OutboxProductEventIngest: existing outbox events mapped onto vocabulary (6 mappings; invalidations/notifications skipped — no double emission); reminder_opt_in_changed emitted idempotently at #53 settings commit on actual change.
- [X] T009 Retention: MeasurementRetentionService sweep + chapter-deletion hook + orphan sweep (no FKs needed); minimal rows deleted per window.
- [X] T010 GET /api/admin/pilot-report (Admin-gated): counts/distributions per event/day, min-cohort withholding (belowMinimumCohort + empty rows), reproducible pure query.
- [X] T011 Contracts + openapi regen (info preserved verbatim, drift PASS) + Orval regen.

## Phase 3.4 Client

- [X] T012 Completion screen feedback control: 3 approved choices, Skip never calls the API, latest-wins resubmission, 409/403/404 neutral states, aria-live; unit + 6 e2e tests (both browsers); i18n 373=373.
- [X] T013 Live E2E (coordinator): feedback alice another_chapter → change to not_now (latest wins, 2 active answers in DB); bob not_now; invalid choice 400; NO read endpoint exists (405 for participant/outsider); event stream contains only approved vocabulary (wishes_revealed, completion_requested, chapter_completed, feedback_submitted, reminder_opt_in_changed); pilot-report 403 non-admin; retention job runs on schedule (hosted service, unit-tested).
- [X] T014 Localization parity RU/EN (see 003 T017).
- [X] T015 Full suite green (CI-equivalent battery, see 003 T018).

## Dependencies

T001-T003→T004-T006→T007-T010; T011→T012; all→T013-T015.
