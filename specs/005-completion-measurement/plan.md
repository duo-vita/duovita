# Implementation Plan: Completion feedback and privacy-safe measurement (#54)

**Branch**: `feature/bundle-52-53-54-55-47-48` | **Input**: specs/005-completion-measurement/spec.md
**Constitution check**: §II server-enforced vocabulary, §III privacy (private answers, no content in events, retention/deletion), §IV RU/EN, §V reuse outbox — PASS.

## Summary

Optional private fixed-choice post-completion feedback (“I'd play another chapter” / “Not now” / “Skip”), a server-enforced minimal event vocabulary with pseudonymous ids, idempotent event emission over the existing outbox, server-configured retention/deletion, and a reproducible aggregate pilot report (counts/distributions, day granularity, minimum cohort size).

## Technical Context

Same stack; events stored in PostgreSQL via the existing outbox pipeline (002 already emits outbox events for purchases/reveals — this formalizes the vocabulary and adds a dedicated event table for the report).

## Structure Decision

- **Feedback**: `ChapterFeedbackAnswers` (chapterId, participantId, choice enum, submittedAtUtc, supersededAtUtc nullable) — one active answer per participant per chapter (unique partial index); re-submission supersedes atomically; skip writes nothing. API `PUT /api/chapters/{id}/feedback` with the enum; contract tests assert the other participant cannot read answers.
- **Event vocabulary**: explicit enum + server-side registry (`ProductEventVocabulary`) validated at emission; unsupported names rejected. Approved minimal set: chapter_created, wish_submitted, wishes_revealed, purchase_proposed, purchase_confirmed, completion_requested, chapter_completed, feedback_submitted, reminder_opt_in_changed (links #53). Approved payload fields only; participant references are pseudonymous synthetic ids.
- **Event store**: `ProductEvents` (idempotencyKey unique, chapterId, eventName enum, participantRef, occurredDayUtc (date), payload JSON constrained to approved fields) fed from the outbox consumer; retries collapse via unique key. Existing chapter outbox events mapped onto the vocabulary rather than inventing parallel streams.
- **Retention/deletion**: retention window constants in options; deletion path removes events and feedback (or reduces to minimal record per spec) as part of chapter deletion + durable cleanup job; tested.
- **Aggregate report**: internal endpoint `GET /api/admin/pilot-report` generating counts/distributions per event name per day over a cohort window, with minimum cohort size enforcement (config), pure query over ProductEvents → reproducible; no person-level rows.
- **Telemetry hygiene**: automated test inspects captured log output for message/wish content during an E2E flow (asserts absence); event payloads validated against an approved-field allow-list in tests.
- **Client**: completion screen gains the optional feedback control (three choices + skip), neutral localized copy, success/changed states; RU/EN resources.
- **Localization**: all strings RU/EN from day one.

## Constitution gates re-check (post-design)

- No scoring/labels/leaderboards (002 FR-020) ✓
- Private answers, never exposed to partner ✓
- No content in events/telemetry/logs; pseudonymous ids only ✓
- Reuse outbox/durable infra, no new analytics stack ✓

## Complexity tracking

None.
