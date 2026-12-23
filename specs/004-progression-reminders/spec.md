# Feature Specification: Chapter progression and opt-in asynchronous reminders / Прогресс глав и опциональные асинхронные напоминания

**Feature Branch**: `feature/bundle-52-53-54-55-47-48`

**Created**: 2026-12-23

**Status**: Ready-approved product scope (owner transition comment on #53: scope and acceptance criteria approved for delivery)

**Input**: GitHub Issue #53 approved body, the product vision Life Agent section, the constitution (§II server authority, §III safety), and Feature 002/#52 contracts.

## Scope and Authority

This specification formalizes the approved #53 proposal exactly: versioned chapter transition rules, durable deadlines, deterministic next-event selection, safe catch-up after downtime, and opt-in asynchronous reminders using the existing persisted Orleans jobs/reminders infrastructure. It does not cover communication (#52), completion feedback/measurement (#54), generative scenario content, external providers, or real personal data.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Understandable next step between chapters (Priority: P1)

After a chapter completes (or a pair finishes with reserve), the system deterministically selects and presents the next step from a small curated scenario sequence: either the next chapter of the sequence or a neutral "sequence complete / sequence paused" state. Transition rules are versioned and durable; the selection is the same for both participants and survives restarts.

**Why this priority**: Returning to a shared story requires a trustworthy, understandable "what's next" without pressure.

**Independent Test**: Complete a chapter, reload from a cold Orleans silo and a fresh browser session: both participants see the same authoritative next step; restarting the silo or racing concurrent transitions produces exactly one transition with no duplicates.

**Acceptance Scenarios**:

1. **Given** a mutually completed chapter, **When** both participants open the worlds view, **Then** both see the same single next step from the curated sequence (or the neutral sequence-complete state), with no urgency or countdown.
2. **Given** the silo restarts between completion and the next visit, **When** either participant returns, **Then** the deterministic next step is unchanged and no duplicate transition was created.
3. **Given** concurrent transition triggers (completion event, catch-up scan, explicit participant action), **When** they race, **Then** exactly one transition commits; the others are idempotent no-ops.

---

### User Story 2 - Opt-in reminders with quiet hours and time zones (Priority: P1)

A participant may opt in to asynchronous reminders about their pending chapter action (e.g. "your pair is waiting for your wishes"). Reminders respect quiet hours in the participant's IANA time zone, are limited in frequency, stop automatically after exit or block (#52), and can be turned off at any time. The Life Agent identity is explicit: reminders are clearly from the system, never impersonating a partner, and never propose romantic or autonomous actions.

**Why this priority**: Reminders drive return visits but must be strictly opt-in and safe.

**Independent Test**: A participant opts in with a time zone; a pending deadline passes outside quiet hours → exactly one reminder is delivered through the durable job pipeline; a duplicate trigger produces no second reminder; opting out stops delivery; exit/block cancels all future reminders.

**Acceptance Scenarios**:

1. **Given** an opted-in participant with a pending personal action and no partner pressure, **When** the durable reminder deadline fires outside their quiet hours, **Then** exactly one neutral reminder (explicit system identity, localized RU/EN) is delivered, and repeated firings produce no duplicates.
2. **Given** the participant's quiet hours, **When** a deadline fires inside them, **Then** delivery is deferred until quiet hours end and then delivered once.
3. **Given** the participant opts out (or exits/blocks per #52), **When** any reminder deadline fires later, **Then** nothing is delivered and the job is cancelled or skipped.
4. **Given** downtime longer than several reminder intervals, **When** the system catches up, **Then** at most one consolidated reminder per participant per pending item is produced — no backlog burst.

---

### User Story 3 - Safe catch-up and deterministic deadlines (Priority: P1)

Chapter deadlines (if any are configured by a scenario) and reminder deadlines are persisted durably; after downtime the system catches up deterministically: no duplicate transitions, no duplicate notifications, no lost state. Deadlines are stored in UTC with participant-local rendering only.

**Why this priority**: This is the reliability backbone the issue names; it must exist before reminders are enabled for anyone.

**Independent Test**: Kill the silo mid-catch-up, restart, and verify the catch-up completes exactly once with identical results to a no-downtime run.

**Acceptance Scenarios**:

1. **Given** persisted deadlines and an abrupt silo stop during catch-up, **When** the silo restarts, **Then** catch-up completes exactly once with the same final state as an uninterrupted run.
2. **Given** two silo replicas (or a replayed activation), **When** catch-up runs concurrently, **Then** Orleans single-activation and idempotency keys guarantee one effect.
3. **Given** any deadline, **When** rendered in the UI, **Then** it shows in the participant's locale and IANA time zone without changing the stored UTC value.

---

### Edge Cases

- A reminder deadline for a participant whose pair exited/blocked: delivery suppressed and job cancelled (#52 FR-106).
- A scenario sequence exhausted: neutral sequence-complete state; no fabricated scenario.
- Catch-up racing an explicit participant action on the same chapter: one authoritative transition; the action result is consistent either way.
- Time-zone change by the participant: stored deadlines unchanged; only rendering and future quiet-hour calculations change.
- Reminder delivery failure (channel unavailable in this slice = in-app only): retried by the durable pipeline with backoff; no duplicate in-app reminder after successful delivery (idempotency key per reminder).
- A participant pauses: reminders suspended for the pause duration, resumed after unpause; pause never auto-accepts or expires anything (002 FR-023).

## Requirements *(mandatory)*

### Functional Requirements

- **FR-201**: Chapter transition rules MUST be versioned and durable: the transition from one completed chapter to the next step of the curated sequence MUST be selected deterministically from persisted state, produce exactly one transition, and survive restarts and concurrent triggers.
- **FR-202**: The curated sequence MUST start with a small approved list (the Feature 002 first-home scenario as the first entry; successors configured as data, not code); an exhausted or paused sequence MUST render a neutral localized state.
- **FR-203**: Safe catch-up after downtime MUST reconcile pending transitions/reminders exactly once using the existing durable jobs/reminders infrastructure (Orleans reminders + persisted outbox/idempotency), with no duplicate effects after crash/restart/replay.
- **FR-204**: Reminders MUST be strictly opt-in per participant, with an explicit localized opt-in/opt-out control; the default MUST be off.
- **FR-205**: Reminders MUST respect per-participant quiet hours (IANA time zone, UTC-stored deadlines, localized rendering) and MUST defer (not drop) deliveries inside quiet hours.
- **FR-206**: Reminders MUST have a configured frequency cap per participant per pending item, MUST consolidate catch-up backlogs into at most one reminder per pending item, and MUST be idempotent per reminder (no duplicates after retry/replay).
- **FR-207**: Reminders MUST stop permanently after exit or block (#52) and MUST be suspended during pause, resuming only on unpause.
- **FR-208**: Reminder content MUST be neutral and localized (RU/EN), MUST explicitly identify the system (Life Agent as director, never a partner), MUST reference only the pending shared action (never invented content), and MUST NOT contain romantic pressure, urgency countdowns, or autonomous decisions.
- **FR-209**: No scenario content may be generated: the reminder and transition text MUST come from approved localized resources; scenario sequence entries MUST be deterministic data with approved snapshots (same snapshot-hash validation as Feature 002).
- **FR-210**: Reminders in this slice MUST be in-app only (delivered as application state/SignalR event rendered by the client); no email/push integration and no external providers.
- **FR-211**: The system MUST NOT impersonate a participant, MUST NOT take autonomous romantic or gameplay actions on anyone's behalf, and MUST NOT penalize absence, opting out, or unresponsiveness.
- **FR-212**: All new participant-visible states (next step, sequence complete, reminder opt-in/out, reminder received) MUST be RU/EN localized, mobile-portrait capable, and accessible (keyboard, no canvas dependency).
- **FR-213**: Integration tests MUST cover restart-mid-catch-up, concurrent transitions, duplicate reminder suppression, opt-out, quiet-hour deferral, and exit/block cancellation.
- **FR-214**: No real personal data, no external personal-data processing, no open-ended generative behavior, no external message channels in this slice.

### Constraints

- Reuse existing durable infrastructure: Orleans reminders, outbox, idempotency keys — no new coordination frameworks (constitution §V).
- Deterministic jobs over LLM behavior; server validates everything (constitution §II, vision Life Agent section).
- Synthetic data only; no real users in this slice.

### Success Criteria *(measurable)*

- **SC-201**: Chapter completion → next step: both participants see the identical authoritative step; restart and concurrent-trigger tests produce exactly one transition (0 duplicates across ≥ 20 race iterations).
- **SC-202**: Reminder correctness: opted-in participant receives exactly one reminder per pending item outside quiet hours; 0 duplicates across ≥ 50 repeated firings; catch-up backlog of ≥ 10 intervals consolidates to 1.
- **SC-203**: Quiet hours: 0 deliveries inside the configured quiet window across the test matrix; deferred delivery occurs once after the window ends.
- **SC-204**: Opt-out/exit/block: 0 reminders delivered after opt-out or terminal contact prevention in all tested cases.
- **SC-205**: Crash-mid-catch-up: final state identical to uninterrupted run; exactly-once effects verified by outbox/idempotency audit.
- **SC-206**: All new UI states localized RU/EN with zero hardcoded strings (i18n parity tests pass).
