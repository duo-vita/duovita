# Chapter Event Contract

## Durable event envelope

- `eventId`: UUID, deduplication key
- `chapterId`: stable chapter ID
- `version`: monotonic chapter version after mutation
- `type`: stable lowercase event name
- `occurredAtUtc`: ISO-8601 instant
- `payload`: minimal structured content required for projection/audit

## Event types

- `chapterCreated`
- `wishesSubmitted`
- `wishesWithdrawn`
- `wishesRevealed`
- `proposalCreated`
- `proposalConfirmed`
- `proposalDeclined`
- `proposalWithdrawn`
- `proposalCancelled`
- `finishRequested`
- `finishAgreed`
- `finishWithdrawn`
- `chapterCompleted`
- `chapterEnded`

## Privacy rules

- Live payload is invalidation only and does not include wish item IDs/reasons, inventory snapshots, private tokens, invitation tokens or free text.
- Durable domain events may carry the minimum IDs/statuses needed to reconstruct the authoritative chapter; they are not copied to telemetry.
- No exact presence timestamp, message content, personality/compatibility signal or person-level score.
- Outbox publication is at-least-once; consumers deduplicate on `eventId` and ignore lower versions.
