#!/usr/bin/env python3
"""Strict, dependency-free validator for the first-home scenario contract."""

from __future__ import annotations

import argparse
import hashlib
import json
import sys
from pathlib import Path
from typing import Any

REPO_ROOT = Path(__file__).resolve().parents[1]
DEFAULT_SCENARIO = REPO_ROOT / "specs/002-first-playable-chapter/contracts/first-home.v1.json"
DEFAULT_SCHEMA = REPO_ROOT / "specs/002-first-playable-chapter/contracts/scenario-v1.schema.json"

EXPECTED_ITEMS = [
    ("bed", 350, "sleeping-area", 1),
    ("sofa", 300, "sitting-area", 2),
    ("table-kitchen", 200, "dining-area", 3),
    ("game-console", 400, "entertainment-corner", 4),
    ("weekend-trip", 450, "memory-board", 5),
]
EXPECTED_REASON_CODES = [
    "comfort",
    "fun-together",
    "practical",
    "i-like-it",
    "save-for-later",
]
SUPPORTED_SCHEMA_KEYWORDS = {
    "$schema",
    "$id",
    "$defs",
    "$ref",
    "type",
    "required",
    "additionalProperties",
    "properties",
    "const",
    "enum",
    "items",
    "minItems",
    "maxItems",
    "uniqueItems",
    "minimum",
    "maximum",
    "minLength",
}


class ValidationError(ValueError):
    """A deterministic scenario validation failure."""


def _reject_duplicate_keys(pairs: list[tuple[str, Any]]) -> dict[str, Any]:
    result: dict[str, Any] = {}
    for key, value in pairs:
        if key in result:
            raise ValidationError(f"duplicate object property {key!r}")
        result[key] = value
    return result


def load_json(path: Path) -> Any:
    try:
        with path.open("r", encoding="utf-8") as stream:
            return json.load(stream, object_pairs_hook=_reject_duplicate_keys)
    except FileNotFoundError as exc:
        raise ValidationError(f"file not found: {path}") from exc
    except UnicodeDecodeError as exc:
        raise ValidationError(f"file is not valid UTF-8: {path}") from exc
    except json.JSONDecodeError as exc:
        raise ValidationError(f"invalid JSON in {path}: line {exc.lineno}, column {exc.colno}: {exc.msg}") from exc


def canonical_json(document: Any) -> bytes:
    """Return the stable UTF-8 representation used for snapshot hashing."""
    return json.dumps(document, ensure_ascii=False, sort_keys=True, separators=(",", ":")).encode("utf-8")


def snapshot_hash(document: Any) -> str:
    return hashlib.sha256(canonical_json(document)).hexdigest()


def _json_equal(left: Any, right: Any) -> bool:
    """Compare JSON values without Python's True == 1 coercion."""
    return canonical_json(left) == canonical_json(right)


def _resolve_reference(root: dict[str, Any], reference: str) -> dict[str, Any]:
    if not reference.startswith("#/"):
        raise ValidationError(f"unsupported schema reference {reference!r}")
    current: Any = root
    for encoded_part in reference[2:].split("/"):
        part = encoded_part.replace("~1", "/").replace("~0", "~")
        if not isinstance(current, dict) or part not in current:
            raise ValidationError(f"unresolvable schema reference {reference!r}")
        current = current[part]
    if not isinstance(current, dict):
        raise ValidationError(f"schema reference {reference!r} does not resolve to an object")
    return current


def _actual_type(value: Any) -> str:
    if value is None:
        return "null"
    if isinstance(value, bool):
        return "boolean"
    if isinstance(value, int):
        return "integer"
    if isinstance(value, float):
        return "number"
    if isinstance(value, str):
        return "string"
    if isinstance(value, list):
        return "array"
    if isinstance(value, dict):
        return "object"
    return type(value).__name__


def _validate_schema_keywords(schema: Any, path: str) -> None:
    if not isinstance(schema, dict):
        raise ValidationError(f"schema at {path} must be an object")
    unsupported = set(schema) - SUPPORTED_SCHEMA_KEYWORDS
    if unsupported:
        raise ValidationError(f"unsupported schema keyword(s) at {path}: {', '.join(sorted(unsupported))}")
    properties = schema.get("properties")
    if properties is not None:
        if not isinstance(properties, dict):
            raise ValidationError(f"schema properties at {path} must be an object")
        for name, child in properties.items():
            _validate_schema_keywords(child, f"{path}/properties/{name}")
    items = schema.get("items")
    if items is not None:
        _validate_schema_keywords(items, f"{path}/items")
    definitions = schema.get("$defs")
    if definitions is not None:
        if not isinstance(definitions, dict):
            raise ValidationError(f"schema $defs at {path} must be an object")
        for name, child in definitions.items():
            _validate_schema_keywords(child, f"{path}/$defs/{name}")


