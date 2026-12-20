#!/usr/bin/env bash
# Deploy the production CANDIDATE. This script never approves anything: a human must set
# APPROVAL=yes after the release review, and the target must be a disposable/approved host.
set -euo pipefail

ENV_FILE="${ENV_FILE:-.env.prod}"
COMPOSE_FILE="${COMPOSE_FILE:-compose.prod.yaml}"
APPROVAL="${APPROVAL:-}"
# Optional hooks. Defaults keep the production procedure unchanged in effect:
#   PULL_POLICY       compose pull policy, "missing" (default) or "always". "missing" pulls only images
#                     absent from the host, which covers both registry-pushed images and images
#                     transferred with docker save/load (no registry yet; see infra/env.prod.example).
#                     "always" forces a registry pull of every image and therefore rejects local-only
#                     images.
#   COMPOSE_OVERRIDE  additional Compose file applied after COMPOSE_FILE (drill-only; e.g. the derived
#                     Caddyfile override in scripts/ops/prod-drill.sh). Empty = COMPOSE_FILE alone.
#   HEALTH_CURL_ARGS  extra curl arguments for the final health check, whitespace-separated, e.g.
#                     "--cacert /path/root.crt --resolve host:443:127.0.0.1" for a private-CA drill.
#                     Empty = plain curl against https://$DUOVITA_DOMAIN (production ACME certificate).
#                     Guarded (check_health_curl_args): no -k/--insecure, also not inside a short-option
#                     cluster such as -sk/-kfsS; no -K/--config, --proxy, --preproxy, --connect-to;
#                     HEALTH_URL must start with https://. --cacert/--resolve/--ssl-no-revoke are allowed.
#   Hooks are operator shell variables: setting one of them inside the env file is refused.
PULL_POLICY="${PULL_POLICY:-missing}"
COMPOSE_OVERRIDE="${COMPOSE_OVERRIDE:-}"
HEALTH_CURL_ARGS="${HEALTH_CURL_ARGS:-}"
#   IMAGES_LOCK        path to images.lock.json from scripts/ops/ci-docker-export.sh. REQUIRED in the
#                      runbook for images transferred with docker save/load: every image variable is
#                      looked up by tag; digest refs (repo@sha256:... or a bare sha256:...) by digest
#                      suffix over repoDigests/localRepoDigests or by imageId. The local docker image ID
#                      must then equal the recorded imageId, and a missing entry refuses the deploy.
#   DRILL_SYNTHETIC_AUTH=yes  the only way to deploy an effective Auth__AllowSyntheticAuth=true
#                      (password-less admin-capable sessions); reserved for scripts/ops/prod-drill.sh.
IMAGES_LOCK="${IMAGES_LOCK:-}"
DRILL_SYNTHETIC_AUTH="${DRILL_SYNTHETIC_AUTH:-}"

fail() { echo "ERROR: $*" >&2; exit 1; }

# The final health check is deploy.sh's only TLS proof: verification may neither be disabled nor
# redirected. -k/--insecure is rejected also inside short-option clusters (-sk, -kfsS); -K/--config
# could load the same settings from a file; --proxy/--preproxy/--connect-to would send the check
# somewhere else. --cacert, --resolve and --ssl-no-revoke stay allowed (private-CA drills).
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
  case "$key" in
    PULL_POLICY|COMPOSE_OVERRIDE|HEALTH_CURL_ARGS|HEALTH_URL|IMAGES_LOCK|DRILL_SYNTHETIC_AUTH)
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

[[ "$PULL_POLICY" == "missing" || "$PULL_POLICY" == "always" ]] || fail "PULL_POLICY must be missing or always (got: $PULL_POLICY)"
if [[ -n "$COMPOSE_OVERRIDE" ]]; then
  [[ -f "$COMPOSE_OVERRIDE" ]] || fail "COMPOSE_OVERRIDE file not found: $COMPOSE_OVERRIDE"
  if command -v sha256sum >/dev/null 2>&1; then
    echo "COMPOSE_OVERRIDE active: $COMPOSE_OVERRIDE sha256=$(sha256sum "$COMPOSE_OVERRIDE" | cut -d' ' -f1)"
  else
    echo "COMPOSE_OVERRIDE active: $COMPOSE_OVERRIDE sha256=$(shasum -a 256 "$COMPOSE_OVERRIDE" | cut -d' ' -f1)"
  fi
fi

