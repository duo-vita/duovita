# Implementation Plan: Chapter progression and opt-in reminders (#53)

**Branch**: `feature/bundle-52-53-54-55-47-48` | **Input**: specs/004-progression-reminders/spec.md
**Constitution check**: §I synthetic slice, §II server authority/deterministic transitions, §III no pressure/opt-out safety, §IV RU/EN, §V reuse durable infra — PASS.

## Summary

Versioned, durable chapter transition to a curated scenario sequence (data-configured), deterministic exactly-once selection, safe catch-up after downtime on the existing Orleans reminders/outbox infrastructure, and strictly opt-in in-app reminders with quiet hours, IANA time zones, frequency caps, pause/exit/block suppression and localized neutral copy.

## Technical Context

.NET 10 / Orleans / EF Core + PostgreSQL / React client. Reuses: Orleans reminders (already registered in the silo), persisted outbox, idempotency keys, scenario-definition snapshots with hash validation (002).

## Structure Decision

- **Transition state**: `PairProgress` rows (pairKey, sequenceId, sequenceVersion, currentChapterId, nextScenarioId, status) persisted in the migrations schema; transition selection = pure function over (sequence snapshot, completed chapter state) — deterministic and testable. A `TransitionVersion` guard makes concurrent triggers converge to exactly one committed transition (idempotency key = (pairKey, fromChapterId, sequenceVersion)).
- **Sequence data**: curated sequence stored as approved data rows (scenario definition ids in order, version); exhausted/paused → neutral localized state. First entry = the approved first-home scenario.
- **Reminders**: `ReminderSettings` per participant (optIn default false, ianaTimeZone, quietStart/End in participant-local wall-clock, capPerPendingItem) + `ReminderSchedule` rows (pendingItemId, dueUtc UTC, state: pending/delivered/suppressed/cancelled, idempotencyKey). A durable Orleans reminder/job scans due schedules in catch-up; each candidate delivery: re-check opt-in, quiet hours (defer by computing next allowed UTC), pause state, terminal-contact flag (#52) → deliver at most once per pending item (idempotency key per (participant, pendingItem, kind)).
- **Catch-up**: catch-up logic runs from persisted state (not memory): crash mid-catch-up resumes idempotently; concurrent silo/activation protected by Orleans single activation + idempotency keys.
- **API**: `GET /api/progress` (authoritative next step/neutral state for the caller's pair), `GET/PUT /api/reminders/settings` (opt-in, time zone, quiet hours), reminder delivered as in-app SignalR event + persisted in-app item rendered by client. All behind the same membership/consent predicate.
- **Client**: worlds view shows authoritative next step or neutral sequence-complete; settings surface for reminder opt-in/quiet hours with RU/EN localized copy; reminder badge/in-app item with neutral system identity (Life Agent as director).
- **Time zones**: NodaTime for IANA zone handling and quiet-hour math (UTC storage, zoned computation); added as central package reference.
- **Localization**: all new strings RU/EN resources from day one.

## Constitution gates re-check (post-design)

- Deterministic transitions, no LLM generation ✓
- Reminders strictly opt-in, quiet hours, no pressure, no impersonation, stop on exit/block (with #52 flag) ✓
- Reuse Orleans reminders + outbox; no new frameworks ✓

## Complexity tracking

None — one new NodaTime dependency, justified by correct IANA/DST handling.
