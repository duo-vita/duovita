import importlib.util
import unittest
from pathlib import Path
spec=importlib.util.spec_from_file_location("gate",Path(__file__).resolve().parents[1]/"commit_gate.py")
gate=importlib.util.module_from_spec(spec)
spec.loader.exec_module(gate)

class GateTests(unittest.TestCase):
    def test_accepted_snapshot(self):
        self.assertTrue(gate.validate({"tree":"t","base":"b","verdict":"ACCEPTED","report":"evidence"},{"tree":"t","base":"b"}))
    def test_stale_tree(self):
        self.assertFalse(gate.validate({"tree":"old","base":"b","verdict":"ACCEPTED","report":"evidence"},{"tree":"new","base":"b"}))
    def test_stale_base(self):
        self.assertFalse(gate.validate({"tree":"t","base":"old","verdict":"ACCEPTED","report":"evidence"},{"tree":"t","base":"new"}))
    def test_blocked(self):
        self.assertFalse(gate.validate({"tree":"t","base":"b","verdict":"BLOCKED","report":"evidence"},{"tree":"t","base":"b"}))
    def test_empty_report(self):
        self.assertFalse(gate.validate({"tree":"t","base":"b","verdict":"ACCEPTED","report":" "},{"tree":"t","base":"b"}))
