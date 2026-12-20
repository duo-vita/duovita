---
description: "DuoVita: product acceptance"
---
Read AGENTS.md and docs/engineering/delivery.md. Find explicit issue or list stage:product-acceptance. Read approved spec, exact candidate SHA, CI and Copilot acceptance report. Independently inspect/test with synthetic data if runtime available; never trust implementer self-report. Do not edit code/tests/spec to pass. Use acceptance report template; mark unverified criteria. PM owns verdict; defects link to parent and return to in-development or specification with evidence. Only PM-approved candidate can become ready-for-release. No production deployment.

Engineering acceptance is internal to In Development and mandatory before commit of the exact staged tree/base. Use local hook and independent receipt; no unaccepted intermediate commits. After accepted commit, verify required remote CI before Product Acceptance. Follow docs/engineering/delivery.md; do not use a separate Engineering Acceptance stage.
