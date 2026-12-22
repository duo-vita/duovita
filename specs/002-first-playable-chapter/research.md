# Phase 0 Research: Our First Home

## 1. Authoritative state owner

**Decision**: Extend the existing `World` aggregate and `WorldGrain` to own the chapter lifecycle, membership snapshot, wishes, proposals, budget, inventory, finish request and completion.

**Rationale**: The aggregate already owns the durable economy and single-writer transaction. A second chapter authority would split balance/inventory/finish races across actors and require distributed rollback.

**Alternatives considered**: A separate `ChapterGrain` was rejected because it would create two writers for one user outcome. Event sourcing or a new workflow engine was rejected as disproportionate. Event handlers as authority were rejected because outbox delivery is at-least-once, not a durable source of truth.

## 2. #50 membership boundary

**Decision**: Use a stable participant identity plus a world membership snapshot with active consent and locale. For this delivery, identities are the existing synthetic Alice/Bob fixtures; an invitation/pairing adapter may create an isolated new synthetic chapter, but it never creates real accounts or public onboarding.

**Rationale**: #50 is ready, while #49 explicitly permits an isolated synthetic pair fixture. This satisfies deterministic authorization and invitation/consent invariants without opening the public pilot.

**Alternatives considered**: Reusing `admin` as a gameplay override was rejected. Client-only membership was rejected. Waiting for full real identity/OpenIddict was rejected because external onboarding is outside the approved slice.

## 3. Invitation security

**Decision**: Internal synthetic invitation tokens are generated from at least 256 bits of cryptographic randomness, shown once, stored only as a SHA-256 hash, single-use and expiring. Acceptance requires the invited synthetic identity, adult confirmation, privacy acknowledgement and locale. A normalized pair/instance prevents duplicate active invitations/chapters.

**Rationale**: It implements the approved #50 security properties without collecting email, password, contact details or real profile data.

**Alternatives considered**: Storing a raw token was rejected. Username-only pair creation was rejected because it has no invitation proof. Public links were rejected because #46/#52 do not permit external testers.

## 4. Versioned scenario content

**Decision**: Store the first-home definition in checked-in JSON with a JSON schema. Validate at startup/build and snapshot the definition hash, starting balance, localized catalog and scene references into each new chapter.

**Rationale**: Active chapters must not change when wording, prices or placements are edited later. The chapter is deterministic and reviewable without AI-generated content.

**Alternatives considered**: A mutable static C# catalog was rejected because historic chapters could change. Database-only content editing was rejected as premature LiveOps scope. Per-instance AI generation was rejected for determinism and privacy.

## 5. Wish privacy

**Decision**: Keep drafts local and unsent; persist only explicit submissions. The server stores both submitted lists in authoritative state but returns to each actor only their own data until both submit. After a mutual reveal the immutable projection exposes authored lists to both.

**Rationale**: The UI can support pause/reload while preserving privacy; server validation still orders submission/edit/reveal races.

**Alternatives considered**: Persisting every draft server-side was deferred because it expands private-data retention. Live broadcasting full state was rejected as a leak risk.

## 6. Proposal lifecycle and timers

**Decision**: Reuse purchase commands but add chapter-specific `declined`, `withdrawn` and `cancelled` terminal states. Feature 002 allows at most one pending proposal and never auto-expires or auto-accepts it.

**Rationale**: The approved interaction must not treat silence as consent or penalize absence. Existing 001 expiry behavior remains available only for legacy foundation worlds.

**Alternatives considered**: Reusing timed expiry for chapters was rejected by AC-09 and the approved no-countdown rule. A new payment aggregate was rejected.

## 7. Finish and keepsake

**Decision**: Finish is a request tied to the exact world version/recap hash. The requester supplies the first agreement; the other participant must explicitly agree to the same version. Any state change invalidates the request. The keepsake stores the final inventory/balance snapshot and room presentation reference once.

**Rationale**: It prevents stale late approval and permits savings-only completion without a purchase path.

**Alternatives considered**: A timer, inactivity heuristic, or purchase-derived completion was rejected. A public share link was rejected as private/retention scope.

## 8. Live events

**Decision**: Broadcast a minimal authenticated invalidation event containing only event ID, chapter ID, world version, event type and timestamp. Clients refetch actor-specific state and ignore lower versions.

**Rationale**: It preserves private wish boundaries and reconnect behavior while reusing the existing outbox/SignalR path.

**Alternatives considered**: Broadcasting full chapter state was rejected. Optimistically mutating from a live event was rejected because animation/local state is not authority.

## 9. Exit and #52 boundary

**Decision**: #51 implements explicit chapter exit: cancel pending proposal/finish, mark terminal, deny later writes/subscriptions and preserve confirmed history. Block/report/free-text/moderation semantics remain #52.

**Rationale**: It delivers the required synthetic safety lifecycle without inventing moderation or retention rules.

**Alternatives considered**: Treating exit as logout was rejected because the chapter remains writable. Implementing block/report now was rejected as an unapproved duplicate of #52.

## 10. Test-stand privileged synthetic admin (#46)

**Decision**: Keep participant synthetic login enabled on the stand but deny login of the seeded `admin` role by default outside Development. Add a separate `AllowSyntheticAdminAuth` switch for authorized operator-only diagnostics; do not enable it in the test-stand environment. Apply a server-side per-client fixed-window limit to `/api/*` and return RFC 7807 429 without queueing.

**Rationale**: Caddy reverse proxies from loopback, so host-level IP-based filtering alone cannot distinguish an authorized operator from an untrusted public request. Disabling public admin minting plus forwarded-client limiting is effective before external invitations and does not affect existing participant flow.

**Alternatives considered**: Caddy plugin installation would change pinned image/build scope. A static global IP block was rejected because the stand serves mobile/remote tests and shared hosting. Keeping `admin` publicly reachable was rejected by residual (4).

## 11. Acceptance evidence

**Decision**: Require domain/property tests, PostgreSQL atomicity, Orleans restart, API authorization/privacy, two-browser Playwright, RU/EN/360px/accessibility and a real synthetic test-stand deployment. Every AC-01..AC-12 result must be PASS or explicitly NOT VERIFIED with an owner.

**Rationale**: This is the smallest evidence set that directly verifies the binding criteria instead of proxies.

No external research, third-party answer or upstream solution was used.
