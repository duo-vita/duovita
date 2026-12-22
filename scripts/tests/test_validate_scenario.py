"""Tests for the dependency-free first-home scenario validator."""

import copy
import importlib.util
import json
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]
SCRIPT = REPO / "scripts" / "validate-scenario.py"
CONTRACT = REPO / "specs" / "002-first-playable-chapter" / "contracts" / "first-home.v1.json"
SCHEMA = REPO / "specs" / "002-first-playable-chapter" / "contracts" / "scenario-v1.schema.json"
EXPECTED_HASH = "3b899b16c9a5c9c97a85ab8d585c836a66b5fdd0b3308ab681f24c20fa4e82c7"

spec = importlib.util.spec_from_file_location("validate_scenario", SCRIPT)
assert spec is not None and spec.loader is not None
validate_scenario = importlib.util.module_from_spec(spec)
spec.loader.exec_module(validate_scenario)


class ValidateScenarioTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.scenario = validate_scenario.load_json(CONTRACT)
        cls.schema = validate_scenario.load_json(SCHEMA)

    def mutate(self, mutate):
        scenario = copy.deepcopy(self.scenario)
        mutate(scenario)
        return scenario

    def assert_invalid(self, scenario):
        with self.assertRaises(validate_scenario.ValidationError):
            validate_scenario.validate_schema(scenario, self.schema)
            validate_scenario.validate_content(scenario)

    def test_approved_contract_is_valid_and_has_recorded_hash(self):
        self.assertEqual(EXPECTED_HASH, validate_scenario.validate_file(CONTRACT, SCHEMA))

    def test_snapshot_hash_is_independent_of_whitespace_and_object_order(self):
        reordered = dict(reversed(list(self.scenario.items())))
        pretty = json.dumps(reordered, ensure_ascii=False, indent=4).encode("utf-8")
        self.assertEqual(EXPECTED_HASH, validate_scenario.snapshot_hash(json.loads(pretty)))

    def test_duplicate_json_properties_are_rejected(self):
        duplicate = CONTRACT.read_text(encoding="utf-8").replace(
            '"scenarioId": "first-home"',
            '"scenarioId": "first-home", "scenarioId": "first-home"',
            1,
        )
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "scenario.json"
            path.write_text(duplicate, encoding="utf-8")
            with self.assertRaisesRegex(validate_scenario.ValidationError, "duplicate object property"):
                validate_scenario.load_json(path)

    def test_schema_rejects_unapproved_properties(self):
        self.assert_invalid(self.mutate(lambda value: value.update({"unapproved": True})))

    def test_schema_const_does_not_coerce_boolean_and_integer(self):
        self.assert_invalid(self.mutate(lambda value: value["proposal"].update({"expires": 0})))
        self.assert_invalid(self.mutate(lambda value: value.update({"version": True})))

    def test_content_rejects_duplicate_item_ids(self):
        self.assert_invalid(self.mutate(lambda value: value["items"][1].update({"itemId": "bed"})))

    def test_content_rejects_duplicate_or_non_contiguous_ordering(self):
        self.assert_invalid(self.mutate(lambda value: value["items"][1].update({"ordering": 1})))

    def test_content_rejects_changed_exact_price(self):
        self.assert_invalid(self.mutate(lambda value: value["items"][0].update({"price": 351})))

    def test_content_rejects_changed_reason_code_order(self):
        self.assert_invalid(self.mutate(lambda value: value["reasonCodes"].reverse()))

    def test_cli_accepts_an_explicit_runtime_copy_path(self):
        with tempfile.TemporaryDirectory() as directory:
            runtime_path = Path(directory) / "scenario.json"
            runtime_path.write_text(CONTRACT.read_text(encoding="utf-8"), encoding="utf-8")
            result = subprocess.run(
                [sys.executable, str(SCRIPT), str(runtime_path), "--schema", str(SCHEMA)],
                cwd=REPO,
                text=True,
                capture_output=True,
                check=False,
            )
        self.assertEqual(0, result.returncode, result.stderr)
        self.assertIn(f"VALID sha256={EXPECTED_HASH}", result.stdout)

    def test_cli_reports_invalid_json_without_a_traceback(self):
        with tempfile.TemporaryDirectory() as directory:
            invalid_path = Path(directory) / "scenario.json"
            invalid_path.write_text("{", encoding="utf-8")
            result = subprocess.run(
                [sys.executable, str(SCRIPT), str(invalid_path), "--schema", str(SCHEMA)],
                cwd=REPO,
                text=True,
                capture_output=True,
                check=False,
            )
        self.assertEqual(1, result.returncode)
        self.assertIn("INVALID: invalid JSON", result.stderr)
        self.assertNotIn("Traceback", result.stderr)


if __name__ == "__main__":
    unittest.main()
