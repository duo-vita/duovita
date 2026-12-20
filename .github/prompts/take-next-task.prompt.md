---
description: "DuoVita: take next task"
---
Read AGENTS.md and docs/engineering/delivery.md. List open issues using gh issue list --repo duo-vita/duovita --label stage:ready --limit 100 --json number,title,labels,updatedAt,assignees,url. Exclude flag:blocked, unresolved dependencies, existing claims and missing PM approval; sort P0, P1, P2, P3 then ascending issue number (unprioritized last). Present candidate and validate approved spec; claim only when authorized by the user's invocation. If no eligible issue report that. Execute take-task workflow for exactly one issue; no background loop or automatic cloud agent.

Engineering acceptance is internal to In Development and mandatory before commit of the exact staged tree/base. Use local hook and independent receipt; no unaccepted intermediate commits. After accepted commit, verify required remote CI before Product Acceptance. Follow docs/engineering/delivery.md; do not use a separate Engineering Acceptance stage.
