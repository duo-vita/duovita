#!/usr/bin/env bash
# Deploy the DuoVita TEST stand on a shared host (infra/README.md "Shared-host test stand").
# The script never approves anything: a human sets APPROVAL=yes. It touches only this Compose
# project: it loads and verifies the immutable images, starts the stack health-gated and checks it
# locally and through the shared host Caddy. It never edits Caddy, PostgreSQL, the firewall or
# another project's files; those steps are the documented operator procedure in the README.
#
# Operator variables (shell environment; setting them inside the env file is refused):
#   APPROVAL=yes               required for any change; without it the script refuses
#   --check                    verify the exact revision/images plus health, TLS and public safety gates
#   ENV_FILE                   default deploy/.env (chmod 600, outside Git)
#   COMPOSE_FILE               default infra/test/compose.test.yaml
#   IMAGES_DIR                 CI export directory (images.lock.json, SHA256SUMS, *.tar.gz); default ./images
#   LOAD_IMAGES=yes|no         default no: verify the images already loaded. yes: verify every tarball
#                              against SHA256SUMS, docker load it and retag it to <repo>:<12-char source
#                              revision>
#   CHECK_PUBLIC=yes|no        default yes: also check https://$DUOVITA_DOMAIN with strict TLS; use no
#                              for the first start, before the Caddy site exists
#   SYNTHETIC_AUTH_APPROVED=yes  the only way to run with AUTH_ALLOW_SYNTHETIC_AUTH=true; the env file
#                              must then name the owner decision in SYNTHETIC_AUTH_APPROVAL_REF
set -euo pipefail

CHECK_ONLY=no
[[ "${1:-}" == "--check" ]] && CHECK_ONLY=yes
ENV_FILE="${ENV_FILE:-deploy/.env}"
COMPOSE_FILE="${COMPOSE_FILE:-infra/test/compose.test.yaml}"
IMAGES_DIR="${IMAGES_DIR:-images}"
LOAD_IMAGES="${LOAD_IMAGES:-no}"
CHECK_PUBLIC="${CHECK_PUBLIC:-yes}"
APPROVAL="${APPROVAL:-}"
SYNTHETIC_AUTH_APPROVED="${SYNTHETIC_AUTH_APPROVED:-}"
LOCK_CHECK="${LOCK_CHECK:-scripts/ops/images_lock_check.py}"

