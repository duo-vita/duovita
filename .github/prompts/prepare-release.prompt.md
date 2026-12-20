---
description: "DuoVita: prepare release"
---
Read AGENTS.md and docs/engineering/delivery.md. Verify issue is stage:ready-for-release, same candidate has successful Copilot engineering acceptance and independent PM/Codex product acceptance, human approval and actual CI evidence. Prepare release checklist, artifact digest, migration/backup/rollback, staging and deployment evidence. Do not merge or deploy without explicit human authorization; do not mark done until authorized release and verification evidence exists.

Engineering acceptance is internal to In Development and mandatory before commit of the exact staged tree/base. Use local hook and independent receipt; no unaccepted intermediate commits. After accepted commit, verify required remote CI before Product Acceptance. Follow docs/engineering/delivery.md; do not use a separate Engineering Acceptance stage.
