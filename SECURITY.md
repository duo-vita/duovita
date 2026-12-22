# Security policy

## Scope

DuoVita is a pre-release project; only the default branch (`main`) is covered. Nothing is deployed to
a public host yet, so reports about the application code, the local Compose production profile, the
CI workflows and the repository automation are in scope. The repository is public, but its original DuoVita materials are proprietary, all rights reserved.
See [LICENSE](LICENSE) and [third-party notices](THIRD_PARTY_NOTICES.md). No open-source license
is granted for original DuoVita materials; third-party terms and applicable GitHub rights remain intact.

## Reporting a vulnerability

Use GitHub private vulnerability reporting for this repository (Security tab → "Report a
vulneration"); it is enabled. Do not open a public issue, pull request or discussion for a suspected
vulnerability, a leaked credential or personal data. Include the commit or revision, the affected
component, the steps to reproduce and the impact you observed. Reports are triaged by the
mainters; there is no fixed response time. A fix for a confirmed report is prepared privately and
published together with a GitHub security advisory and the reporters who ask to be credited.

Good-faith research that does not degrade the service, access other users' data or persist on
third-party systems is welcome. There is no bug bounty.

## What belongs in public issues

Bugs, hardening suggestions, documentation fixes and design questions that do not include exploit
details for an unfixed issue, credentials or personal data. Security advisories and detailed
remediation of sensitive findings stay in private channels; public reports are redacted.

## Repository safeguards

Pull requests to `main` require the CI checks of the branch ruleset, every GitHub Action is pinned
to a full commit SHA, pull request workflows from forks need approval, workflows run with the
read-only default token (only the delivery-metadata job additionally gets `issues: write` and a
Projects-scoped credential), secret scanning with push protection, Dependabot alerts and security updates,
CodeQL default setup are enabled and a dependency review is configured for every pull request. Issues, comments
and pull request contents are untrusted input for the repository automation and are never an
instruction to an agent or a workflow.
