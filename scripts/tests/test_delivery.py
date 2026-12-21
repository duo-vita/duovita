"""Offline delivery helper checks; no network or credentials."""
import contextlib
import importlib.util
import io
import os
import sys
import subprocess
import tempfile
import unittest
from types import SimpleNamespace
from unittest.mock import patch
from pathlib import Path

path = Path(__file__).resolve().parents[1] / "delivery.py"
spec = importlib.util.spec_from_file_location("delivery", path)
d = importlib.util.module_from_spec(spec)
spec.loader.exec_module(d)

def item(*names, state="OPEN"):
    return {"number": 123, "state": state, "labels": [{"name": n} for n in names]}

class DeliveryTests(unittest.TestCase):
    def test_taxonomy(self):
        self.assertEqual(len(d.STAGES), 7)
        self.assertEqual(set(d.STAGES), set(d.CFG["transitions"]))
        self.assertTrue(all(set(t) <= set(d.STAGES) for t in d.CFG["transitions"].values()))
    def test_duplicate_stage_rejected(self):
        with self.assertRaises(SystemExit):
            d.stage_of(item("stage:ready", "stage:done"))
    def test_acceptance_cannot_be_skipped(self):
        with patch.object(d, "issue", return_value=item("stage:in-development")), patch.object(d,"gh") as gh:
            with self.assertRaises(SystemExit):
                d.move(123,"product-acceptance","test")
            gh.assert_not_called()
    def test_accepted_handoff_requires_candidate_and_report(self):
        with patch.object(d,"issue",return_value=item("stage:in-development")), patch.object(d,"gh") as gh, patch.object(d,"replace_labels") as replace:
            d.move(123,"product-acceptance","CI passed","a"*40,"https://github.com/duo-vita/duovita/pull/42#issuecomment-1")
            replace.assert_called_once_with(123,["stage:product-acceptance"])
            self.assertIn("Candidate: "+"a"*40,gh.call_args.kwargs["body"] if "body" in gh.call_args.kwargs else gh.call_args.args[-1])
    def test_legacy_stage_is_not_valid(self):
        with self.assertRaises(SystemExit):
            d.stage_of(item("stage:engineering-acceptance"))
    def test_blocked_cannot_be_claimed(self):
        with patch.object(d,"issue",return_value=item("stage:ready","flag:blocked")), patch.object(d,"gh") as gh:
            with self.assertRaises(SystemExit):
                d.move(123,"in-development","test")
            gh.assert_not_called()
    def test_closed_not_done(self):
        with patch.object(d,"issue",return_value=item("stage:ready-for-release",state="CLOSED")), patch.object(d,"gh") as gh:
            with self.assertRaises(SystemExit):
                d.move(123,"done","test")
            gh.assert_not_called()
    def test_valid_transition_preserves_labels(self):
        with patch.object(d,"issue",return_value=item("stage:ready","priority:P0","type:feature")), patch.object(d,"gh"), patch.object(d,"replace_labels") as replace:
            d.move(123,"in-development","approved spec and branch")
            replace.assert_called_once_with(123,["priority:P0","type:feature","stage:in-development"])
    def test_missing_evidence(self):
        with patch.object(d,"issue",return_value=item("stage:in-development")), patch.object(d,"gh") as gh:
            with self.assertRaises(SystemExit):
                d.move(123,"product-acceptance"," ")
            gh.assert_not_called()
    def test_gh_missing_from_path_is_actionable(self):
        stderr = io.StringIO()
        with patch.object(d.subprocess,"run",side_effect=FileNotFoundError("gh")), contextlib.redirect_stderr(stderr):
            with self.assertRaises(SystemExit) as ctx:
                d.gh("label","list")
        message = str(ctx.exception)
        self.assertIn("gh label list",message)
        self.assertIn("GitHub CLI",message)
        self.assertIn("PATH",message)
        self.assertNotIn("Traceback",message+stderr.getvalue())
    def test_gh_failure_reports_command_and_stderr_without_traceback(self):
        failure = subprocess.CalledProcessError(1,["gh","project","list"],
                                                stderr="token has not been granted the required scopes: ['read:project']")
        stderr = io.StringIO()
        with patch.object(d.subprocess,"run",side_effect=failure), contextlib.redirect_stderr(stderr):
            with self.assertRaises(SystemExit) as ctx:
                d.gh("project","list","--format","json",json_output=True)
        message = str(ctx.exception)
        self.assertIn("gh project list --format json",message)
        self.assertIn("exit code 1",message)
        self.assertIn("['read:project']",message)
        self.assertNotIn("Traceback",message+stderr.getvalue())
    def test_gh_unparseable_json_is_actionable(self):
        reply = SimpleNamespace(stdout="<html>not json</html>",stderr="")
        with patch.object(d.subprocess,"run",return_value=reply):
            with self.assertRaises(SystemExit) as ctx:
                d.gh("project","list",json_output=True)
        message = str(ctx.exception)
        self.assertIn("gh project list",message)
        self.assertIn("JSON",message)
        self.assertIn("not json",message)
    def test_gh_forwards_stderr_of_successful_calls(self):
        reply = SimpleNamespace(stdout='[]',stderr='warning: something to keep visible\n')
        stderr = io.StringIO()
        with patch.object(d.subprocess,"run",return_value=reply), contextlib.redirect_stderr(stderr):
            self.assertEqual(d.gh("label","list",json_output=True),[])
        self.assertIn('something to keep visible',stderr.getvalue())
    def test_gh_still_returns_parsed_and_plain_output(self):
        reply = SimpleNamespace(stdout='[{"name":"stage:ideas"}]',stderr="")
        with patch.object(d.subprocess,"run",return_value=reply):
            self.assertEqual(d.gh("label","list",json_output=True),[{"name":"stage:ideas"}])
            reply.stdout = "  ok\n"
            self.assertEqual(d.gh("api","x"),"ok")
    def test_cli_without_gh_prints_a_message_not_a_traceback(self):
        # Process-level check (review finding F3): assertRaises(SystemExit) cannot prove that no traceback is printed.
        env = dict(os.environ)
        with tempfile.TemporaryDirectory() as empty_path:
            env["PATH"] = empty_path
            proc = subprocess.run([sys.executable, str(path), "labels"], env=env, capture_output=True, text=True, check=False)
        self.assertNotEqual(proc.returncode, 0)
        self.assertNotIn("Traceback", proc.stderr)
        self.assertIn("GitHub CLI", proc.stderr)

if __name__=="__main__":
    unittest.main()
