# Feature Specification: Completion feedback and privacy-safe measurement / Обратная связь по завершению и измерение с защитой приватности

**Feature Branch**: `feature/bundle-52-53-54-55-47-48`

**Created**: 2026-12-23

**Status**: Ready-approved product scope (owner transition comment on #54: scope and acceptance criteria approved for delivery)

**Input**: GitHub Issue #54 approved body, the product vision metrics section, the constitution (§III privacy, §V evidence), and Feature 002 (US6 optional feedback, FR-019/020) and #53 contracts.

## Scope and Authority

This specification formalizes the approved #54 proposal exactly: optional private post-completion feedback with fixed choices, a minimal event vocabulary for aggregate product reporting, privacy-safe storage and retention/deletion, an aggregate pilot report, and explicit prohibitions (no scoring, no free text, no person-level exposure). It does not cover progression (#53), communication (#52), generative analytics, or real personal data.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Optional private completion feedback (Priority: P1)

After a chapter completes, each participant MAY answer a short private feedback question with fixed choices ("I'd play another chapter" / "Not now" / "Skip"). Answers are non-blocking, private from the other participant, changeable until submission or retention window, and never affect eligibility, score or partner perception.

**Why this priority**: Direct feedback from the approved choices is the core deliverable of #54.

**Independent Test**: Complete a chapter; participant A answers "I'd play another chapter", B skips; B sees no content about A's answer (and vice versa); neither answer changes completion state; re-answering replaces the prior answer; the aggregate counts include A but not reveal who.

**Acceptance Scenarios**:

1. **Given** a completed chapter, **When** a participant opens the completion screen, **Then** an optional, clearly-skippable feedback control is shown once per completed chapter; skipping leaves no answer and no penalty.
2. **Given** an answer submitted, **When** the other participant views any surface, **Then** the answer is invisible to them (no API exposes it at person level, verified by contract tests).
3. **Given** a participant changes their answer before retention closes, **When** they resubmit, **Then** the latest answer wins atomically with no duplicates.

---

### User Story 2 - Minimal event vocabulary and aggregate pilot report (Priority: P1)

The system emits a small, explicitly enumerated set of pseudonymous product events (chapter completed, wish reveal happened, purchase confirmed, feedback answered, etc. — the exact approved vocabulary), stores them privacy-safe, and produces an aggregate pilot report (counts and distributions only) for a completed chapter pilot.

**Why this priority**: Without a defined event vocabulary and aggregate report, product decisions are guesses; without privacy constraints, the events violate the constitution.

**Independent Test**: Play the approved E2E chapter flow; the event stream contains exactly the approved vocabulary entries with pseudonymous ids and no free text; the aggregate report totals match the test run's authoritative counts.

**Acceptance Scenarios**:

1. **Given** the approved two-participant chapter E2E flow, **When** the event stream is inspected, **Then** every emitted event matches the approved vocabulary (no ad-hoc event names) and carries only approved fields with pseudonymous participant ids.
2. **Given** a pilot cohort, **When** the aggregate report is generated, **Then** it contains counts/distributions per event only — no person-level rows, no free text, no exact timestamps finer than the approved day-level granularity.
3. **Given** a participant requests deletion (or retention expires), **When** deletion runs, **Then** their events are removed or reduced to the approved minimal retained record, verified by test.

---

### User Story 3 - Privacy-safe storage, retention and deletion (Priority: P1)

Events and feedback answers are stored with pseudonymous synthetic identifiers, retention windows configured server-side, deletion paths enforced and tested, and no message content, wish content, or free text ever enters telemetry or event payloads.

**Why this priority**: Privacy is a constitutional gate (§III); measurement must not create new exposure.

**Independent Test**: Inspection of storage/telemetry/logs for an entire E2E run shows zero instances of message text, wish text, real identifiers, or person-level scoring; retention and deletion tests pass.

**Acceptance Scenarios**:

1. **Given** a full E2E run with messages and wishes exchanged, **When** telemetry/logs/event payloads are inspected, **Then** they contain no message or wish content and no direct identifiers beyond the approved pseudonymous synthetic ids.
2. **Given** the configured retention window elapses, **When** retention runs, **Then** events and feedback answers are deleted or reduced to the approved minimal record, with tests proving both paths.
3. **Given** the aggregate report, **When** published, **Then** it exposes only aggregate statistics with a minimum cohort size (no report for cohorts smaller than the approved minimum).

---

### Edge Cases

- Feedback submitted concurrently with a participant exit/block: answer is recorded only if it landed before terminal contact prevention; later submissions rejected.
- Answer for a chapter already deleted by retention: submission rejected with neutral localized state.
- Duplicate event emissions (retry/replay): idempotency keys collapse them to one event.
- "Skip" chosen repeatedly: no answer row created or updated; UI remains neutral.
- Both participants answer with the same choice: aggregate counts increment by 2; no pairing information exposed beyond what chapter membership already implies (aggregate only).
- Locale changes mid-flow: stored answers are the raw approved choice enum; rendering is localized at display time.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-301**: Post-completion feedback MUST be optional, private, non-blocking and skippable, offering exactly the approved choice set: “Хочу ещё главу / I'd play another chapter”, “Пока нет / Not now”, “Пропустить / Skip”; the latest submitted answer MUST win atomically with no duplicates.
- **FR-302**: Feedback answers MUST NOT be exposed to the other participant at person level, MUST NOT affect completion eligibility, score, XP, partner perception or progression pressure, and MUST be changeable until the retention window closes.
- **FR-303**: The product event vocabulary MUST be an explicit, reviewed, server-enforced enumeration (approved minimal set covering chapter lifecycle, wish reveal, purchase confirmation, completion, feedback submission, reminder opt-in/out from #53); any event outside the vocabulary MUST be rejected/never emitted.
- **FR-304**: Every event MUST carry only approved fields with pseudonymous synthetic participant identifiers; free text, message content, wish content, exact presence timestamps finer than the approved granularity, and real identities MUST NOT appear in events, telemetry, logs or the aggregate report.
- **FR-305**: Event writes MUST be idempotent (retry/replay collapses to one event) and ordered per chapter; loss or duplication across restarts MUST be prevented by the existing outbox/durable infrastructure.
- **FR-306**: The aggregate pilot report MUST be generated from stored events, contain counts and distributions only (day-level granularity maximum), respect a configured minimum cohort size, and be reproducible from the same stored events.
- **FR-307**: Retention windows for feedback answers and events MUST be server-configured, documented, and enforced with tested deletion paths; deletion MUST remove content and reduce records to the approved minimal retained form without dangling references.
- **FR-308**: No compatibility score, psychological label, leaderboard, attractiveness rating, or purchase/spending/pace-based advantage MAY be computed, stored or displayed (002 FR-020 continues to hold); the aggregate report MUST NOT rank or compare individuals.
- **FR-309**: All participant-visible feedback and event-related surfaces MUST be RU/EN localized with neutral wording; skipping or opting out must never read as failure.
- **FR-310**: No real personal data, no third-party analytics services, no external data sharing; synthetic data only in this slice.
- **FR-311**: Tests MUST cover: privacy of answers between participants, choice-set validation, answer idempotency and replacement, event vocabulary enforcement, event idempotency across replay/restart, retention/deletion, aggregate-report reproducibility, and telemetry-content absence.

### Constraints

- Reuse existing outbox/durable infrastructure for event emission (constitution §V); no new analytics stack.
- Server-side validation of the event vocabulary; client may not invent events (constitution §II).
- RU/EN from day one (constitution §IV).

### Success Criteria *(measurable)*

- **SC-301**: 100% of submitted answers match the approved choice set; 0 answers exposed to the other participant across the contract test suite.
- **SC-302**: Repeated/changed answers produce exactly one stored answer per participant per chapter (0 duplicates across ≥ 30 resubmission iterations).
- **SC-303**: E2E event stream contains 0 events outside the approved vocabulary and 0 instances of message/wish content or direct identifiers (verified by automated inspection of the test run).
- **SC-304**: Replay/restart of event emission yields exactly-once effects (0 duplicate events across ≥ 20 crash/replay iterations).
- **SC-305**: Retention/deletion tests pass for both answers and events; aggregate report reproduces identical totals from the same stored events; minimum-cohort enforcement blocks small cohorts.