fail() { echo "ERROR: $*" >&2; exit 1; }
[[ $# -eq 0 || ( $# -eq 1 && "${1:-}" == "--check" ) ]] || fail "unknown argument (only --check is accepted): $*"

for tool in docker curl python3; do
  command -v "$tool" >/dev/null 2>&1 || fail "$tool is required on PATH"
done
docker compose version >/dev/null 2>&1 || fail "docker compose v2 plugin is required"

[[ "$CHECK_ONLY" == yes || "$APPROVAL" == "yes" ]] || fail "refusing to deploy: set APPROVAL=yes only after explicit human approval"
[[ -f "$ENV_FILE" ]] || fail "env file not found: $ENV_FILE"
[[ -f "$COMPOSE_FILE" ]] || fail "compose file not found: $COMPOSE_FILE"

if git rev-parse --is-inside-work-tree >/dev/null 2>&1; then
  if git ls-files --error-unmatch "$ENV_FILE" >/dev/null 2>&1; then
    fail "$ENV_FILE is tracked by Git; secrets must stay outside Git"
  fi
fi

# Parse KEY=VALUE literally (source would execute unquoted values such as MIGRATIONS_COMMAND).
# A trailing CR is dropped so an env file edited on Windows (CRLF) still yields clean values.
# Only the keys below are read: operator variables belong to the shell environment, and PATH,
# LD_PRELOAD, DOCKER_HOST, COMPOSE_PROJECT_NAME... from a file must never reach the tools below.
stand_keys="DUOVITA_PROJECT DUOVITA_DOMAIN APP_PORT API_PORT DB_NAME DB_USER DB_PASSWORD API_IMAGE"
stand_keys="$stand_keys WORKER_IMAGE MIGRATIONS_IMAGE WEB_IMAGE MIGRATIONS_COMMAND WEB_CADDYFILE"
stand_keys="$stand_keys AUTH_ALLOW_SYNTHETIC_AUTH AUTH_ALLOW_SYNTHETIC_ADMIN_AUTH SYNTHETIC_AUTH_APPROVAL_REF"
stand_keys="$stand_keys API_RATE_LIMIT_PERMIT_LIMIT API_RATE_LIMIT_WINDOW_SECONDS"
stand_keys="$stand_keys API_UID API_GID WORKER_UID WORKER_GID MIGRATIONS_UID MIGRATIONS_GID"
while IFS= read -r line || [[ -n "$line" ]]; do
  line="${line%$'\r'}"
  [[ -z "$line" || "$line" == \#* ]] && continue
  key="${line%%=*}"
  value="${line#*=}"
  [[ "$key" == "$line" ]] && continue
  case "$key" in
    APPROVAL|CHECK_PUBLIC|COMPOSE_FILE|ENV_FILE|IMAGES_DIR|LOAD_IMAGES|SYNTHETIC_AUTH_APPROVED)
      fail "$key is an operator variable (shell environment), not an env-file key; remove it from $ENV_FILE" ;;
  esac
  case " $stand_keys " in
    *" $key "*) ;;
    *) fail "$key is not a stand variable; remove it from $ENV_FILE (only the keys of infra/test/env.test.example are read)" ;;
  esac
  if [[ ${value:0:1} == '"' && ${value: -1} == '"' ]]; then
    value="${value:1:${#value}-2}"
  elif [[ ${value:0:1} == "'" && ${value: -1} == "'" ]]; then
    value="${value:1:${#value}-2}"
  fi
  export "$key=$value"
done < "$ENV_FILE"

required=(DUOVITA_PROJECT DUOVITA_DOMAIN APP_PORT API_PORT DB_NAME DB_USER DB_PASSWORD
  API_IMAGE WORKER_IMAGE MIGRATIONS_IMAGE WEB_IMAGE MIGRATIONS_COMMAND WEB_CADDYFILE
  AUTH_ALLOW_SYNTHETIC_ADMIN_AUTH API_RATE_LIMIT_PERMIT_LIMIT API_RATE_LIMIT_WINDOW_SECONDS)
for var in "${required[@]}"; do
  [[ -n "${!var:-}" ]] || fail "$var is required in $ENV_FILE"
done

for var in API_IMAGE WORKER_IMAGE MIGRATIONS_IMAGE WEB_IMAGE; do
  ref="${!var}"
  # Each variable must name its own role's repository: API_IMAGE cannot point at the landing image.
  case "$var" in
    API_IMAGE) repo=duovita-api ;;
    WORKER_IMAGE) repo=duovita-worker ;;
    MIGRATIONS_IMAGE) repo=duovita-migrations ;;
    WEB_IMAGE) repo=duovita-landing ;;
  esac
  if [[ "$ref" == *latest* ]]; then
    fail "$var uses a floating tag: $ref (use an immutable tag or digest)"
  fi
  if [[ "$ref" != *@sha256:* && "$ref" != *:* ]]; then
    fail "$var has no tag or digest: $ref"
  fi
  [[ "$ref" == "$repo:"* || "$ref" == "$repo@sha256:"* ]] || fail "$var must reference the $repo image (got: $ref)"
done

