# Agent orchestration — DuoVita
GitHub Awesome Copilot (https://github.com/github/awesome-copilot) is a community collection, not an orchestration runtime. Roles use its expert-role/checklist patterns and upstream references. The supplied reference project agents informed workflow/verification roles; unrelated paths/themes were removed. No third-party agent gets blanket MCP permissions. Project rules take precedence.

## Runtime
Visual Studio 2026 Agent Mode is primary. Use current version with new Copilot Chat and eligible custom-agent delegation (check AI Customization/Agents and subagent cards). Choose **Autonomous Delivery**. The project requires actual parallel delegation of independent substantial tasks. Copilot CLI fleet (/fleet) is the supported alternative if IDE cannot launch them; use the same repo profiles and permissions, separate worktree when concurrent with IDE. Verify actual tool availability rather than hardcoding VS Code aliases. Sequential fallback must be explicitly reported as degraded, not acceptance of the parallelism requirement. No additional orchestration service.
Official docs:
- https://learn.microsoft.com/visualstudio/ide/visual-studio-github-copilot-chat
- https://docs.github.com/en/copilot/how-tos/copilot-cli/use-copilot-cli/speed-up-task-completion
- https://docs.github.com/en/copilot/concepts/customizations/custom-agents
## Roles (20)
| Agent name | Responsibility |
|---|---|
| Autonomous Delivery | DAG, waves, integration, gates |
| DuoVita product | Requirements analyst, PM approval |
| DuoVita architect | Architecture + implementation planning |
| UI Designer | Design before UI implementation |
| DuoVita backend | API/domain/application |
| DuoVita orleans | Actor state and reminders |
| DuoVita database | Schema and migration |
| DuoVita frontend | Client/admin/packages |
| DuoVita landing | Astro/public research |
| DuoVita mobile | Capacitor/PWA |
| DuoVita ai | Life Agent/translation/moderation |
| DuoVita game-content | Scenarios, localized content |
| Fullstack Debugger | Cross-layer diagnosis |
| DuoVita qa | Test engineering |
| Code Reviewer | Independent code review |
| DuoVita security | Independent security review |
| UI Reviewer | Independent visual review |
| DuoVita devops | Infrastructure, operational docs |
| DuoVita ci | CI/release artifacts |
| Acceptance Engineer | Independent Copilot engineering acceptance |
No separate planner/requirements analyst/documentation agent: covered by architect/product and relevant specialists. Not every role runs per feature.

## Waves and evidence
1. Approved spec (product); approved plan and task DAG (architect; UI Designer parallel for UI work).
2. Contract/schema prerequisites first; independent implementation slices parallel, separate worktrees or disjoint write scope. Initial cap three write agents; no recursive delegation; coordinator only edits shared task list, integrates and verifies.
3. Test integrated revision; QA and UI Reviewer parallel where applicable.
4. Code Reviewer and security parallel on same integrated revision; fix BLOCKER/HIGH and repeat affected checks.
5. DevOps/CI prepare and verify artifacts, rollback/recovery as needed.
6. While still In Development, Acceptance Engineer independently evaluates each criterion on exact staged tree/base after full locally runnable checks. BLOCKED means no commit and no PM handoff. Only accepted tree may be committed, via local hook; no intermediate unaccepted agent commits. ACCEPTED WITH NON-BLOCKING FOLLOW-UPS requires explicit noncritical owner/rationale. No self-certification.
7. Push accepted commit; required remote CI must pass before direct transition to Product Acceptance. PM/Codex independently accepts committed/staged candidate; human tech lead approves merge/release; no automatic production deploy.

Dispatch includes spec path, requirement/task IDs, approved contract, base SHA, read/write paths, isolation (worktree/DB/ports), dependencies, commands, output, budget and stop condition. Record actual subagent names/waves/results. Only one owner for shared manifests, lockfiles, migrations, solution, contracts, CI and specs. No concurrent rewrites. Read-only agents may inspect same stable revision. Re-run checks if candidate changes. Use PR evidence rather than duplicate docs/ai.
## Handoff contract
Acceptance Engineer returns per criterion PASS/FAIL/PARTIAL/NOT VERIFIED with revision, command/test evidence or reason, criticality and gaps; final ACCEPTED / ACCEPTED WITH NON-BLOCKING FOLLOW-UPS / BLOCKED. Critical failed/unverified, required local check failure, unresolved BLOCKER/HIGH or missing evidence means BLOCKED before commit. Required remote CI failure blocks handoff after commit. Coordinator sends PM exact candidate SHA/digest, spec path, matrix, CI/review links, staging URL if verified, known limitations and synthetic test access instructions. Product acceptance is independent and cannot replace engineering acceptance.
## Workstation verification (T001)
After bootstrap, open agent picker, verify all 20 profiles, select Autonomous Delivery. On a synthetic task dispatch two independent read-only checks to distinct custom agents in the same wave, observe actual overlapping execution and results; then test disjoint write scopes in disposable worktrees. Verify the review/acceptance gate with a deliberately missing critical criterion (must return BLOCKED). Record actual runtime version, agent invocation evidence, and results in PR. If IDE cannot delegate use CLI fleet and record that. Do not mark T001 complete without evidence.

## GitHub delivery queue
See [delivery protocol](delivery.md). Autonomous Delivery takes only explicitly approved Ready issues, claims with branch and evidence, records stage, exact candidate and independent engineering verdict. PM/Codex owns separate product acceptance. Use [acceptance report](acceptance-report.md) in PR/issue. No automatic invocation or automatic release.
