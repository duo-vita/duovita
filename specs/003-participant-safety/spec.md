# Feature Specification: Safe contextual communication and participant exit / Безопасное контекстное общение и выход участника

**Feature Branch**: `feature/bundle-52-53-54-55-47-48`

**Created**: 2026-12-23

**Status**: Ready-approved product scope (owner instructed PM/Codex to move remaining Specification issues to Ready; "Current issue scope and acceptance criteria are approved for delivery" — insider MEMBER transition comment on #52)

**Input**: GitHub Issue #52 approved body, the DuoVita constitution (§III Safety and privacy), the product vision safety section, and the approved Feature 002 chapter contracts (specs/002-first-playable-chapter).

## Scope and Authority

This specification formalizes the approved #52 proposal exactly: enable useful conversation around a shared activity with enforceable consent and basic safety from the start. It covers only what #52 names: pair-scoped text communication tied to the active consenting pair and the shared chapter context, leave/block/report, minimal moderation workflow with access-controlled evidence and retention rules, and misuse testing. It does not cover chapter progression (#53), completion feedback/measurement (#54), media upload, voice, public chat, AI moderation, real-user onboarding, or real personal data.

Text-only initial version. Free text remains disabled at the chapter-wish level (Feature 002 FR-006); this feature introduces the separately approved, bounded communication channel that FR-006 deferred to.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Send and receive contextual messages inside the active chapter (Priority: P1)

Two participants with an active, fully-consented membership in the same chapter exchange short text messages scoped to that chapter. Messages render in both sessions, persist across reload/reconnect, and are visible to nobody else.

**Why this priority**: The communication channel is the product value; everything else in #52 constrains it.

**Independent Test**: Two consenting participants exchange messages in an isolated chapter; a third session (outsider, exited former partner, or stale-consent member) receives 403 on every read/write/subscription attempt, including replays of old session cookies.

**Acceptance Scenarios**:

1. **Given** two active consenting participants in one chapter, **When** one sends a text message, **Then** the other sees it in order with authoritative timestamps, and reload/reconnect reconstructs the same history from the server.
2. **Given** a participant with stale consent, stale privacy policy, exited membership, or no membership, **When** they read, send, or subscribe to the chapter communication, **Then** access is forbidden and nothing is persisted or delivered.
3. **Given** a message longer than the approved limit or containing disallowed content classes (deterministic server-side filters only in this slice), **When** it is submitted, **Then** it is rejected with a localized validation problem and nothing is persisted.

---

### User Story 2 - Leave, block and report immediately stop contact (Priority: P1)

A participant can leave the chapter (existing Feature 002 terminal exit), block the former partner, and file a report. Block/exit immediately prevent further contact and unauthorized notifications for both parties, including stale sessions and command replays; withdrawal carries no penalty.

**Why this priority**: The constitution (§III) requires block/report/exit to be immediate and non-punishing; the communication feature must be safe before it is useful.

**Independent Test**: Participant A exits and blocks; B's subsequent sends, reads, and any in-flight or replayed commands receive definitive rejections; no notification, reminder or message from A ever reaches B afterwards; both retention and evidence access follow the rules in User Story 3.

**Acceptance Scenarios**:

1. **Given** A exits and blocks B, **When** B attempts to send, read history, or subscribe, **Then** every attempt is rejected with a neutral localized state, and no new message from A is ever delivered to B — including messages A sent earlier that B has not yet fetched, which become inaccessible per the contact-prevention rule.
2. **Given** a stale session of B replays an old send command with a valid old idempotency key, **When** the command reaches the grain, **Then** it is rejected as terminal-contact-prevented without side effects.
3. **Given** either participant files a report, **When** it is submitted, **Then** it is stored with minimal evidence (message ids, reporter id, reason code — not full transcripts in telemetry), acknowledged in the UI, and does not by itself restrict the other party.

---

### User Story 3 - Minimal moderation workflow with controlled evidence and retention (Priority: P2)

An operator (admin role on the synthetic stand) can list reports, view evidence for a report through an access-controlled admin surface, and resolve the report with a decision note. Retention and deletion rules are explicit and enforced: messages and reports have defined retention windows; deletion of a chapter removes its messages; evidence access is audited.

**Why this priority**: A moderation loop must exist from the start, but manual human workflow is enough for the synthetic slice; no AI moderation is approved.

**Independent Test**: An admin lists reports, opens evidence for one report (audit entry recorded), resolves it; a non-admin receives 403 on the same surface; retention/deletion behavior is verified by test.

**Acceptance Scenarios**:

1. **Given** a filed report, **When** an admin opens the moderation surface, **Then** they see the report with referenced evidence (message ids, reason, reporter) and every evidence access is recorded in an operator audit trail.
2. **Given** a non-admin session, **When** it calls any moderation endpoint, **Then** access is forbidden.
3. **Given** the approved retention window elapses (or a chapter is deleted), **When** retention/deletion runs, **Then** messages and resolved-report evidence are deleted or reduced to the approved minimal record, and this is covered by tests.

---

### Edge Cases

- Concurrent send + exit: one deterministic result; the send either lands before terminal exit or is rejected afterwards; no partial delivery.
- Block during an in-flight send by the other party: the in-flight command is rejected at commit time; no notification is emitted.
- Replay of an old accepted send idempotency key after contact prevention: rejected without a new message.
- Report of a message that was deleted by retention: the report keeps its record with a "content no longer retained" marker rather than dangling references.
- both participants blocked each other simultaneously: both see the neutral ended state; no contradictory UI.
- Messages in RU/EN/locale-neutral content are stored as sent (text-only, UTF-8), rendered verbatim; the UI chrome around them is localized.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-101**: Communication MUST be scoped to exactly the two participants of one active, fully-consented chapter (same membership predicate as chapter reads: active status, current consent/privacy versions, adult/privacy acknowledgments, no exit); every read, send and live subscription MUST re-verify this server-side.
- **FR-102**: Messages MUST be text-only with an approved maximum length (600 characters) and MUST reject empty, whitespace-only, or over-limit submissions with localized validation problems.
- **FR-103**: Deterministic server-side input safety filters MUST reject and never persist submissions matching the disallowed classes configured for this slice; filters are configured server-side, logged by pattern id only (never message content in telemetry), and tunable without code changes.
- **FR-104**: Message history MUST be delivered in authoritative order, persist across reload/reconnect, and reconstruct from server state (no client-only history).
- **FR-105**: Exit (terminal) and block MUST each immediately prevent all further contact: sends, reads, history, and live subscriptions by either former participant MUST be rejected; already-persisted history MUST become inaccessible to the blocked pairing per the contact-prevention rule.
- **FR-106**: Block/exit MUST prevent unauthorized notifications and reminders for the protected participant; a blocked pairing MUST be excluded from any reminder targeting (#53 must honor this).
- **FR-107**: Replay, duplicate and stale commands (including old idempotency keys) MUST be idempotent or definitively rejected after contact prevention, with no partial writes.
- **FR-108**: A participant MUST be able to file a report referencing specific messages with a reason from an approved neutral reason set; report submission MUST be acknowledged, non-punishing to the reported party by itself, and rate-limited per participant.
- **FR-109**: Reports MUST store minimal evidence: referenced message ids, reporter, reason code, timestamps; full message content MAY be retained in the evidence store under access control but MUST NOT appear in telemetry, logs, or analytics.
- **FR-110**: A moderation surface MUST allow admins (only) to list reports, open evidence, and resolve reports with a decision note; every evidence access MUST be recorded in an operator audit trail; non-admin access MUST be forbidden.
- **FR-111**: Messages, reports and evidence MUST have defined retention: unresolved reports retain evidence until resolution plus the approved window; resolved reports retain the minimal record; chapter deletion MUST remove messages and evidence according to the same rules. Retention constants MUST be server-configured and tested.
- **FR-112**: The moderation state MUST NOT be exposed to participants beyond their own report submission and its submitted state; no public report counters or status of others.
- **FR-113**: All participant-visible states and actions (send, history, blocked/ended, reported, moderation ack) MUST be RU/EN localized with neutral, non-blaming wording; no urgency or pressure cues.
- **FR-114**: The feature MUST NOT add public chat, media upload, voice, typing indicators, read receipts, presence timestamps, or AI moderation in this slice.
- **FR-115**: Real user data MUST NOT be used; all fixtures synthetic; no free text beyond the message body itself is collected.

### Constraints

- Server authority (constitution §II): authorization, filtering and ordering decided server-side; clients render.
- Atomic writes + idempotency on sends; outbox pattern for any notification-producing event.
- No message content in telemetry or logs (constitution §III); pattern ids only for filter matches.
- RU/EN from day one (constitution §IV).

### Success Criteria *(measurable)*

- **SC-101**: Two consenting participants exchange ≥ 20 messages in a chapter with correct ordering across reload and reconnect; 0 misordered or lost messages.
- **SC-102**: All outsider/stale/exited/block/exit access attempts receive definitive rejections; 0 leaks across ≥ 10 adversarial cases (replays, stale cookies, concurrent exit+send).
- **SC-103**: Disallowed-content classes are rejected with 0 persisted messages across the approved test set; filter matches log pattern ids only (verified by log inspection).
- **SC-104**: A block/exit immediately stops all delivery: 0 messages, notifications, or subscription events reach the protected participant afterwards.
- **SC-105**: Admin moderation flow completes end-to-end (list → evidence → resolve) with audit entries; non-admin attempts 403 in all cases.
- **SC-106**: Retention/deletion rules verified by tests; deletion removes message content while preserving the minimal report record.
