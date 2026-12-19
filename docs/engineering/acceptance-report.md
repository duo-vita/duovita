# Acceptance report template (copy into PR comment)
Use one report per phase and exact candidate. Not a source of requirements. Reference existing Spec Kit identifiers; no duplicate requirements document.

- Issue / feature spec path and approved spec revision:
- Phase: Copilot engineering / PM-Codex product
- Candidate commit SHA, artifact digest / staging URL (verified):
- Reviewer role / execution environment:
- CI run(s) and independent code/security/UI review links (engineering):
- Test commands / results / synthetic test access:
- Criteria matrix:

| Criterion ID | Critical? | PASS / FAIL / PARTIAL / NOT VERIFIED | Evidence (test, command, observation, revision) | Gap / owner |
|---|---|---|---|---|

- Outstanding BLOCKER/HIGH findings:
- Explicitly agreed noncritical follow-ups and owners:
- Verdict: ACCEPTED / ACCEPTED WITH NON-BLOCKING FOLLOW-UPS / BLOCKED
- Human PM decision (product phase only):
- Next stage and issue link:

Critical failed/unverified, required CI failure, unresolved BLOCKER/HIGH or missing required evidence => BLOCKED. Engineering acceptance must precede product acceptance. New candidate invalidates affected proof. No secrets or real user data. Acceptance does not authorize release.
