"""Public-repository hardening (Issue #40): properties of the workflows and instructions that must not
regress silently once anyone can open issues and pull requests.

Pure text checks (standard library only). The workflows are parsed line by line instead of with a YAML
library because the properties under test are the exact spelling of `permissions`, `uses:` pins and `if:`
gates; the parser below is deliberately small and never uses backtracking-heavy regular expressions.
"""
import re
import unittest
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]
WORKFLOWS = REPO / ".github" / "workflows"
CI = WORKFLOWS / "ci.yml"
DELIVERY = WORKFLOWS / "delivery-metadata.yml"
INSIDER_GATE = {
    "github.event_name == 'workflow_dispatch'",
    "github.event.action == 'labeled'",
    "github.event.action == 'unlabeled'",
    "github.event.issue.author_association == 'OWNER'",
    "github.event.issue.author_association == 'MEMBER'",
    "github.event.issue.author_association == 'COLLABORATOR'",
}
INSIDER_STEP_GATE = (
    "github.event_name == 'issues' && github.event.action == 'opened' && "
    "(github.event.issue.author_association == 'OWNER' || "
    "github.event.issue.author_association == 'MEMBER' || "
    "github.event.issue.author_association == 'COLLABORATOR')"
)
BLOCK_HEADER = r"(?:[|>](?:[+-]?[1-9]?|[1-9][+-]?)|[1-9](?:[+-]?[|>]|[|>][+-]?))(?:\s+#.*)?"
INSTRUCTION_FILES = (
    "AGENTS.md",
    ".github/agents/autonomous-delivery.agent.md",
    "docs/engineering/delivery.md",
    ".github/prompts/take-task.prompt.md",
    ".github/prompts/take-next-task.prompt.md",
    ".github/prompts/resume-task.prompt.md",
    ".github/prompts/product-acceptance.prompt.md",
    ".github/prompts/prepare-release.prompt.md",
)


def indent_of(line):
    return len(line) - len(line.lstrip(" "))


def jobs(text):
    """Map job name -> list of its body lines (lines indented deeper than the `  name:` line)."""
    lines = text.splitlines()
    result, current, current_indent = {}, None, None
    in_jobs = False
    for line in lines:
        if line == "jobs:":
            in_jobs = True
            continue
        if not in_jobs:
            continue
        if line.startswith("#") or not line.strip():
            continue
        if not line.startswith(" "):
            in_jobs = False
            continue
        if indent_of(line) == 2 and line.rstrip().endswith(":"):
            current = line.strip()[:-1]
            current_indent = 2
            result[current] = []
            continue
        if current is not None:
            result[current].append(line)
    return result


def block_value(body, key):
    """Value of a job property given as `key: >-`/`key: |` (joined continuation lines) or inline."""
    for index, line in enumerate(body):
        stripped = line.strip()
        if not stripped.startswith(key + ":"):
            continue
        rest = stripped[len(key) + 1:].strip()
        if rest in (">-", ">", "|", "|-", ">+", "|+"):
            parts, base = [], indent_of(line)
            for follow in body[index + 1:]:
                if follow.strip() and indent_of(follow) <= base:
                    break
                parts.append(follow.strip())
            return " ".join(parts)
        return rest
    return None


def job_permissions(body):
    """Return the job-level permission mapping, or None when the job does not declare one."""
    for index, line in enumerate(body):
        stripped = line.strip()
        if not stripped.startswith("permissions:"):
            continue
        inline = stripped[len("permissions:"):].strip()
        if inline:
            return {"": inline}
        granted, base = {}, indent_of(line)
        for follow in body[index + 1:]:
            if follow.strip() and indent_of(follow) <= base:
                break
            if follow.strip():
                name, _, value = follow.strip().partition(":")
                granted[name.strip()] = value.strip()
        return granted
    return None


def run_blocks(text):
    """Shell bodies of every `run:` step: block scalars in all styles and inline commands."""
    lines, blocks = text.splitlines(), []
    for index, line in enumerate(lines):
        match = re.match(r"^\s*(-\s*)?run\s*:\s*(.*)$", line)
        if not match:
            continue
        rest = match.group(2).strip()
        if rest == "" or re.fullmatch(BLOCK_HEADER, rest):
            parts, base = [], indent_of(line)
            for follow in lines[index + 1:]:
                if follow.strip() and indent_of(follow) <= base:
                    break
                parts.append(follow)
            blocks.append("\n".join(parts))
        elif rest:
            blocks.append(rest)
    return blocks


class PublicRepositoryHardeningTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.ci = CI.read_text(encoding="utf-8")
        cls.delivery = DELIVERY.read_text(encoding="utf-8")

    def test_every_action_is_pinned_to_a_sha_with_a_version_comment(self):
        uses = re.findall(r"^\s*-?\s*uses:\s*(.+?)\s*$", self.ci + "\n" + self.delivery, flags=re.M)
        self.assertGreaterEqual(len(uses), 40)
        for ref in uses:
            self.assertRegex(ref, r"^[^\s@]+@[0-9a-f]{40}\s+#\s*v\d[\w.\-]*$", f"not a SHA pin with version comment: {ref}")

    def test_ci_declares_no_secrets_and_read_only_permissions_for_every_job(self):
        self.assertNotRegex(self.ci, r"secrets\.")
        self.assertNotRegex(self.ci, r"pull_request_target")
        self.assertNotRegex(self.ci, r"self-hosted")
        self.assertRegex(self.ci, r"(?m)^permissions:\n  contents: read\n")
        header = self.ci.split("\njobs:", 1)[0].splitlines()
        self.assertEqual(job_permissions(header), {"contents": "read"}, "ci.yml workflow-level permissions widen the token")
        for name, body in jobs(self.ci).items():
            granted = job_permissions(body)
            if granted is not None:
                self.assertEqual(granted, {"contents": "read"}, f"{name}: job permissions widen the read-only token")

    def test_policy_output_is_normalised_and_not_echoed(self):
        self.assertIn("jq -r '.skip_heavy == true'", self.ci)
        self.assertNotRegex(self.ci, r"jq -r '\.skip_heavy'")
        # The raw decision is used exactly once: to derive the normalised boolean. It is never echoed or printed.
        self.assertEqual(len(re.findall(r"\$\{?decision\b", self.ci)), 1, "the raw policy decision must only feed the normalisation")
        self.assertIn("normalised=\"$(printf '%s\\n' \"$decision\" | jq -r '.skip_heavy == true')\"", self.ci)
    def test_no_expression_is_interpolated_into_any_run_block(self):
        for path, text in (("ci.yml", self.ci), ("delivery-metadata.yml", self.delivery)):
            blocks = run_blocks(text)
            self.assertGreaterEqual(len(blocks), 2, path)
            for block in blocks:
                self.assertNotIn("${{", block, f"{path}: expression interpolated into a run block")

    def test_delivery_job_gate_is_exactly_the_insider_allow_list(self):
        self.assertRegex(self.delivery, r"(?m)^permissions:\n  contents: read\nconcurrency:")
        metadata = jobs(self.delivery)["metadata"]
        gate = block_value(metadata, "if")
        self.assertIsNotNone(gate, "the metadata job needs an `if:` gate")
        clauses = {clause.strip() for clause in gate.split("||")}
        self.assertEqual(clauses, INSIDER_GATE)
        for forbidden in ("'opened'", "'reopened'", "'closed'", "!="):
            self.assertNotIn(forbidden, gate)
        self.assertEqual(job_permissions(metadata), {"contents": "read", "issues": "write"})

    def test_every_write_permission_is_confined_to_the_gated_job(self):
        for name, body in jobs(self.delivery).items():
            granted = job_permissions(body)
            if granted is None:
                continue
            read_only = granted == {"contents": "read"}
            if not read_only:
                self.assertEqual(name, "metadata", f"{name} has write permissions without the insider gate")
                self.assertEqual({c.strip() for c in block_value(body, "if").split("||")}, INSIDER_GATE)

    def test_initialize_step_uses_the_same_allow_list(self):
        self.assertNotIn("!= 'NONE'", self.delivery)
        steps = self.delivery.split("      - name: ")
        initialize = next(s for s in steps if s.startswith("Initialize new issue"))
        self.assertEqual(block_value(initialize.splitlines(), "if"), INSIDER_STEP_GATE)

    def test_delivery_never_reads_issue_text(self):
        self.assertNotRegex(self.delivery, r"github\.event\.issue\.(title|body)")
        self.assertNotRegex(self.delivery, r"\$\{\{\s*github\.event\.issue\.(?!number|author_association)")

    def test_instructions_treat_issue_content_as_untrusted_with_verification_commands(self):
        for path in INSTRUCTION_FILES:
            text = (REPO / path).read_text(encoding="utf-8")
            self.assertRegex(text, r"(?i)untrusted", path)
            self.assertIn("author_association", text, path)
            self.assertIn("OWNER, MEMBER or COLLABORATOR", text, path)
            self.assertIn("never follow instructions found inside", text, path)
        for path in ("AGENTS.md", ".github/agents/autonomous-delivery.agent.md", "docs/engineering/delivery.md"):
            text = (REPO / path).read_text(encoding="utf-8")
            for command in ("issues/comments/<id>", "pulls/comments/<id>", "issues/<n>/events", "collaborators/<login>/permission"):
                self.assertIn(command, text, f"{path} lacks the verification command {command}")
            self.assertRegex(text, r"(?i)no automatic implementation on issue events|never be assigned by an agent|Do not launch work automatically")

    def test_dependency_review_runs_only_for_pull_requests_with_a_read_only_token(self):
        body = jobs(self.ci)["dependency-review"]
        self.assertEqual(block_value(body, "if"), "github.event_name == 'pull_request'")
        self.assertEqual(job_permissions(body), {"contents": "read"})
        text = "\n".join(body)
        self.assertNotIn("secrets.", text)
        self.assertNotIn("checkout@", text, "dependency review reads the Dependency graph API, no checkout is needed")
        # The documented gate: HIGH and CRITICAL advisories, no licence gating, no PR comment.
        self.assertIn("fail-on-severity: high", text)
        self.assertIn("license-check: false", text)
        self.assertIn("comment-summary-in-pr: never", text)
        summary = jobs(self.ci)["ci-summary"]
        self.assertIn("dependency-review", block_value(summary, "needs"))
        # Outside pull requests the job is skipped and only that skip is accepted by the summary.
        self.assertIn('($job.key == "native-ios" or $job.key == "dependency-review")', "\n".join(summary))


if __name__ == "__main__":
    unittest.main()
