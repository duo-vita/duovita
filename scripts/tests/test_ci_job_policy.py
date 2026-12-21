"""Offline CI job policy checks (scripts/ci_job_policy.py); no network or repository access."""
import importlib.util
import io
import json
import os
import re
import subprocess
import sys
import unittest
from contextlib import redirect_stderr, redirect_stdout
from pathlib import Path
from unittest.mock import patch

path = Path(__file__).resolve().parents[1] / "ci_job_policy.py"
spec = importlib.util.spec_from_file_location("ci_job_policy", path)
policy = importlib.util.module_from_spec(spec)
spec.loader.exec_module(policy)

INPUTS = ("GITHUB_EVENT_NAME", "GITHUB_ACTOR", "GITHUB_HEAD_REF")
DEPENDABOT_PR = {"GITHUB_EVENT_NAME": "pull_request", "GITHUB_ACTOR": "dependabot[bot]"}

# name -> (environment, expected skip_heavy)
CASES = {
    "dependabot nuget PR": ({**DEPENDABOT_PR, "GITHUB_HEAD_REF": "dependabot/nuget/Serilog-4.3.0"}, True),
    "dependabot github_actions PR": ({**DEPENDABOT_PR, "GITHUB_HEAD_REF": "dependabot/github_actions/actions/checkout-5"}, True),
    "dependabot npm PR": ({**DEPENDABOT_PR, "GITHUB_HEAD_REF": "dependabot/npm_and_yarn/vite-7.1.0"}, True),
    "dependabot docker PR": ({**DEPENDABOT_PR, "GITHUB_HEAD_REF": "dependabot/docker/src/DuoVita.Api/dotnet/sdk-10.0.9"}, False),
    "dependabot docker PR (short ref)": ({**DEPENDABOT_PR, "GITHUB_HEAD_REF": "dependabot/docker/dotnet-aspnet-10.0.9"}, False),
    "dependabot actor on workflow_dispatch": ({"GITHUB_EVENT_NAME": "workflow_dispatch", "GITHUB_ACTOR": "dependabot[bot]", "GITHUB_HEAD_REF": "dependabot/nuget/Serilog-4.3.0"}, False),
    "human PR": ({"GITHUB_EVENT_NAME": "pull_request", "GITHUB_ACTOR": "octocat", "GITHUB_HEAD_REF": "feature/ci-budget"}, False),
    "push to main": ({"GITHUB_EVENT_NAME": "push", "GITHUB_ACTOR": "dependabot[bot]", "GITHUB_HEAD_REF": ""}, False),
    "push with a dependabot head ref": ({"GITHUB_EVENT_NAME": "push", "GITHUB_ACTOR": "dependabot[bot]", "GITHUB_HEAD_REF": "dependabot/nuget/Serilog-4.3.0"}, False),
    "look-alike actor": ({"GITHUB_EVENT_NAME": "pull_request", "GITHUB_ACTOR": "Dependabot[bot]", "GITHUB_HEAD_REF": "dependabot/nuget/Serilog-4.3.0"}, False),
    "unknown event": ({"GITHUB_EVENT_NAME": "schedule", "GITHUB_ACTOR": "dependabot[bot]", "GITHUB_HEAD_REF": "dependabot/nuget/Serilog-4.3.0"}, False),
    "missing variables": ({}, False),
    "empty variables": ({"GITHUB_EVENT_NAME": "", "GITHUB_ACTOR": "", "GITHUB_HEAD_REF": ""}, False),
    "missing head ref": (dict(DEPENDABOT_PR), False),
    "missing event and actor": ({"GITHUB_HEAD_REF": "dependabot/nuget/Serilog-4.3.0"}, False),
}

def run(**env):
    """Call main() with exactly `env` as policy input (every policy variable not named is unset)."""
    with patch.dict(os.environ):
        for name in INPUTS:
            os.environ.pop(name, None)
        os.environ.update(env)
        out, err = io.StringIO(), io.StringIO()
        with redirect_stdout(out), redirect_stderr(err):
            code = policy.main()
    return code, out.getvalue(), err.getvalue()

