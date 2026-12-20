"""Normalize an OpenAPI document to its structural contract surface.

Keeps paths, components (schemas, securitySchemes, parameters, responses), the global
`security` requirement and per-operation `security` requirements, while dropping
descriptions, summaries, operationIds, examples, tags, deprecated flags and deployment
info (info/servers). Used by scripts/ops/openapi-drift.sh to compare contracts/openapi.json
with the generated document.
"""

from __future__ import annotations

import json
import sys
from typing import Any

VOLATILE_KEYS = {
    "description",
    "summary",
    "operationId",
    "externalDocs",
    "example",
    "examples",
    "tags",
    "deprecated",
}


def scrub(node: Any) -> Any:
    if isinstance(node, dict):
        return {key: scrub(value) for key, value in node.items() if key not in VOLATILE_KEYS}
    if isinstance(node, list):
        return [scrub(item) for item in node]
    return node


def main() -> None:
    if len(sys.argv) != 3:
        print("usage: openapi_normalize.py <input.json> <output.json>", file=sys.stderr)
        raise SystemExit(2)

    source, destination = sys.argv[1], sys.argv[2]
    with open(source, encoding="utf-8") as handle:
        document = json.load(handle)

    components = document.get("components", {})
    normalized = {
        "security": scrub(document.get("security", [])),
        "paths": scrub(document.get("paths", {})),
        "components": {
            "schemas": scrub(components.get("schemas", {})),
            "securitySchemes": scrub(components.get("securitySchemes", {})),
            "parameters": scrub(components.get("parameters", {})),
            "responses": scrub(components.get("responses", {})),
        },
    }

    with open(destination, "w", encoding="utf-8") as handle:
        json.dump(normalized, handle, indent=2, sort_keys=True, ensure_ascii=False)
        handle.write("\n")


if __name__ == "__main__":
    main()