def _validate_instance(value: Any, schema: dict[str, Any], root: dict[str, Any], path: str) -> None:
    if "$ref" in schema:
        if len(schema) != 1:
            raise ValidationError(f"schema reference at {path} cannot have sibling keywords")
        _validate_instance(value, _resolve_reference(root, schema["$ref"]), root, path)
        return

    expected_type = schema.get("type")
    if expected_type is not None:
        actual_type = _actual_type(value)
        type_matches = actual_type == expected_type or (expected_type == "number" and actual_type == "integer")
        if not type_matches:
            raise ValidationError(f"{path}: expected {expected_type}, got {actual_type}")

    if "const" in schema and not _json_equal(value, schema["const"]):
        raise ValidationError(f"{path}: expected constant {schema['const']!r}, got {value!r}")
    if "enum" in schema and not any(_json_equal(value, allowed) for allowed in schema["enum"]):
        raise ValidationError(f"{path}: value {value!r} is not one of {schema['enum']!r}")

    if isinstance(value, dict):
        required = schema.get("required", [])
        missing = [name for name in required if name not in value]
        if missing:
            raise ValidationError(f"{path}: missing required propert{'y' if len(missing) == 1 else 'ies'} {missing!r}")
        properties = schema.get("properties", {})
        for name, child in value.items():
            if name in properties:
                _validate_instance(child, properties[name], root, f"{path}/{name}")
            elif schema.get("additionalProperties") is False:
                raise ValidationError(f"{path}: unexpected property {name!r}")

    if isinstance(value, list):
        if len(value) < schema.get("minItems", 0):
            raise ValidationError(f"{path}: has fewer than {schema['minItems']} items")
        if "maxItems" in schema and len(value) > schema["maxItems"]:
            raise ValidationError(f"{path}: has more than {schema['maxItems']} items")
        if schema.get("uniqueItems"):
            encoded = [canonical_json(item) for item in value]
            if len(encoded) != len(set(encoded)):
                raise ValidationError(f"{path}: contains duplicate items")
        item_schema = schema.get("items")
        if item_schema is not None:
            for index, child in enumerate(value):
                _validate_instance(child, item_schema, root, f"{path}/{index}")

    if isinstance(value, str) and len(value) < schema.get("minLength", 0):
        raise ValidationError(f"{path}: has fewer than {schema['minLength']} characters")
    if isinstance(value, int) and not isinstance(value, bool):
        if "minimum" in schema and value < schema["minimum"]:
            raise ValidationError(f"{path}: is below minimum {schema['minimum']}")
        if "maximum" in schema and value > schema["maximum"]:
            raise ValidationError(f"{path}: is above maximum {schema['maximum']}")


def validate_schema(document: Any, schema: Any) -> None:
    if not isinstance(schema, dict):
        raise ValidationError("root schema must be an object")
    _validate_schema_keywords(schema, "#")
    if not isinstance(document, dict):
        raise ValidationError("scenario must be a JSON object")

    schema_marker = document.get("$schema")
    if schema_marker != "./scenario-v1.schema.json":
        raise ValidationError("$/$schema: expected './scenario-v1.schema.json'")
    instance = {key: value for key, value in document.items() if key != "$schema"}
    _validate_instance(instance, schema, schema, "$")


def validate_content(document: dict[str, Any]) -> None:
    items = document.get("items")
    if not isinstance(items, list):
        raise ValidationError("$/items: must be an array")

    actual_items = [
        (item.get("itemId"), item.get("price"), item.get("scenePosition"), item.get("ordering"))
        for item in items
        if isinstance(item, dict)
    ]
    if actual_items != EXPECTED_ITEMS:
        raise ValidationError(f"$/items: expected exact catalog IDs, prices, positions and order {EXPECTED_ITEMS!r}")

    ids = [item_id for item_id, _, _, _ in actual_items] + [document["reserve"]["itemId"]]
    if len(ids) != len(set(ids)):
        raise ValidationError("item IDs must be unique across items and reserve")
    orderings = [ordering for _, _, _, ordering in actual_items] + [document["reserve"]["ordering"]]
    if len(orderings) != len(set(orderings)) or orderings != list(range(1, 7)):
        raise ValidationError("item orderings must be unique and exactly 1 through 6")
    if document.get("reasonCodes") != EXPECTED_REASON_CODES:
        raise ValidationError(f"$/reasonCodes: expected exact order {EXPECTED_REASON_CODES!r}")

    required_text = {
        "$/title": document["title"],
        "$/goal": document["goal"],
        "$/narrator/arrival": document["narrator"]["arrival"],
        "$/narrator/completion": document["narrator"]["completion"],
    }
    for item in items + [document["reserve"]]:
        required_text[f"$/{item['itemId']}/name"] = item["name"]
        required_text[f"$/{item['itemId']}/description"] = item["description"]
    for path, localized in required_text.items():
        if set(localized) != {"ru", "en"} or not all(value.strip() for value in localized.values()):
            raise ValidationError(f"{path}: must contain non-blank RU and EN text only")


def validate_file(scenario_path: Path, schema_path: Path) -> str:
    document = load_json(scenario_path)
    schema = load_json(schema_path)
    validate_schema(document, schema)
    assert isinstance(document, dict)
    validate_content(document)
    return snapshot_hash(document)


def _parse_args(argv: list[str]) -> argparse.Namespace:
    parser = argparse.ArgumentParser(description="Validate the first-home scenario schema and content invariants.")
    parser.add_argument("scenario", nargs="?", type=Path, default=DEFAULT_SCENARIO, help="scenario JSON path")
    parser.add_argument("--schema", type=Path, default=DEFAULT_SCHEMA, help="scenario schema JSON path")
    return parser.parse_args(argv)


def main(argv: list[str] | None = None) -> int:
    args = _parse_args(sys.argv[1:] if argv is None else argv)
    try:
        digest = validate_file(args.scenario.resolve(), args.schema.resolve())
    except (OSError, ValidationError) as exc:
        print(f"INVALID: {exc}", file=sys.stderr)
        return 1
    print(f"VALID sha256={digest} scenario={args.scenario.resolve()}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
