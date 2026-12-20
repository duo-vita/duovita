# DuoVita Constitution
Version 1.2.0 — engineering acceptance within development, before commit
## I. Specification first
PM owns requirements; separate approval of spec and technical plan; trace tests to criteria. Changes to constitution/approved requirements require explicit human review.
## II. Server authority and modularity
Domain rules independent of frameworks. Modular monolith, explicit module ownership, versioned contracts, atomic writes and outbox, idempotency, no double spending or premature reveal. Orleans coordinates worlds, PostgreSQL durable state, no dual writers.
## III. Safety and privacy
Adults only; consent, block/report/exit immediately; prevent harassment and unwanted sexual content without prohibiting respectful consensual communication. Separate XP, behavior observations, and pair compatibility; no global attractiveness score or unvalidated psychological diagnosis. No real data in dev/CI/agents. Minimize collection; review IP/logs/session IDs and legal residency before real pilot; encryption, retention and deletion.
## IV. Internationalization
Russian pilot; English baseline, BCP47 locale, IANA timezone; no hardcoded UI strings; language-independent scenario IDs. Translation opt-in/transparent, original preserved, provider abstraction. Regional portability; no automatic cross-border replication.
## V. Reliability and economics
Self-hosted first, one 4 vCPU/6 GB VPS as test target; external encrypted independent backups and verified recovery. Docker Compose, OpenTofu, Ansible; no Kubernetes/Temporal until justified. Provider loss must be recoverable. Human approval for destructive actions; agents write runbooks, deterministic jobs execute routine work.
## VI. Verification
Tests for invariants, integration with real PostgreSQL and Orleans, browser/mobile acceptance, security and accessibility. Human approves release. No claim of passing unrun tests. CI required; no direct main updates after bootstrap.
## VII. Multi-agent delivery
Autonomous Delivery coordinates substantial engineering tasks using native Copilot delegation. Execute independent tasks concurrently; respect dependencies, isolated write scopes, single owners for shared artifacts, bounded credit usage and deterministic verification. No fictitious delegation or self-certification. Visual Studio is primary; Copilot CLI fleet is the alternative when necessary. Runtime capability must be verified.
## VIII. Two-stage acceptance
Engineering acceptance is internal to In Development, never a separate board stage. Independent Copilot Acceptance Engineer evaluates the exact staged Git tree and base HEAD against approved Spec Kit criteria, full locally runnable CI-equivalent checks and independent reviews before any engineering commit. Critical failed/unverified criteria or unresolved BLOCKER/HIGH findings prohibit commit. Subagents exchange files/patches, not unaccepted commits. Coordinator must not bypass the installed local acceptance gate. Remote CI verifies the resulting commit; until it passes the issue stays In Development. Only a genuinely accepted and CI-verified candidate proceeds to independent PM/Codex product acceptance. Human approval remains mandatory for merge and release. Changed tree/base invalidates acceptance. Requirements-only changes still follow PM approval and proportionate independent engineering review before commit; no code implementation required.
## Governance
ADR for architectural changes; PM and technical lead approve their respective scope. Resolve conflicts in favor of safety, privacy and verified requirements.