[[ "$APP_PORT" =~ ^[0-9]+$ && "$API_PORT" =~ ^[0-9]+$ ]] || fail "APP_PORT and API_PORT must be numeric"
[[ "$APP_PORT" != "$API_PORT" ]] || fail "APP_PORT and API_PORT must differ"
[[ "$DB_NAME" =~ ^[a-z][a-z0-9_]{0,62}$ ]] || fail "DB_NAME must match ^[a-z][a-z0-9_]{0,62}$ (got: $DB_NAME)"
[[ "$DB_USER" =~ ^[a-z][a-z0-9_]{0,62}$ ]] || fail "DB_USER must match ^[a-z][a-z0-9_]{0,62}$ (got: $DB_USER)"
# The project name scopes everything Compose touches (containers, network, volumes, --remove-orphans).
[[ "$DUOVITA_PROJECT" =~ ^duovita-test(-[a-z0-9]+)?$ ]] || fail "DUOVITA_PROJECT must be duovita-test (optionally -<suffix>): got '$DUOVITA_PROJECT'"
[[ "$DUOVITA_DOMAIN" =~ ^[a-z0-9]([a-z0-9-]*[a-z0-9])?(\.[a-z0-9]([a-z0-9-]*[a-z0-9])?)+$ ]] || fail "DUOVITA_DOMAIN must be a lowercase host name such as test.duovita.ru (got: '$DUOVITA_DOMAIN')"
[[ "$LOAD_IMAGES" == yes || "$LOAD_IMAGES" == no ]] || fail "LOAD_IMAGES must be yes or no (got: $LOAD_IMAGES)"
[[ "$CHECK_PUBLIC" == yes || "$CHECK_PUBLIC" == no ]] || fail "CHECK_PUBLIC must be yes or no (got: $CHECK_PUBLIC)"

# Synthetic password-less participant login is off unless the owner decided otherwise for this test
# stand AND the operator passes SYNTHETIC_AUTH_APPROVED=yes. The value is reduced to exactly `true` or
# `false` (case and surrounding whitespace ignored, as .NET parses it). Admin login is separate and is
# validated as false below.
raw_synthetic="${AUTH_ALLOW_SYNTHETIC_AUTH:-false}"
synthetic="$(printf '%s' "$raw_synthetic" | tr -d '[:space:]' | tr '[:upper:]' '[:lower:]')"
[[ "$synthetic" == true || "$synthetic" == false ]] || fail "AUTH_ALLOW_SYNTHETIC_AUTH must be true or false (got: '$raw_synthetic')"
export AUTH_ALLOW_SYNTHETIC_AUTH="$synthetic"
if [[ "$synthetic" == true ]]; then
  [[ "$SYNTHETIC_AUTH_APPROVED" == yes ]] || fail "AUTH_ALLOW_SYNTHETIC_AUTH=true needs SYNTHETIC_AUTH_APPROVED=yes (recorded owner decision for the test stand)"
  [[ -n "${SYNTHETIC_AUTH_APPROVAL_REF:-}" ]] || fail "AUTH_ALLOW_SYNTHETIC_AUTH=true needs SYNTHETIC_AUTH_APPROVAL_REF in $ENV_FILE (who decided, when, where)"
fi

raw_admin="${AUTH_ALLOW_SYNTHETIC_ADMIN_AUTH:-false}"
synthetic_admin="$(printf '%s' "$raw_admin" | tr -d '[:space:]' | tr '[:upper:]' '[:lower:]')"
[[ "$synthetic_admin" == false ]] || fail "AUTH_ALLOW_SYNTHETIC_ADMIN_AUTH must remain false on the public TEST stand (got: '$raw_admin')"
export AUTH_ALLOW_SYNTHETIC_ADMIN_AUTH="$synthetic_admin"

rate_permit="${API_RATE_LIMIT_PERMIT_LIMIT}"
rate_window="${API_RATE_LIMIT_WINDOW_SECONDS}"
[[ "$rate_permit" =~ ^[1-9][0-9]*$ ]] || fail "API_RATE_LIMIT_PERMIT_LIMIT must be a positive integer (got: '$rate_permit')"
[[ "$rate_window" =~ ^[1-9][0-9]*$ ]] || fail "API_RATE_LIMIT_WINDOW_SECONDS must be a positive integer (got: '$rate_window')"
export API_RATE_LIMIT_PERMIT_LIMIT="$rate_permit" API_RATE_LIMIT_WINDOW_SECONDS="$rate_window"

compose() { docker compose --env-file "$ENV_FILE" -f "$COMPOSE_FILE" "$@"; }

