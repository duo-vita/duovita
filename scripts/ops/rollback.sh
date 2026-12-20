#!/usr/bin/env bash
# Roll back application images to a previous approved release.
# Database schema rollback is a separate decision: if a migration is destructive, restore from
# backup instead. This script always takes a fresh logical backup before touching containers.
set -euo pipefail

ENV_FILE="${ENV_FILE:-.env.prod}"
COMPOSE_FILE="${COMPOSE_FILE:-compose.prod.yaml}"
PREVIOUS_ENV_FILE="${1:?Usage: rollback.sh <previous-env-file>}"
APPROVAL="${APPROVAL:-}"
# Optional hook (default empty = plain curl against the production ACME certificate, unchanged):
#   HEALTH_CURL_ARGS  extra curl arguments for the final health check, whitespace-separated, e.g.
#                     "--cacert /path/root.crt --resolve host:443:127.0.0.1" for a private-CA drill.
#                     Same guard as deploy.sh: no -k/--insecure (also inside short-option clusters), no
#                     -K/--config, --proxy, --preproxy, --connect-to; HEALTH_URL must start with https://.
#   Hooks are operator shell variables: setting one of them inside the env file is refused.
HEALTH_CURL_ARGS="${HEALTH_CURL_ARGS:-}"
# DRILL_SYNTHETIC_AUTH=yes is the only way to roll back to an effective Auth__AllowSyntheticAuth=true
# (same production guard as deploy.sh); reserved for disposable drills.
DRILL_SYNTHETIC_AUTH="${DRILL_SYNTHETIC_AUTH:-}"

fail() { echo "ERROR: $*" >&2; exit 1; }

check_health_curl_args() {
  local re
  local -a forbidden=(
    '(^|[[:space:]])-[A-Za-z]*[kK][A-Za-z]*([[:space:]]|$)'
    '(^|[[:space:]])--insecure([[:space:]=]|$)'
    '(^|[[:space:]])--(config|proxy|preproxy|connect-to)([[:space:]=]|$)'
  )
  for re in "${forbidden[@]}"; do
    if [[ " $HEALTH_CURL_ARGS " =~ $re ]]; then
      local m="${BASH_REMATCH# }"; fail "HEALTH_CURL_ARGS must not disable or redirect TLS verification (matched '${m% }'): '$HEALTH_CURL_ARGS'"
    fi
  done
  [[ "${HEALTH_URL:-https://}" == https://* ]] || fail "HEALTH_URL must start with https:// (got: $HEALTH_URL)"
}
check_health_curl_args

[[ "$APPROVAL" == "yes" ]] || fail "refusing to roll back: set APPROVAL=yes only after explicit human approval"
[[ -f "$ENV_FILE" ]] || fail "env file not found: $ENV_FILE"
[[ -f "$PREVIOUS_ENV_FILE" ]] || fail "previous env file not found: $PREVIOUS_ENV_FILE"

# Load KEY=VALUE literally so the pre-rollback backup and Compose see the same secrets/config.
while IFS= read -r line || [[ -n "$line" ]]; do
  [[ -z "$line" || "$line" == \#* ]] && continue
  key="${line%%=*}"
  value="${line#*=}"
  [[ "$key" == "$line" ]] && continue
  case "$key" in
    HEALTH_CURL_ARGS|HEALTH_URL|DRILL_SYNTHETIC_AUTH)
      fail "$key is an operator hook (shell environment), not an env-file key; remove it from $ENV_FILE" ;;
  esac
  if [[ ${value:0:1} == '"' && ${value: -1} == '"' ]]; then
    value="${value:1:${#value}-2}"
  elif [[ ${value:0:1} == "'" && ${value: -1} == "'" ]]; then
    value="${value:1:${#value}-2}"
  fi
  export "$key=$value"
done < "$ENV_FILE"
check_health_curl_args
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
effective_json="$(compose config --format json)" || fail "compose config failed"
synthetic="$(printf '%s' "$effective_json" | sed -n 's/.*"Auth__AllowSyntheticAuth": *"\([^"]*\)".*/\1/p' | head -n1)"
synthetic="${synthetic,,}"   # .NET parses booleans case-insensitively: True/TRUE enable the login as well
if [[ "$synthetic" == "true" && "$DRILL_SYNTHETIC_AUTH" != "yes" ]]; then
  fail "effective Auth__AllowSyntheticAuth=true (password-less admin-capable sessions); refusing to roll back outside a disposable drill (DRILL_SYNTHETIC_AUTH=yes is reserved for scripts/ops/prod-drill.sh)"
fi
echo "    effective Auth__AllowSyntheticAuth=${synthetic:-<unset>}"

echo "==> Recreating api/worker/caddy with previous images"
compose up -d --no-build --pull never --force-recreate --remove-orphans --wait --wait-timeout 180 $rollback_services
wait_healthy api
wait_healthy worker

health_url="${HEALTH_URL:-https://${DUOVITA_DOMAIN:?Set DUOVITA_DOMAIN}/api/health/ready}"
# shellcheck disable=SC2206  # HEALTH_CURL_ARGS is an operator-provided whitespace-separated list
health_args=(${HEALTH_CURL_ARGS:-})
echo "==> Checking $health_url${HEALTH_CURL_ARGS:+ (curl args: $HEALTH_CURL_ARGS)}"
for _ in $(seq 1 30); do
  if curl -fsS "$health_url" "${health_args[@]}" >/dev/null 2>&1; then
	echo "ROLLBACK PASS: $health_url is healthy"
	compose ps
	exit 0
  fi
  sleep 5
done

compose ps
compose logs --no-color --tail 200
fail "rollback health check did not pass: $health_url"
