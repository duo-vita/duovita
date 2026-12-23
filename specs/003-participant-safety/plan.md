# Implementation Plan: Safe contextual communication and participant exit (#52)

**Branch**: `feature/bundle-52-53-54-55-47-48` | **Input**: specs/003-participant-safety/spec.md
**Constitution check**: §I (test slice), §II (server authority), §III (safety/privacy: immediate block/exit, no message content in telemetry), §IV (RU/EN), §V (engineering gates) — PASS. Synthetic-only, no new infrastructure.

## Summary

Add pair-scoped text messaging to the existing two-participant chapter, with immediate exit/block contact prevention, a minimal admin moderation loop (list/evidence/resolve with audit), deterministic input filters, retention/deletion rules. Text-only; no media, receipts, presence or AI.

## Technical Context

Same stack as 002: .NET 10 / Orleans grains / EF Core + PostgreSQL / React+TS client / SignalR hub. Communication lives in the **ChapterGrain** (single activation per chapter → natural ordering, idempotency and terminal-state enforcement in one place). No new grains required for the slice; moderation uses admin endpoints on the existing API host with an operator audit table.

## Structure Decision

- **Domain/persistence**: new tables via EF migration — `ChapterMessages` (chapterId, senderParticipantId, seq, body ≤600 chars, createdAtUtc), `ChapterReports` (reporterParticipantId, chapterId, reasonCode, messageIds[], status, decisionNote, createdAtUtc, resolvedAtUtc), `OperatorAuditEntries` (actorUserName, action, subjectId, createdAtUtc). Filter configuration stored server-side (`SafetyFilterOptions` with pattern ids).
- **Grain**: ChapterGrain methods SendChapterMessage / ListChapterMessages (paged, ordered by seq) / FileChapterReport; every method runs the same membership+consent predicate as existing reads and additionally rejects when contact prevention (exit/block) applies. Message seq assigned by grain — authoritative ordering.
- **Contact prevention**: extend pair/terminal state so exit + new `block` action set a terminal-contact flag consumed by all chapter read/write/subscribe paths (parity with the ListWorldsAsync/ListLiveWorldIdsAsync strict predicate); reminder/notice surfaces must consult it (#53 dependency).
- **API**: `POST /api/chapters/{id}/messages`, `GET /api/chapters/{id}/messages?afterSeq=&take=` (paged), `POST /api/chapters/{id}/reports`, plus admin `GET /api/admin/reports`, `GET /api/admin/reports/{id}/evidence`, `POST /api/admin/reports/{id}/resolve`. Admin endpoints behind existing admin auth (synthetic stand admin already gated off publicly).
- **SignalR**: message event pushed to the two in-chapter connections only; no read receipts/presence.
- **Retention**: server-configured constants; deletion run as part of chapter deletion path + a durable cleanup job (reuse existing durable jobs infra).
- **Contracts**: extend contracts/openapi.json (regenerate with Orval → api-client; preserve info block).
- **Client**: chapter view gains a message list + composer (600-char counter), neutral ended/blocked states, report flow (pick message(s) + reason from approved set), localized RU/EN via existing i18n resources.
- **Localization**: strings from day one in both locales; no hardcoded copy.

## Constitution gates re-check (post-design)

- Immediate block/exit enforcement server-side — designed in grain + terminal-contact flag (§III) ✓
- No message content in telemetry/logs — filter matches log pattern id only; audit stores ids not bodies ✓
- Moderation evidence access audited ✓
- Neutral non-blaming copy, RU/EN ✓

## Complexity tracking

No constitution violations. Single-slice, no new frameworks.
