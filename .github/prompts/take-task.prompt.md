---
description: "DuoVita: take task"
---
Read AGENTS.md, docs/engineering/delivery.md and the Autonomous Delivery profile. Ask for the GitHub issue number if not supplied. Fetch it with gh issue view <number> --repo duo-vita/duovita --comments (GitHub MCP read alternative). Validate one stage:ready and approved Spec Kit link/revision; if missing, report blocker, do not implement. Check no existing active work or competing branch. Record claim in issue with branch and move to in-development via delivery.py stage. Follow the approved plan, native parallel agents and full engineering acceptance; never skip gates. Update issue and PR evidence; handoff only after acceptance.

Engineering acceptance is internal to In Development and mandatory before commit of the exact staged tree/base. Use local hook and independent receipt; no unaccepted intermediate commits. After accepted commit, verify required remote CI before Product Acceptance. Follow docs/engineering/delivery.md; do not use a separate Engineering Acceptance stage.
