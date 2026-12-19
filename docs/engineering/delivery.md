# ChatGPT / Codex ↔ GitHub ↔ Visual Studio Copilot

## Source of truth
GitHub Issues route work; stage labels are canonical delivery metadata, Project fields mirror them (not vice versa). GitHub Spec Kit spec/plan/tasks remain authoritative. Chat conversations are discovery inputs, not executable approval. One issue per feature or independently scoped defect; link the feature path/approved revision, do not duplicate spec text. GitHub Project is organization-private **DuoVita Delivery**, grouped by custom Delivery Stage field; default Status field is not used for delivery. Priority P0 highest, P3 lowest; area/type labels; flag:blocked is orthogonal. No duplicate backlog requirements. The static backlog is a roadmap, not a second task queue.

## One-time setup (organization owner or authorized maintainer)
1. Merge delivery configuration PR(s), update local main. Install GitHub CLI if missing: `winget install --id GitHub.cli --exact`. Use `gh auth login`, `gh auth status`, `gh auth refresh -h github.com -s project` (requires organization Projects write permission; SSO authorization if required).
2. From repo root run `uv run --no-project --python 3.12 python scripts/delivery.py setup`. It creates missing managed labels, finds or creates private organization Project, links repository, creates Delivery Stage and Delivery Priority fields, records DUOVITA_PROJECT_NUMBER repository variable, adds Issue #1 and syncs staged issues. It does not create duplicates or overwrite conflicting project fields; review errors before retry. Issue #1 begins in Specification if no stage exists; PM must explicitly approve Ready.
3. Open returned Project URL. Select Board layout and group by Delivery Stage; show Delivery Priority and labels; do not manually drag items to change canonical stage. View creation/layout is UI step. Existing board data is preserved.
4. For automatic board mirroring configure repository Actions secret DUOVITA_PROJECT_TOKEN with an authorized credential restricted to organization Projects read/write and DuoVita issue read (and repository metadata access). Prefer short-lived GitHub App credentials in future; if using fine-grained PAT, scope to org/repo, expiry and rotate. No token in Git/chat/log. Run `gh secret set DUOVITA_PROJECT_TOKEN --repo duo-vita/duovita` and paste directly into protected prompt. Default repository GITHUB_TOKEN cannot write organization Projects. Without this secret, board can be synced manually using `uv run --no-project --python 3.12 python scripts/delivery.py sync-all --project <number>`.
5. Run Actions → Delivery metadata → Run workflow once on default branch to ensure labels and sync. It updates metadata only: no automatic Copilot invocation, assignment, implementation, merge, deployment, release or issue closure. Closing an issue does not imply Done. Reopening does not grant Ready. Check results.
6. In Visual Studio open tracked .mcp.json, authenticate GitHub MCP through OAuth/CodeLens, allow necessary tools only; verify issue read. GH CLI is deterministic alternative, no token files. Copilot agent prompt files in .github/prompts; if IDE doesn't expose a prompt, paste its content. Use Autonomous Delivery for substantial work.

## Lifecycle
| Stage label | Actor / required evidence |
|---|---|
| stage:ideas | PM/ChatGPT discovery |
| stage:specification | Codex/PM prepares and approves Spec Kit spec; tech lead approves plan before implementation |
| stage:ready | PM confirms requirements approval, issue linked to spec/revision, dependencies known |
| stage:in-development | Copilot Autonomous Delivery claims issue with branch/owner comment; verify no existing active claim; use parallel specialists for independent tasks |
| stage:engineering-acceptance | Copilot has integrated candidate; CI + review evidence, independent Acceptance Engineer evaluates exact SHA |
| stage:product-acceptance | Only after Copilot ACCEPTED (or explicitly approved noncritical follow-ups); send PR, report and staging evidence to PM/Codex |
| stage:ready-for-release | PM independently accepts exact candidate; human release decision still required |
| stage:done | Authorized release verified or non-release engineering deliverable explicitly accepted and merged; close separately, never auto-close on merge |

Transitions and returns are in .github/delivery.json. Use `uv run --no-project --python 3.12 python scripts/delivery.py stage --issue 1 --to ready --evidence "<PM approval and spec link>"` (example only). Script validates transition and logs evidence; human/agent must assess actual semantics and permissions; labels/comments are not a security gate. Only coordinator changes engineering stage, only PM approves product decisions. One writer per issue transition; no simultaneous claims; manual label edits bypass the helper and must follow same rules. Missing or duplicate stage labels require correction. No automatic transitions to an acceptance or release stage on CI green/PR merge. Product rejection returns to in-development (or specification if requirements change), new candidate invalidates affected approvals. Keep issue open until done; closed/cancelled issues without Done retain last stage for audit.

## Daily handoff
PM in ChatGPT: "Create/update Spec Kit requirements in DuoVita; open a spec PR and linked Issue in Specification. Do not mark Ready until I approve." Once approved, use stage helper or explicit equivalent label change with comment.
Visual Studio: select Autonomous Delivery; run prompt take-task with issue number or take-next-task. Read issue/comments via gh, inspect spec, plan, claim, execute actual parallel work and independent checks. Record issue/PR link, candidate SHA and acceptance report. No loop or automatic execution.
PM/Codex: list stage:product-acceptance, read linked PR/report, run independent product tests on exact candidate. Post verdict in PR/issue using acceptance-report.md. Create linked defect for failures, reopen appropriate stage. PM must approve Ready for Release. Human tech lead approves merge/release; record verified result before Done.

## Verification
`gh issue view 1 --repo duo-vita/duovita --comments`; `gh issue list --repo duo-vita/duovita --label stage:ready`.
Test metadata workflow on disposable issue: initial label, allowed transitions with synthetic evidence, rejection of disallowed transition, project mirrors stage/priority, no acceptance on closing or merging; test no-token fallback. Never change real Issue #1 merely to test. Record evidence in foundation task T001. Project setup, OAuth and workflow must be practically verified; configuration alone is not proof.