# `git_state` sets `checkout` (`checkout` or `none`) and `checkout_root`. The repository is located from
# the Compose file's directory upwards - the configuration that is deployed - never from the CWD, so the
# script behaves the same wherever it is invoked from. A `.git` that exists but cannot be read (dubious
# ownership, a corrupt repository) is refused: silently skipping the committed-state and revision checks
# would deploy something nobody verified. No repository at all is a plain copy of the files: allowed with
# a warning.
git_state() {
  local dir parent
  checkout=none
  checkout_root=""
  dir="$(cd "$(dirname "$COMPOSE_FILE")" && pwd)"
  while true; do
    if [[ -e "$dir/.git" ]]; then
      git -C "$dir" rev-parse --is-inside-work-tree >/dev/null 2>&1 \
        || fail ".git exists in $dir but Git cannot read it: $(git -C "$dir" rev-parse --is-inside-work-tree 2>&1 | head -1) (fix the checkout, e.g. add it to Git's safe.directory, or deploy from a plain copy without .git)"
      checkout=checkout
      checkout_root="$dir"
      return
    fi
    parent="$(dirname "$dir")"
    [[ "$parent" == "$dir" ]] && return
    dir="$parent"
  done
}

# `on_failure [message]`: show what Compose sees, then stop. Defined before its first use (bash runs
# definitions in order; a helper used before it is defined is "command not found" with exit 127).
on_failure() {
  compose ps || true
  compose logs --no-color --tail 200 || true
  fail "${1:-health check did not pass}"
}

git_state
case "$checkout" in
    checkout)
      # The deployed configuration must be the committed one: a locally modified or untracked file under
      # infra/test or scripts/ops would deploy something the accepted revision does not contain.
      dirty="$(git -C "$checkout_root" status --porcelain -- ':(top)infra/test' ':(top)scripts/ops')" \
        || fail "cannot read the Git status of $checkout_root"
      [[ -z "$dirty" ]] || fail $'modified or untracked files under infra/test or scripts/ops; deploy a clean checkout of the accepted revision:\n'"$dirty"
      ;;
    none)
      echo "WARNING: not a Git checkout; the clean-checkout and lock-revision checks are skipped" >&2
      ;;
