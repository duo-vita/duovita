"""Offline delivery helper checks; no network or credentials."""
import importlib.util
import unittest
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

if __name__=="__main__":
    unittest.main()
