# Synthetic Membership and Invitation Contract (#50)

## Scope

Internal synthetic identities only. The contract deliberately excludes public registration, email, password, contact details, real profile, photo, external invitation URL and real participant data.

## Session identity

Existing cookie-authenticated synthetic users remain the identity source. `alice` and `bob` may be participants; `mallory` is an outsider; `admin` is never an implicit chapter member. Public minting of `admin` sessions is denied outside Development unless an authorized operator explicitly enables the separate diagnostic switch.

## Invitation creation

`POST /api/pair-invitations`

Request:
- `inviteeUserName`: existing synthetic participant
- `adultConfirmed`: must be `true`
- `privacyAcknowledged`: must be `true`
- `privacyVersion`: supported version
- `locale`: `ru | en`

Rules:
- Authenticated synthetic participant required.
- Inviter cannot invite self or admin.
- Invitation token is random 256-bit, returned once, stored only as SHA-256.
- Short deterministic TTL from server policy.
- One pending invitation per normalized pair/scenario.
- No active chapter is created until the invitee accepts.

Response contains invitation ID, one-time token, invitee display label, expiry and status. The token is test material only and must not be logged.

## Acceptance

`POST /api/pair-invitations/{invitationId}/accept`

Request:
- one-time token
- `adultConfirmed: true`
- `privacyAcknowledged: true`
- `privacyVersion`
- `locale`

Rules:
- Current synthetic identity must equal invitee.
- Pending, unexpired, non-revoked, single-use.
- Repeated accept with the same actor/fingerprint returns the original chapter result.
- Concurrent duplicate acceptance creates at most one chapter.
- Success atomically marks invitation accepted and creates one Feature 002 world with exactly two active memberships, 1,000 DV, the immutable scenario snapshot and zero purchases.

## Decline/revoke

`POST /api/pair-invitations/{id}/decline` and `/revoke` are terminal, actor-authorized and contain no reason disclosure. Revocation is inviter-only; decline is invitee-only. Expiry is represented when read/accepted after the policy time and cannot later become accepted.

## Membership read

Every chapter read, mutation and live subscription receives the authoritative membership snapshot. Active consent version must be valid. `admin` does not bypass ordinary game authorization. Exited membership cannot read private partner state or perform chapter writes.

## Errors

- 400 invalid confirmation/locale/body/token shape
- 401 unauthenticated
- 403 wrong actor, admin-only account or disallowed external operation
- 404 unknown/expired/revoked invitation (without proving which)
- 409 duplicate/stale/concurrent state

All errors use RFC 7807; tokens, hashes and private participant state are omitted.