esac

  # Compose resolves a relative bind-mount source against the Compose file's directory (infra/test/), not
  # the checkout root. Fail here with a clear message instead of mounting an empty directory as the Caddyfile.
  web_caddyfile="$WEB_CADDYFILE"
  [[ "$web_caddyfile" == /* ]] || web_caddyfile="$(dirname "$COMPOSE_FILE")/$web_caddyfile"
  [[ -f "$web_caddyfile" ]] || fail "WEB_CADDYFILE not found: $WEB_CADDYFILE (resolved to $web_caddyfile; relative paths are relative to the Compose file directory)"

  echo "==> Validating Compose"
  compose config -q
  # Structural guards on the effective configuration: application services only, loopback ports only,
  # no host networking or privileged containers, the approved host and the validated login posture.
  compose config --format json | python3 -c '
import json, sys
cfg = json.load(sys.stdin)
domain, synthetic, synthetic_admin, rate_permit, rate_window, project = sys.argv[1:]
services = cfg.get("services") or {}
expected = {"migrate", "api", "worker", "web"}
errors = []
if set(services) != expected: errors.append("services %s, expected exactly %s" % (sorted(services), sorted(expected)))
if cfg.get("name") != project: errors.append("compose project name %r, expected %s" % (cfg.get("name"), project))
for name, service in services.items():
    if service.get("network_mode") == "host": errors.append("%s: network_mode host" % name)
    if service.get("privileged"): errors.append("%s: privileged container" % name)
    for port in service.get("ports") or []:
        if port.get("host_ip") != "127.0.0.1":
            errors.append("%s: port published on %r, expected 127.0.0.1" % (name, port.get("host_ip")))
env = (services.get("api") or {}).get("environment") or {}
if env.get("AllowedHosts") != domain: errors.append("api AllowedHosts=%r, expected %s" % (env.get("AllowedHosts"), domain))
if str(env.get("Auth__AllowSyntheticAuth", "")).strip().lower() != synthetic: errors.append("api Auth__AllowSyntheticAuth differs from the validated value")
if str(env.get("Auth__AllowSyntheticAdminAuth", "")).strip().lower() != synthetic_admin: errors.append("api Auth__AllowSyntheticAdminAuth differs from the disabled public-stand value")
if str(env.get("ApiRateLimit__PermitLimit", "")) != rate_permit: errors.append("api ApiRateLimit__PermitLimit differs from the validated value")
if str(env.get("ApiRateLimit__WindowSeconds", "")) != rate_window: errors.append("api ApiRateLimit__WindowSeconds differs from the validated value")
for error in errors: print("ERROR: " + error, file=sys.stderr)
sys.exit(1 if errors else 0)
' "$DUOVITA_DOMAIN" "$synthetic" "$synthetic_admin" "$rate_permit" "$rate_window" "$DUOVITA_PROJECT" || fail "effective Compose configuration is not an application-only loopback stand"
  echo "    effective Auth__AllowSyntheticAuth=${synthetic} Auth__AllowSyntheticAdminAuth=${synthetic_admin} ApiRateLimit=${rate_permit}/${rate_window}s AllowedHosts=${DUOVITA_DOMAIN} services=migrate,api,worker,web"

  if [[ "$CHECK_ONLY" == no && "$LOAD_IMAGES" == yes ]]; then
    [[ -f "$IMAGES_DIR/images.lock.json" && -f "$IMAGES_DIR/SHA256SUMS" ]] || fail "CI export incomplete in $IMAGES_DIR (images.lock.json and SHA256SUMS required)"
    echo "==> Verifying and loading the CI image export in $IMAGES_DIR"
    ( cd "$IMAGES_DIR" && sha256sum --quiet -c SHA256SUMS ) || fail "image tarballs do not match SHA256SUMS"
    for tarball in "$IMAGES_DIR"/duovita-*.tar.gz; do
      [[ -f "$tarball" ]] || continue
      echo "    docker load < $(basename "$tarball")"
      gunzip -c "$tarball" | docker load >/dev/null
    done
    # Retag every loaded image to its source revision. The tag is a convention; the content is
    # proven against images.lock.json below, right before the containers start.
    retag_plan="$(python3 -c '
import json, sys
lock = json.load(open(sys.argv[1], encoding="utf-8"))
revision = lock.get("sourceRevision", "")
if len(revision) != 40 or any(c not in "0123456789abcdef" for c in revision):
    sys.exit("images.lock.json has no full source revision")
for image in lock.get("images", []):
    if image.get("tarball") and image.get("tag"):
        print("%s\t%s:%s" % (image["tag"], image["tag"].rsplit(":", 1)[0], revision[:12]))
' "$IMAGES_DIR/images.lock.json")" || fail "cannot read $IMAGES_DIR/images.lock.json"
    while IFS=$'\t' read -r exported revision_tag; do
      [[ -n "$exported" ]] || continue
      docker tag "$exported" "$revision_tag"
      echo "    tagged $exported -> $revision_tag"
    done <<< "$retag_plan"
  fi

  [[ -f "$IMAGES_DIR/images.lock.json" ]] || fail "images.lock.json not found in $IMAGES_DIR"
  # Every deploy and --check pins the running images to one complete source revision. A check against
  # plain copied files still validates the lock and image IDs; a checkout additionally requires HEAD.
  if ! lock_revision="$(python3 -c 'import json, sys; print(json.load(open(sys.argv[1], encoding="utf-8")).get("sourceRevision", ""))' "$IMAGES_DIR/images.lock.json" 2>/dev/null)"; then
    fail "cannot read $IMAGES_DIR/images.lock.json (not valid JSON)"
  fi
  [[ "$lock_revision" =~ ^[0-9a-f]{40}$ ]] || fail "images.lock.json has no full source revision"
  if [[ "$checkout" == checkout ]]; then
    [[ "$lock_revision" == "$(git -C "$checkout_root" rev-parse HEAD)" ]] || fail "images.lock.json was exported from $lock_revision but this checkout is at $(git -C "$checkout_root" rev-parse HEAD)"
  fi
  echo "    exact source revision: $lock_revision"
  [[ -f "$LOCK_CHECK" ]] || fail "lock check tool not found: $LOCK_CHECK"
  echo "==> Verifying the local image IDs against $IMAGES_DIR/images.lock.json"
  python3 "$LOCK_CHECK" "$IMAGES_DIR/images.lock.json" \
    "API_IMAGE=$API_IMAGE" "WORKER_IMAGE=$WORKER_IMAGE" "MIGRATIONS_IMAGE=$MIGRATIONS_IMAGE" "WEB_IMAGE=$WEB_IMAGE" \
    || fail "the images on this host are not the ones the CI exported"

if [[ "$CHECK_ONLY" == no ]]; then
  echo "==> Running migrations and starting services (health-gated)"
  compose up -d --wait --wait-timeout 240 --remove-orphans || on_failure "compose up did not bring the stand up"
  for service in api worker web; do
    id="$(compose ps -q "$service")"
    [[ -n "$id" ]] || on_failure "$service is not running"
    for _ in $(seq 1 60); do
      status="$(docker inspect --format '{{.State.Health.Status}}' "$id" 2>/dev/null || echo unknown)"
      if [[ "$status" == healthy ]]; then
        echo "    $service health: healthy"
        break
      fi
      sleep 5
    done
    [[ "$status" == healthy ]] || on_failure "$service did not become healthy (status=$status)"
  done
fi

# `health_check <label> <url> [curl args...]`: the body must contain the client root element for /app/.
health_check() {
  local label="$1" url="$2" body
  shift 2
  for _ in $(seq 1 30); do
    if body="$(curl -fsS --max-time 15 "$@" "$url" 2>/dev/null)"; then
      if [[ "$url" != */app/* || "$body" == *'id="root"'* ]]; then
        echo "    $label: OK ($url)"
        return 0
      fi
      fail "$label: $url answered without the client root element"
    fi
    sleep 5
  done
  fail "$label: $url did not answer in time"
}

# Public safety gates use the same strict TLS arguments as every public check. The participant session
# separates the fixed-window partition from the anonymous admin/login probes; when participant login is
# disabled, the rate probe uses one deterministic forwarded client partition instead.
public_safety_check() {
  local public_api="$1" body headers code rejected=no retry_after cookie login_code attempt
  shift
  body="$(mktemp)"
  headers="$(mktemp)"
  cookie="$(mktemp)"
  trap "rm -f '$body' '$headers' '$cookie'" EXIT

  code="$(curl -sS -o "$body" -w '%{http_code}' --max-time 15 "$@" \
    -H 'Content-Type: application/json' --data '{"userName":"admin"}' \
    "$public_api/api/auth/login")" || fail "public admin login probe did not complete"
  [[ "$code" == 403 ]] || fail "public admin login must return 403 (got HTTP $code)"
  echo "    public synthetic admin login: HTTP $code"

  if [[ "$synthetic" == true ]]; then
    login_code="$(curl -sS -o "$body" -w '%{http_code}' --max-time 15 "$@" \
      -c "$cookie" -H 'Content-Type: application/json' --data '{"userName":"alice"}' \
      "$public_api/api/auth/login")" || fail "participant login for the rate-limit probe did not complete"
    [[ "$login_code" == 204 ]] || fail "participant login for the rate-limit probe must return 204 (got HTTP $login_code)"
  else
    : > "$cookie"
  fi

  for ((attempt = 0; attempt <= rate_permit + 1; attempt++)); do
    if [[ "$synthetic" == true ]]; then
      code="$(curl -sS -o "$body" -D "$headers" -w '%{http_code}' --max-time 15 "$@" \
        -b "$cookie" "$public_api/api/catalog")" || fail "rate-limit probe did not complete"
    else
      code="$(curl -sS -o "$body" -D "$headers" -w '%{http_code}' --max-time 15 "$@" \
        -H 'X-Forwarded-For: 198.51.100.46' "$public_api/api/catalog")" || fail "rate-limit probe did not complete"
    fi
    if [[ "$code" == 429 ]]; then
      rejected=yes
      break
    fi
    [[ "$code" == 200 ]] || fail "rate-limit probe expected 200 before rejection (got HTTP $code)"
  done
  [[ "$rejected" == yes ]] || fail "low-volume rate limit did not return 429 within $((rate_permit + 2)) requests"
  retry_after="$(grep -i '^Retry-After:' "$headers" | tail -1 | tr -d '\r' | cut -d ' ' -f2- || true)"
  [[ "$retry_after" =~ ^[1-9][0-9]*$ ]] || fail "429 response did not include a valid Retry-After header"
  echo "    public API rate limit: HTTP 429 (Retry-After=${retry_after}s)"

  sleep "$((retry_after + 1))"
  if [[ "$synthetic" == true ]]; then
    code="$(curl -sS -o "$body" -w '%{http_code}' --max-time 15 "$@" -b "$cookie" \
      "$public_api/api/catalog")" || fail "post-window recovery probe did not complete"
  else
    code="$(curl -sS -o "$body" -w '%{http_code}' --max-time 15 "$@" \
      -H 'X-Forwarded-For: 198.51.100.46' "$public_api/api/catalog")" || fail "post-window recovery probe did not complete"
  fi
  [[ "$code" == 200 ]] || fail "API rate limit did not recover after its window (got HTTP $code)"
  echo "    public API rate-limit recovery: HTTP $code"
}

echo "==> Checking the stand on the loopback ports"
api="http://127.0.0.1:$API_PORT"
web="http://127.0.0.1:$APP_PORT"
# The API accepts only the stand's Host header (AllowedHosts): curl's default `Host: 127.0.0.1:<port>`
# is answered with 400, so the domain is sent explicitly for the loopback API check.
health_check "API readiness" "$api/api/health/ready" -H "Host: $DUOVITA_DOMAIN" || on_failure
health_check "landing" "$web/" || on_failure
health_check "web client" "$web/app/" || on_failure
health_check "web client deep link" "$web/app/some/route" || on_failure
code="$(curl -s -o /dev/null -w '%{http_code}' --max-time 15 "$web/openapi/v1/generated.json" || true)"
if [[ "$code" != 404 ]]; then
  echo "ERROR: OpenAPI must not be exposed through the web front (got HTTP $code)" >&2
  on_failure
fi
echo "    OpenAPI stays internal: HTTP $code"

if [[ "$CHECK_PUBLIC" == yes ]]; then
  echo "==> Checking https://$DUOVITA_DOMAIN through the shared host Caddy (strict TLS)"
  resolve=(--resolve "$DUOVITA_DOMAIN:443:127.0.0.1")
  health_check "API readiness" "https://$DUOVITA_DOMAIN/api/health/ready" "${resolve[@]}" || on_failure
  health_check "landing" "https://$DUOVITA_DOMAIN/" "${resolve[@]}" || on_failure
  health_check "web client" "https://$DUOVITA_DOMAIN/app/" "${resolve[@]}" || on_failure
  code="$(curl -s -o /dev/null -w '%{http_code}' --max-time 15 "${resolve[@]}" "https://$DUOVITA_DOMAIN/openapi/v1/generated.json" || true)"
  if [[ "$code" != 404 ]]; then
    echo "ERROR: OpenAPI must not be exposed through the public web front (got HTTP $code)" >&2
    on_failure
  fi
  echo "    OpenAPI stays internal through the host Caddy: HTTP $code"
  public_safety_check "https://$DUOVITA_DOMAIN" "${resolve[@]}"
fi

if [[ "$CHECK_ONLY" == no ]]; then
  compose ps
fi
echo "TEST STAND PASS: revision=$lock_revision, strict TLS, public admin denied, rate limit 429/recovered, /app/ healthy"