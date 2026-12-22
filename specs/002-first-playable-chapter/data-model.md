# Data Model: Our First Home

## Aggregate boundary

One `World` represents one chapter. `WorldGrain` is the only durable writer. Foundation worlds retain `scenarioDefinitionId = null` and the existing 001 behavior. Feature 002 worlds use `scenarioDefinitionId = first-home` and immutable `scenarioDefinitionVersion = 1`.

## World / Chapter state

| Field | Type | Rule |
|---|---|---|
| WorldId | string <= 64 | Grain key; stable chapter ID |
| Version | long | Monotonic optimistic version for every accepted mutation |
| ScenarioDefinitionId | string? <= 64 | `first-home` for Feature 002; null for legacy 001 |
| ScenarioDefinitionVersion | int? | Positive; immutable for an existing chapter |
| ScenarioSnapshotHash | string? 64 hex | SHA-256 of the validated snapshot |
| ScenarioSnapshotJson | text? | Immutable validated catalog/presentation snapshot |
| Lifecycle | enum | arrival, wishes, decisions, completed, ended |
| Budget | long | Never negative; starts at 1000 |
| Currency | string(2..3) | `DV` in synthetic chapter |
| CreatedAtUtc | instant | Immutable |
| CompletedAtUtc | instant? | Set once for completed chapter |
| EndedAtUtc | instant? | Set once for terminal exit |
| EndedBy | participant? | Private terminal audit, not a blame message |

## Membership

| Field | Rule |
|---|---|
| WorldId | Chapter FK |
| UserName | Existing synthetic directory identity; 32 chars |
| ParticipantId | Stable opaque value for future real identity adapter; synthetic value is not an email |
| DisplayNameRu/En | Localized fixture names |
| Order | 0 or 1 |
| MembershipStatus | invited, active, exited |
| ActiveConsentVersion | Required for active membership |
| AdultConfirmed | Required true for synthetic acceptance; no date of birth collected |
| PrivacyAcknowledged | Required true; versioned notice identifier |
| Locale | `ru` or `en` |
| JoinedAtUtc | Required when active |
| ExitedAtUtc | Set on exit |

Invariant: exactly two distinct members can become active for one chapter; admin is not added implicitly. Every chapter read/write/live subscription queries active membership and active consent.

## Synthetic pair invitation (#50)

| Field | Rule |
|---|---|
| InvitationId | UUID |
| InviterUserName | Authenticated synthetic participant |
| InviteeUserName | Existing synthetic participant, not self |
| PairKey | Sorted normalized pair identity; prevents duplicate active pair invitations |
| TokenHash | SHA-256 hex of a one-time 256-bit random token; token is returned once |
| Status | pending, accepted, declined, revoked, expired |
| ScenarioDefinitionId/Version | Fixed `first-home/1` |
| AdultConfirmed/PrivacyVersion/Locale | Captured for inviter and later for invitee |
| ExpiresAtUtc | Required; short test TTL |
| CreatedAtUtc | Required |
| ResolvedAtUtc | Set on terminal status |
| CreatedWorldId | Set on successful accept |

Rules: only `InviteeUserName` may accept the token; accept is idempotent by token/fingerprint; expiry/revocation/decline are terminal; an unknown token produces indistinguishable 404/400 semantics. A successful accept atomically writes the invitation status and the two-member chapter snapshot.

## Wish submission

| Field | Rule |
|---|---|
| WorldId, ParticipantId | Composite identity |
| SelectionIds | 0–2 distinct item IDs when not reserve |
| ReserveBudget | Mutually exclusive with item selections |
| Reasons | Per selected item; only `comfort`, `fun-together`, `practical`, `i-like-it`, `save-for-later` |
| Status | draft, submitted, withdrawn, revealed |
| DraftVersion | Optimistic version for local/remote race rejection |
| SubmittedAtUtc | Set on explicit submit |
| RevealedAtUtc | Same authoritative event time for both after second submit |

Unsubmitted drafts are client-local and may be preserved in component state/local non-private storage only if cleared on session/logout. Never place partner wishes in a shared live payload before reveal. Once both reveal, this chapter's wishes are immutable.

## Catalog snapshot / inventory

| Field | Rule |
|---|---|
| ItemId | Stable language-independent ID |
| Price | Integer virtual DV |
| NameRu/NameEn | Required localized display names |
| DescriptionRu/En | Required preview description |
| ScenePosition | Stable placement ID |
| Ordering | Integer |

Approved version 1:
- bed 350
- sofa 300
- table-kitchen 200
- game-console 400
- weekend-trip 450
- reserve 0 (choice only, never inventory)

At most one of each inventory item may exist. Quantity is exactly one for a Feature 002 proposal. Existing foundation worlds may retain their previous multi-quantity behavior.

## Proposal / Purchase extension

Existing purchase identity and captured unit/total cost are reused.

`Status` transitions:

```text
pending -> confirmed
pending -> declined
pending -> withdrawn
pending -> cancelled
```

Additional fields: `ExpectedWorldVersion` for the command, `ResolvedBy`, `ResolvedAtUtc`, `Resolution` reason (`declined`, `withdrawn`, `suggest-another`, `exit`). For chapter scenarios, a single partial unique index guarantees no second pending proposal. A confirmed item must not already be in inventory. `Expired` remains reserved for legacy foundation worlds only.

## Finish request

| Field | Rule |
|---|---|
| FinishRequestId | UUID |
| WorldId | One active request at most |
| RecapVersion | Long world version captured at request |
| RecapHash | SHA-256 of stable recap summary |
| RequestedBy | First participant and first agreement |
| SecondAgreedBy | Null until explicit second agreement |
| Status | pending, agreed/completed, withdrawn, cancelled |
| RecapSnapshotJson | Immutable room/budget/inventory/wish-reveal summary |
| RequestedAtUtc / ResolvedAtUtc | Timestamps |

A request is legal only when wishes are revealed, lifecycle is decisions and no proposal is pending. Any accepted state-changing command invalidates/cancels a pending request.

## Completion / Keepsake

One row per completed chapter with `WorldId` unique. Fields: completion ID, final version/hash, balance, immutable inventory snapshot, localized title, private thumbnail/presentation reference, creation time. Exactly one keepsake may be created by the two-agreement transaction.

## Chapter event

Durable minimal fact: event ID, chapter ID, sequence/version, event type, occurred time, structured payload. The transactional outbox carries the same event ID. Live payload never includes private wish/reason/note content.

## Derived actor-specific projection

`ChapterView` combines shared state, current actor actions and the other participant's readiness. Privacy rules:
- before second submit: partner wishes and reasons are absent;
- after reveal: both authored lists are present;
- pending proposal: only action-valid role controls are returned/described;
- after exit: former partner private state and new live membership are absent.

## Concurrency and indexing

- Optimistic world version on every command.
- Partial unique pending proposal index by world.
- Unique active invitation normalized pair index.
- Unique token hash.
- Unique chapter keepsake by world.
- Unique inventory item by world/item.
- Actor-scoped idempotency unique by world/operation/key with fingerprint actor check.
- Ordered chapter events by world/version.
