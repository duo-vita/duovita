"""CI job policy: decide whether the expensive CI jobs may be skipped for this run.

Issue #27 (D1, CI budget). While the repository was private, the GitHub Free plan included 2,000
Actions minutes per month and billed macOS runners at 10x; twenty open Dependabot pull requests
each queued a full CI run (five Docker builds, the production drill, the Android build and the
macOS iOS build), the queue starved the default-branch run and exhausted the quota. The rule is
kept after the repository became public (Issue #40): standard GitHub-hosted minutes are free for
public repositories, but the skip still bounds queue time, runner concurrency and log volume.
This module implements one deterministic rule so .github/workflows/ci.yml can skip the heavy
jobs for dependency pull requests while every other run stays complete. The workflow normalises
the printed value to a boolean before using it, because a pull request can edit this file.

Rule (evaluated by the ``policy`` job, which exposes the result as the job output ``skip_heavy``):

    skip_heavy is true only when ALL of the following hold
        * GITHUB_EVENT_NAME == "pull_request"
        * GITHUB_ACTOR      == "dependabot[bot]"
        * GITHUB_HEAD_REF   is non-empty and does not start with "dependabot/docker/"

    Docker base-image bumps (head ref ``dependabot/docker/...``) must still build, scan and drill the
    images, so they never skip. Everything else fails OPEN: human pull requests, pushes,
    ``workflow_dispatch`` and unknown or missing variables all return ``skip_heavy: false``, i.e. the
    heavy jobs run. The script always exits 0; if evaluating the rule raises, it prints a fail-open
    decision and reports the error on stderr instead of failing the workflow.

The cheap gates (agent-catalog, dotnet, web, openapi-drift, trivy) and ci-summary always run, so a
skipped dependency pull request is still checked by the .NET build and tests, the web checks and
the Trivy supply-chain gates.

Running the full workflow for a dependency pull request (for example to validate a suspicious bump
before merging it)::

    gh workflow run ci.yml --ref dependabot/nuget/Some.Package-13.0.0

``workflow_dispatch`` is not a ``pull_request`` event, so the full workflow runs on that branch.

Usage: ``python3 scripts/ci_job_policy.py`` prints exactly one JSON object, for example::

    {"skip_heavy": false, "reason": "pull_request actor is not 'dependabot[bot]': heavy jobs run"}

Standard library only (Python 3.10+). No network or repository access.
"""
import json
import os
import sys

DEPENDABOT_ACTOR = "dependabot[bot]"
DEPENDABOT_PR_EVENT = "pull_request"
DOCKER_HEAD_REF_PREFIX = "dependabot/docker/"
FULL_RUN_HINT = "gh workflow run ci.yml --ref"


def decide(event_name, actor, head_ref):
    """Return ``(skip_heavy, reason)`` for the three GitHub Actions context values (unset = ``None``)."""
    event_name = event_name or ""
    actor = actor or ""
    head_ref = head_ref or ""
    if event_name != DEPENDABOT_PR_EVENT:
        return False, f"event '{event_name}' is not '{DEPENDABOT_PR_EVENT}': heavy jobs run"
    if actor != DEPENDABOT_ACTOR:
        return False, f"pull_request actor is not '{DEPENDABOT_ACTOR}': heavy jobs run"
    if not head_ref or head_ref.startswith(DOCKER_HEAD_REF_PREFIX):
        return False, f"Docker base-image bump or unknown head ref '{head_ref}': heavy jobs run"
    return True, (
        f"Dependabot dependency PR '{head_ref}': heavy jobs skipped; "
        f"full run with {FULL_RUN_HINT} {head_ref}"
    )


def decision_json(skip_heavy, reason):
    """Serialize one decision; ``skip_heavy`` is always a JSON boolean."""
    return json.dumps({"skip_heavy": bool(skip_heavy), "reason": reason})


def main():
    try:
        skip_heavy, reason = decide(
            os.environ.get("GITHUB_EVENT_NAME"),
            os.environ.get("GITHUB_ACTOR"),
            os.environ.get("GITHUB_HEAD_REF"),
        )
    except Exception as error:  # fail open: a broken policy must never skip or block the heavy jobs
        print(decision_json(False, f"ci_job_policy failed open ({type(error).__name__}): heavy jobs run"))
        print(f"ci_job_policy: {type(error).__name__}: {error}", file=sys.stderr)
        return 0
    print(decision_json(skip_heavy, reason))
    return 0


if __name__ == "__main__":
    sys.exit(main())
