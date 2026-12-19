#!/usr/bin/env bash
# Deploy the production CANDIDATE. This script never approves anything: a human must set
# APPROVAL=yes after the release review, and the target must be a disposable/approved host.
set -euo pipefail

ENV_FILE="${ENV_FILE:-.env.prod}"
COMPOSE_FILE="${COMPOSE_FILE:-compose.prod.yaml}"
APPROVAL="${APPROVAL:-}"

fail() { echo "ERROR: $*" >&2; exit 1; }

[[ "$APPROVAL" == "yes" ]] || fail "refusing to deploy: set APPROVAL=yes only after explicit human approval"
[[ -f "$ENV_FILE" ]] || fail "env file not found: $ENV_FILE"
[[ -f "$COMPOSE_FILE" ]] || fail "compose file not found: $COMPOSE_FILE"

if git rev-parse --is-inside-work-tree >/dev/null 2>&1; then
  if git ls-files --error-unmatch "$ENV_FILE" >/dev/null 2>&1; then
  fail "$ENV_FILE is tracked by Git; production secrets must stay outside Git"
  fi
fi

# Parse KEY=VALUE literally (source would execute unquoted values such as
# MIGRATIONS_COMMAND=dotnet DuoVita.Migrations.dll as shell commands).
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

required=(API_IMAGE WORKER_IMAGE MIGRATIONS_IMAGE POSTGRES_IMAGE CADDY_IMAGE
  POSTGRES_PASSWORD DUOVITA_DOMAIN MIGRATIONS_COMMAND CADDY_DATA_DIR CADDY_CONFIG_DIR)
for var in "${required[@]}"; do
  [[ -n "${!var:-}" ]] || fail "$var is required in $ENV_FILE"
done

for var in API_IMAGE WORKER_IMAGE MIGRATIONS_IMAGE POSTGRES_IMAGE CADDY_IMAGE; do
  ref="${!var}"
  if [[ "$ref" == *latest* ]]; then
  fail "$var uses a floating tag: $ref (use an immutable tag or digest)"
  fi
  if [[ "$ref" != *@sha256:* && "$ref" != *:* ]]; then
  fail "$var has no tag or digest: $ref"
  fi
done

for dir in "$CADDY_DATA_DIR" "$CADDY_CONFIG_DIR"; do
  [[ -d "$dir" ]] || fail "host directory missing: $dir (create with install -d -o 10001 -g 10001 -m 0750)"
  if command -v stat >/dev/null 2>&1 && [[ "$(uname -s)" != "MINGW"* && "$(uname -s)" != "MSYS"* ]]; then
  owner="$(stat -c %u "$dir" 2>/dev/null || echo unknown)"
  [[ "$owner" == "10001" ]] || fail "$dir must be owned by uid 10001 (found $owner)"
  fi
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

echo "==> Validating Compose"
compose config -q

echo "==> Pulling immutable images"
compose pull --policy always

echo "==> Running migrations and starting services (health-gated)"
compose up -d --wait --wait-timeout 180 --remove-orphans
wait_healthy api
wait_healthy worker

health_url="${HEALTH_URL:-https://$DUOVITA_DOMAIN/api/health/ready}"
echo "==> Checking $health_url"
for _ in $(seq 1 30); do
  if curl -fsS "$health_url" >/dev/null 2>&1; then
  echo "DEPLOY PASS: $health_url is healthy"
  compose ps
  exit 0
  fi
  sleep 5
done

compose ps
compose logs --no-color --tail 200
fail "health check did not pass: $health_url"
