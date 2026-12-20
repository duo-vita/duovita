#!/usr/bin/env bash
# Regenerate the OpenAPI document from the running API (or OPENAPI_EXPORT_COMMAND) and compare
# its normalized contract surface against contracts/openapi.json (override with CONTRACT=...).
# Normalization drops descriptions, summaries, operationIds, examples, tags, deprecated flags and
# deployment info (info/servers), but keeps security schemes and global/per-operation security
# requirements so authentication regressions are detected.
set -euo pipefail

BASE_URL="${BASE_URL:-http://127.0.0.1:8080}"
CONTRACT="${CONTRACT:-contracts/openapi.json}"
OUT_DIR="${OUT_DIR:-build/openapi}"
mkdir -p "$OUT_DIR"

STARTED=0
cleanup() {
  if [[ "${KEEP_STACK:-0}" != "1" && "$STARTED" == "1" ]]; then
  docker compose down -v --remove-orphans >/dev/null 2>&1 || true
  fi
}
trap cleanup EXIT

if [[ -n "${OPENAPI_EXPORT_COMMAND:-}" ]]; then
  echo "==> Generating OpenAPI with OPENAPI_EXPORT_COMMAND"
  bash -c "$OPENAPI_EXPORT_COMMAND" > "$OUT_DIR/generated.json"
else
  STARTED=1
  echo "==> Starting synthetic stack"
  docker compose up --build -d
  curl --retry 30 --retry-delay 2 --retry-all-errors --fail "$BASE_URL/api/health/ready" >/dev/null
  echo "==> Fetching generated OpenAPI"
  if curl -fsS "$BASE_URL/swagger/v1/swagger.json" -o "$OUT_DIR/generated.json" 2>/dev/null; then
  echo "    using /swagger/v1/swagger.json"
  elif curl -fsS "$BASE_URL/openapi/v1.json" -o "$OUT_DIR/generated.json" 2>/dev/null; then
  echo "    using /openapi/v1.json"
  else
  echo "No OpenAPI endpoint at $BASE_URL/swagger/v1/swagger.json or $BASE_URL/openapi/v1.json" >&2
  echo "Set OPENAPI_EXPORT_COMMAND to the backend's static export command." >&2
  exit 2
  fi
fi

PYTHON="${PYTHON:-python3}"
command -v "$PYTHON" >/dev/null 2>&1 || PYTHON=python

echo "==> Normalizing"
"$PYTHON" scripts/ops/openapi_normalize.py "$OUT_DIR/generated.json" "$OUT_DIR/generated.normalized.json"
"$PYTHON" scripts/ops/openapi_normalize.py "$CONTRACT" "$OUT_DIR/contract.normalized.json"

echo "==> Diffing contract vs generated"
if diff -u "$OUT_DIR/contract.normalized.json" "$OUT_DIR/generated.normalized.json" > "$OUT_DIR/drift.diff"; then
  echo "OpenAPI drift check: PASS"
else
  echo "OpenAPI drift check: FAIL — see $OUT_DIR/drift.diff" >&2
  sed -n '1,200p' "$OUT_DIR/drift.diff" >&2
  exit 1
fi