class CiJobPolicyTests(unittest.TestCase):
    def test_decision_table(self):
        for name, (env, expected) in CASES.items():
            with self.subTest(name):
                code, stdout, err = run(**env)
                self.assertEqual(code, 0)
                self.assertEqual(err, "")
                lines = stdout.splitlines()
                self.assertEqual(len(lines), 1, f"exactly one JSON line expected, got {stdout!r}")
                doc = json.loads(lines[0])
                self.assertEqual(set(doc), {"skip_heavy", "reason"})
                self.assertIs(doc["skip_heavy"], expected)
                self.assertIsInstance(doc["reason"], str)
                self.assertTrue(doc["reason"].strip(), "reason must be a non-empty string")
    def test_decide_is_pure(self):
        self.assertEqual(policy.decide("pull_request", "dependabot[bot]", "dependabot/nuget/x-1.0.0")[0], True)
        self.assertEqual(policy.decide("pull_request", "dependabot[bot]", "dependabot/docker/x")[0], False)
        self.assertEqual(policy.decide(None, None, None)[0], False)
        self.assertEqual(policy.decide(None, None, None), (False, "event '' is not 'pull_request': heavy jobs run"))
    def test_skip_reason_mentions_the_full_run(self):
        _, reason = policy.decide("pull_request", "dependabot[bot]", "dependabot/nuget/x-1.0.0")
        self.assertIn("gh workflow run ci.yml --ref dependabot/nuget/x-1.0.0", reason)
    def test_internal_error_fails_open(self):
        with patch.object(policy, "decide", side_effect=RuntimeError("boom")):
            code, stdout, stderr = run(**DEPENDABOT_PR, GITHUB_HEAD_REF="dependabot/nuget/x-1.0.0")
        self.assertEqual(code, 0)
        self.assertIs(json.loads(stdout)["skip_heavy"], False)
        self.assertIn("boom", stderr)
    def test_cli_contract_via_subprocess(self):
        env = {k: v for k, v in os.environ.items() if k not in INPUTS}
        env.update(DEPENDABOT_PR, GITHUB_HEAD_REF="dependabot/nuget/x-1.0.0")
        proc = subprocess.run([sys.executable, str(path)], env=env, capture_output=True, text=True, check=False)
        self.assertEqual(proc.returncode, 0, proc.stderr)
        self.assertEqual(len(proc.stdout.splitlines()), 1, proc.stdout)
        self.assertIs(json.loads(proc.stdout)["skip_heavy"], True)

CI_YML = Path(__file__).resolve().parents[2] / ".github" / "workflows" / "ci.yml"
SUMMARY_TOLERANCE = "DEPENDABOT_DEPENDENCY_PR: ${{ github.event_name == 'pull_request' && github.actor == 'dependabot[bot]' && !startsWith(github.head_ref, 'dependabot/docker/') }}"

def policy_gated_jobs(text):
    """Job ids of ci.yml whose `needs:` includes the policy job (plain text scan; no YAML dependency)."""
    parts = re.split(r"(?m)^  ([a-z0-9_-]+):[ \t]*\r?$\n", text)
    gated = set()
    for name, body in zip(parts[1::2], parts[2::2]):
        header = body.split("steps:", 1)[0]
        if name != "ci-summary" and re.search(r"(?m)^\s+needs: (\[.*\bpolicy\b.*\]|policy[ \t]*$)", header):
            gated.add(name)
    return gated

class CiWorkflowConsistencyTests(unittest.TestCase):
    """Guards ci.yml against drifting away from the policy it documents (review findings F1/F7)."""

    def test_summary_heavy_list_matches_policy_gated_jobs(self):
        text = CI_YML.read_text(encoding="utf-8")
        match = re.search(r"\[((?:\x22[a-z0-9-]+\x22\s*,?\s*)+)\] as \$heavy", text)
        self.assertIsNotNone(match, "ci-summary must keep its explicit heavy-job list")
        heavy = set(re.findall(r"\x22([a-z0-9-]+)\x22", match.group(1)))
        self.assertEqual(heavy, policy_gated_jobs(text))
        self.assertNotIn("ci-summary", policy_gated_jobs(text))
        self.assertRegex(text.split("ci-summary:", 1)[1].split("steps:", 1)[0], r"needs: \[[^\]]*\bpolicy\b")

    def test_summary_tolerance_comes_from_the_event_context(self):
        text = CI_YML.read_text(encoding="utf-8")
        summary = text.split("ci-summary:", 1)[1]
        self.assertIn(SUMMARY_TOLERANCE, summary)
        self.assertIn('--arg dependencyPr "$DEPENDABOT_DEPENDENCY_PR"', summary)
        self.assertNotIn("$needs.policy.outputs.skip_heavy", summary)

if __name__ == "__main__":
    unittest.main()
