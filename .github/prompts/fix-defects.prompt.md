---
description: "DuoVita: fix defects"
---
Read AGENTS.md and docs/engineering/delivery.md. Read supplied issue/PR and Acceptance Engineer or PM/Codex findings; map to approved criterion and exact failed revision. Return to in-development via delivery.py stage with evidence; if spec changes, return to specification for PM approval. Delegate disjoint fixes in parallel, add regressions, repeat integrated CI/reviews/engineering acceptance; new revision needs fresh product acceptance. Never modify criteria to hide failures.

Engineering acceptance is internal to In Development and mandatory before commit of the exact staged tree/base. Use local hook and independent receipt; no unaccepted intermediate commits. After accepted commit, verify required remote CI before Product Acceptance. Follow docs/engineering/delivery.md; do not use a separate Engineering Acceptance stage.
