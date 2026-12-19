#!/usr/bin/env bash
# Roll back application images to a previous approved release.
# Database schema rollback is a separate decision: if a migration is destructive, restore from
# backup instead. This script always takes a fresh logical backup before touching containers.
set -euo pipefail

ENV_FILE="${ENV_FILE:-.env.prod}"
COMPOSE_FILE="${COMPOSE_FILE:-compose.prod.yaml}"
PREVIOUS_ENV_FILE="${1:?Usage: rollback.sh <previous-env-file>}"
APPROVAL="${APPROVAL:-}"

fail() { echo "ERROR: $*" >&2; exit 1; }

[[ "$APPROVAL" == "yes" ]] || fail "refusing to roll back: set APPROVAL=yes only after explicit human approval"
[[ -f "$ENV_FILE" ]] || fail "env file not found: $ENV_FILE"
[[ -f "$PREVIOUS_ENV_FILE" ]] || fail "previous env file not found: $PREVIOUS_ENV_FILE"

# Load KEY=VALUE literally so the pre-rollback backup and Compose see the same secrets/config.
while IFS= read -r line || [[ -n "$line" ]]; do
  [[ -z "$line" || "$line" == \#* ]] && continue
  key="${line%%=*}"
  value="${line#*=}"
  [[ "$key" == "$line" ]] && continue
  if [[ ${value:0:1} == '"' && ${value: -1} == '"' ]]; then
    value="${value:1:${#value}-2}"
  elif [[ ${value:0:1} == "'" && ${value: -1} == "'" ]]; then
    value="${value:1:${#value}-2}"
  fi
  export "$key=$value"
done < "$ENV_FILE"
export COMPOSE_FILE

rollback_services="${ROLLBACK_SERVICES:-api worker caddy}"

echo "==> Taking a pre-rollback backup"
# backup.sh requires BACKUP_PASSPHRASE (or an explicit synthetic-only opt-in); never force plaintext.
if ! REQUIRE_OFFSITE=0 bash scripts/ops/backup.sh; then
  fail "pre-rollback backup failed; refusing to roll back"
fi

# Take only immutable image references from the previous env. Secrets stay in the current env.
for var in API_IMAGE WORKER_IMAGE MIGRATIONS_IMAGE; do
  value="$(grep -E "^${var}=" "$PREVIOUS_ENV_FILE" | tail -n1 | cut -d= -f2-)"
  value="${value%\"}"; value="${value#\"}"
  value="${value%\'}"; value="${value#\'}"
  [[ -n "$value" ]] || fail "$var missing in $PREVIOUS_ENV_FILE"
  if [[ "$value" == *latest* || "$value" != *@sha256:* && "$value" != *:* ]]; then
	fail "$var in $PREVIOUS_ENV_FILE is not immutable: $value"
  fi
  export "$var=$value"
done

compose() { docker compose --env-file "$ENV_FILE" -f "$COMPOSE_FILE" "$@"; }

wait_healthy() {
  local service="$1" id status
  id="$(compose ps -q "$service")"
  [[ -n "$id" ]] || fail "$service is not running"
  for _ in $(seq 1 60); do
    status="$(docker inspect --format '{{.State.Health.Status}}' "$id" 2>/dev/null || echo unknown)"
    if [[ "$status" == "healthy" ]]; then
      echo "$service health: healthy"
      return 0
    fi
    sleep 5
  done
  fail "$service did not become healthy (status=$status)"
}

echo "==> Validating rollback configuration"
compose config -q

echo "==> Recreating api/worker/caddy with previous images"
compose up -d --no-build --pull never --force-recreate --remove-orphans --wait --wait-timeout 180 $rollback_services
wait_healthy api
wait_healthy worker

health_url="${HEALTH_URL:-https://${DUOVITA_DOMAIN:?Set DUOVITA_DOMAIN}/api/health/ready}"
echo "==> Checking $health_url"
for _ in $(seq 1 30); do
  if curl -fsS "$health_url" >/dev/null 2>&1; then
	echo "ROLLBACK PASS: $health_url is healthy"
	compose ps
	exit 0
  fi
  sleep 5
done

compose ps
compose logs --no-color --tail 200
fail "rollback health check did not pass: $health_url"