compose() {
  # COMPOSE_OVERRIDE is appended as a second -f file (Compose merges by service/container path).
  local -a extra=()
  [[ -n "$COMPOSE_OVERRIDE" ]] && extra=(-f "$COMPOSE_OVERRIDE")
  docker compose --env-file "$ENV_FILE" -f "$COMPOSE_FILE" "${extra[@]}" "$@"
}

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
effective_json="$(compose config --format json)" || fail "compose config failed"
# Production safety: the effective api environment must not enable the password-less synthetic login
# unless the caller explicitly runs a disposable drill (scripts/ops/prod-drill.sh sets DRILL_SYNTHETIC_AUTH=yes).
synthetic="$(printf '%s' "$effective_json" | sed -n 's/.*"Auth__AllowSyntheticAuth": *"\([^"]*\)".*/\1/p' | head -n1)"
synthetic="${synthetic,,}"   # .NET parses booleans case-insensitively: True/TRUE enable the login as well
if [[ "$synthetic" == "true" && "$DRILL_SYNTHETIC_AUTH" != "yes" ]]; then
  fail "effective Auth__AllowSyntheticAuth=true (password-less admin-capable sessions); refusing to deploy outside a disposable drill (DRILL_SYNTHETIC_AUTH=yes is reserved for scripts/ops/prod-drill.sh)"
fi
echo "    effective Auth__AllowSyntheticAuth=${synthetic:-<unset>}"

echo "==> Pulling immutable images (policy: $PULL_POLICY)"
compose pull --policy "$PULL_POLICY"
if [[ -n "$IMAGES_LOCK" ]]; then
  [[ -f "$IMAGES_LOCK" ]] || fail "IMAGES_LOCK file not found: $IMAGES_LOCK"
  command -v jq >/dev/null 2>&1 || fail "IMAGES_LOCK=$IMAGES_LOCK needs jq on PATH"
  echo "==> Verifying local image IDs against $IMAGES_LOCK"
  for var in API_IMAGE WORKER_IMAGE MIGRATIONS_IMAGE POSTGRES_IMAGE CADDY_IMAGE; do
    ref="${!var}"
    # Tag refs match .tag exactly. Digest refs (repo:tag@sha256:..., repo@sha256:... or a bare sha256:...)
    # match by digest suffix over repoDigests and localRepoDigests, or by imageId (under the containerd
    # image store a digest-pulled image has imageId == manifest digest).
    locked_id="$(jq -r --arg ref "$ref" '
      def digests: ((.repoDigests // []) + (.localRepoDigests // []));
      .images[]
      | select(
          .tag == $ref
          or ( ($ref | test("^(.*@)?sha256:"))
               and ( .imageId == ($ref | split("@") | last)
                     or any(digests[]; endswith("@" + ($ref | split("@") | last))) ) ) )
      | .imageId' "$IMAGES_LOCK" | head -n1)"
    [[ -n "$locked_id" && "$locked_id" != "null" ]] || fail "$var=$ref has no entry in $IMAGES_LOCK (matched by tag, or by digest suffix over repoDigests/localRepoDigests, or by imageId for sha256 refs)"
    local_id="$(docker image inspect --format '{{.Id}}' "$ref" 2>/dev/null)" || fail "$var=$ref is not present locally; IMAGES_LOCK requires pre-loaded images (docker load)"
    [[ "$local_id" == "$locked_id" ]] || fail "$var=$ref: local image ID $local_id != images.lock.json imageId $locked_id (refusing to deploy a different image)"
    echo "    $var=$ref image ID matches $IMAGES_LOCK ($local_id)"
  done
fi
# Always record the local image IDs of what will run (PULL_POLICY=missing leaves present images untouched).
for var in API_IMAGE WORKER_IMAGE MIGRATIONS_IMAGE POSTGRES_IMAGE CADDY_IMAGE; do
  ref="${!var}"
  local_id="$(docker image inspect --format '{{.Id}}' "$ref" 2>/dev/null)" || fail "$var=$ref is not present after pull (policy $PULL_POLICY)"
  echo "    $var=$ref local image ID: $local_id"
done

echo "==> Running migrations and starting services (health-gated)"
compose up -d --wait --wait-timeout 180 --remove-orphans
wait_healthy api
wait_healthy worker

health_url="${HEALTH_URL:-https://$DUOVITA_DOMAIN/api/health/ready}"
# shellcheck disable=SC2206  # HEALTH_CURL_ARGS is an operator-provided whitespace-separated list
health_args=(${HEALTH_CURL_ARGS:-})
echo "==> Checking $health_url${HEALTH_CURL_ARGS:+ (curl args: $HEALTH_CURL_ARGS)}"
for _ in $(seq 1 30); do
  if curl -fsS "$health_url" "${health_args[@]}" >/dev/null 2>&1; then
  echo "DEPLOY PASS: $health_url is healthy"
  compose ps
  exit 0
  fi
  sleep 5
done

compose ps
compose logs --no-color --tail 200
fail "health check did not pass: $health_url"
