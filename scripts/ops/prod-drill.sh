#!/usr/bin/env bash
# Production-profile drill on a DISPOSABLE host (local Docker Desktop now; a GitHub ubuntu-latest
# runner in CI). Deploys the production candidate with the documented procedure (scripts/ops/deploy.sh,
# compose.prod.yaml, immutable images already present on the host) under the drill Compose project
# `duovita-drill` and produces evidence for the acceptance chain "deploy to disposable VM -> verify
# HTTPS, health, backup restore and resource usage" (FR-005 / FR-006, tasks T008/T009).
#
# What it proves
#   - deploy.sh (APPROVAL=yes for the DISPOSABLE drill only) brings up compose.prod.yaml health-gated;
#     every service is healthy (migrate: exited 0) and api/worker/caddy/db run with the declared
#     memory/cpu limits and non-root uids, no restarts, no OOM kills.
#   - Strict HTTPS through Caddy: /health, /api/health, /api/health/ready, /api/health/live return 200
#     with the drill root CA, HTTP redirects to HTTPS, anonymous GET /api/worlds returns 401, and the
#     same request without the CA fails verification.
#   - backup.sh encrypts a logical dump of the deployed stack; the artifact checksum verifies, the
#     artifact decrypts (openssl) and restores into a disposable PostgreSQL with identical row counts
#     for every public table.
#   - Resource usage under the k6 full smoke profile (tests/load/k6/smoke.js): docker stats sampled
#     every 5 s, per-container CPU/memory peaks, sum of memory peaks vs the 6 GB target and the Compose
#     limits, k6 iterations / http_req_failed / p95.
#   - Complete teardown: no duovita-drill containers, volumes or networks remain; the dev stack is
#     untouched.
#
# What it does NOT prove: public ACME issuance (the ONLY change to infra/Caddyfile.prod is `tls
# internal` inserted at run time), real VM provisioning, the offsite pgBackRest restore, Ansible or
# OpenTofu execution, capacity of the real 4 vCPU/6 GB VPS when the Docker host is larger.
#
# Exposure: the drill publishes 80/443/443udp on 127.0.0.1 ONLY (drill Compose override) because it
# enables the synthetic password-less admin login (AUTH_ALLOW_SYNTHETIC_AUTH=true) inside the drill
# project. The CI runner is isolated anyway, but a local run would otherwise expose the drill API to
# the LAN for the ~2 minutes of the drill. k6 therefore reaches Caddy inside the drill's Compose
# `frontend` network, not through the host ports. Teardown (always) removes every container, volume,
# network and temp dir of the drill.
#
# Thresholds (drill FAILS when violated): any container restarted / OOM-killed / not running at the
# end, any health/status/uid/limit mismatch, http_req_failed > 1%, http_req_duration p(95) > 500 ms,
# k6 exit code != 0 (k6 also enforces the smoke.js thresholds), any row-count mismatch.
#
# Usage (repo root):  bash scripts/ops/prod-drill.sh
# Prerequisites: bash, docker (+ compose v2 with !override support, >= 2.24), curl, openssl, awk, diff; jq or
# python3/python or node for JSON (json_get; a self-test at start fails closed before deploying); images
# duovita-{api,worker,migrations,caddy}:ci built by scripts/ops/ci-docker-build.sh
# (override with API_IMAGE/WORKER_IMAGE/MIGRATIONS_IMAGE/CADDY_IMAGE) and POSTGRES_IMAGE present.
# Synthetic values only. Nothing in this script is a production approval.
# Artifacts: test-results/prod-drill/ (gitignored). Exit: 0 PASS, 1 FAIL, 2 environment/setup error.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
cd "$ROOT"

PROJECT="duovita-drill"
DOMAIN="drill.duovita.local"
PG_IMAGE="${POSTGRES_IMAGE:-postgres:17.12-alpine@sha256:84962f84a57fd2e6333de040999ad81cb6497e10bbf428579955fec06c5db325}"
PG_PASSWORD="drill-only-synthetic-not-a-secret"
BACKUP_PASSPHRASE="drill-only-synthetic-backup-passphrase"
API_IMAGE="${API_IMAGE:-duovita-api:ci}"
WORKER_IMAGE="${WORKER_IMAGE:-duovita-worker:ci}"
MIGRATIONS_IMAGE="${MIGRATIONS_IMAGE:-duovita-migrations:ci}"
CADDY_IMAGE="${CADDY_IMAGE:-duovita-caddy:ci}"
K6_IMAGE="${K6_IMAGE:-grafana/k6:1.0.0@sha256:f21270290d702cbf0a7d6ba5d7ed100b63bcb233b558b885ed787547b3488279}"   # pinned tag + digest (local RepoDigest of grafana/k6:1.0.0)
TARGET_MEM_MIB=6144          # 6 GB VPS target
HTTP_FAIL_RATE_MAX=0.01      # http_req_failed > 1% fails the drill
P95_MAX_MS=500               # http_req_duration p(95) > 500 ms fails the drill
SAMPLE_SECONDS=5             # docker stats period (plus the 1-2 s docker stats itself takes)

OUT="$ROOT/test-results/prod-drill"
OUT_HOST=""
RESTORE_C="$PROJECT-restore"
RESTORE_NET="$PROJECT-restore-net"
K6_C="$PROJECT-k6"
K6_ID=""
STATS_IDS=()
DRILL_TMP=""
ENV_FILE=""
OVERRIDE=""
CA_HOST=""
IS_WIN=0
CURL_EXTRA=""
CODE=""
HTTPVER=""
FAILS=()
START_TS="$(date -u +%FT%TZ)"
SECONDS=0
DEV_HEALTH_BEFORE="absent"
copier_pid=""                 # background sudo copier of the Caddy root CA (Linux runner only)
JSON_PARSER="unknown"
MIN_SAMPLES=10                # fewer docker stats samples than this = FAIL (sparse sampling must not under-report)

log() { echo "$(date -u +%H:%M:%SZ) $*"; }
pass() { log "PASS $*"; }
record_fail() { log "FAIL $*"; FAILS+=("$*"); }
fail_now() { log "ERROR $*"; exit 2; }

case "$(uname -s)" in
  MINGW*|MSYS*|CYGWIN*)
    IS_WIN=1
    # Git Bash rewrites POSIX-looking arguments of native Windows tools (docker.exe, curl.exe):
    # container paths such as /etc/caddy/Caddyfile must reach Docker unchanged. Host paths are
    # converted explicitly with host_path().
    export MSYS_NO_PATHCONV=1 MSYS2_ARG_CONV_EXCL='*' ;;
esac

host_path() { if [[ "$IS_WIN" == 1 ]]; then cygpath -m "$1"; else echo "$1"; fi; }

json_get() { # json_get <file> <dotted.path>; numeric segments index arrays (a.0.b); empty when absent
  local file path="$2" expr="" seg py v
  file="$(host_path "$1")"   # the parser (jq/python/node) is a native program on Windows
  [[ -f "$file" ]] || return 1
  if command -v jq >/dev/null 2>&1; then
    # jq program: identifier segments as .name, numeric segments as [n], anything else (p(95)) as ["key"].
    local IFS='.'
    read -ra segs <<<"$path"
    expr=""
    for seg in "${segs[@]}"; do
      if [[ "$seg" =~ ^[0-9]+$ ]]; then expr+="[$seg]"
      elif [[ "$seg" =~ ^[A-Za-z_][A-Za-z0-9_]*$ ]]; then expr+=".$seg"
      else [[ "$seg" != *'"'* && "$seg" != *'\'* ]] || return 1; expr+="[\"$seg\"]"; fi
    done
    v="$(jq -r "$expr" "$file" 2>/dev/null || true)"
    [[ "$v" == "null" ]] && v=""
    echo "$v"
  elif py="$(command -v python3 || command -v python || true)"; [[ -n "$py" ]]; then
    "$py" - "$file" "$path" <<'PY'
import json, sys
try:
    data = json.load(open(sys.argv[1]))
    for seg in sys.argv[2].split('.'):
        data = data[int(seg)] if isinstance(data, list) else data[seg]
except Exception:
    sys.exit(1)
if isinstance(data, float):
    print(round(data, 6))
else:
    print(data)
PY
  elif command -v node >/dev/null 2>&1; then
    node - "$file" "$path" <<'JS'
const fs = require("fs");
let d = JSON.parse(fs.readFileSync(process.argv[2], "utf8"));
for (const s of process.argv[3].split(".")) d = Array.isArray(d) ? d[Number(s)] : d[s];
if (typeof d === "number") console.log(Math.round(d * 1e6) / 1e6); else if (d !== undefined) console.log(d);
JS
  else
    echo "json_get needs jq, python3/python or node" >&2
    return 1
  fi
}

to_mib() { # "1792M" | "1.75GiB" | "512MiB" | "1024" (bytes) -> MiB (integer)
  local n u
  n="${1%%[A-Za-z]*}"
  u="${1#"$n"}"
  case "$u" in
    K|KiB|kB) awk -v n="$n" 'BEGIN{print int(n / 1024)}' ;;
    M|MiB|MB) awk -v n="$n" 'BEGIN{print int(n)}' ;;
    G|GiB|GB) awk -v n="$n" 'BEGIN{print int(n * 1024)}' ;;
    T|TiB) awk -v n="$n" 'BEGIN{print int(n * 1048576)}' ;;
    "") awk -v n="$n" 'BEGIN{print int(n / 1048576)}' ;;
    *) echo "unknown size unit in: $1" >&2; return 1 ;;
  esac
}

http_get() { # http_get <label> <url> [--no-ca] [extra curl args...] -> sets CODE and HTTPVER
  local label="$1" url="$2" res; shift 2
  local args=()
  if [[ "${1:-}" == "--no-ca" ]]; then shift; else args+=(--cacert "$CA_HOST"); fi
  # shellcheck disable=SC2206  # CURL_EXTRA is a short operator-side list ("--ssl-no-revoke")
  [[ -n "$CURL_EXTRA" ]] && args+=($CURL_EXTRA)
  local port=443; [[ "$url" == http://* ]] && port=80 || port=443
  res="$(curl -sS -o "$OUT_HOST/bodies/$label.body" -D "$OUT_HOST/bodies/$label.headers" -w '%{http_code} %{http_version}' "${args[@]}" --resolve "$DOMAIN:$port:127.0.0.1" "$@" "$url" 2>"$OUT/bodies/$label.curl-err" || true)"
  CODE="${res%% *}"; HTTPVER="${res#* }"
  if [[ -s "$OUT/bodies/$label.curl-err" ]]; then sed 's/^/    curl: /' "$OUT/bodies/$label.curl-err" >&2; fi
  echo "    $label: code=$CODE http_version=$HTTPVER url=$url" | tee -a "$OUT/https-checks.txt"
}

expect_code() { # expect_code <label> <expected>
  if [[ "$CODE" == "$2" ]]; then pass "$1 -> HTTP $2 (HTTP/$HTTPVER)"; else record_fail "$1 -> HTTP $CODE, expected $2"; fi
}

sample_stats() {
  # Never sample "all containers": without explicit ids docker stats would list duovita-dev too.
  [[ ${#STATS_IDS[@]} -gt 0 ]] || { log "WARN sample_stats: no drill container ids known; sample skipped"; return 0; }
  local ts; ts="$(date -u +%FT%TZ)"
  docker stats --no-stream --format '{{.Name}},{{.CPUPerc}},{{.MemUsage}},{{.MemPerc}},{{.PIDs}}' "${STATS_IDS[@]}" 2>/dev/null \
    | awk -v ts="$ts" '{print ts "," $0}' >> "$OUT/docker-stats.csv" || true
}

compose_drill() { docker compose -p "$PROJECT" --env-file "$ENV_FILE" -f compose.prod.yaml -f "$OVERRIDE" "$@"; }

cleanup() {
  local rc=$? leftovers code f
  trap - EXIT
  # The summary below must always print: no command in the teardown may abort the trap.
  set +e
  log "==> Teardown (always)"
  [[ -n "${copier_pid:-}" ]] && { kill "$copier_pid" 2>/dev/null; wait "$copier_pid" 2>/dev/null; }
  [[ -n "$K6_ID" ]] && { docker rm -f "$K6_ID" >/dev/null 2>&1; }
  docker rm -f "$K6_C" "$RESTORE_C" >/dev/null 2>&1
  docker network rm "$RESTORE_NET" >/dev/null 2>&1
  # Hard guard: only the drill project is ever taken down (never duovita-dev / duovita).
  if [[ "$PROJECT" == "duovita-drill" && -n "$ENV_FILE" && -f "$ENV_FILE" ]]; then
    docker compose -p "$PROJECT" --env-file "$ENV_FILE" -f compose.prod.yaml -f "$OVERRIDE" down -v --remove-orphans >/dev/null 2>&1
  fi
  chmod 0755 "$OUT/k6" 2>/dev/null   # was 0777 on Windows for the k6 container; never leave it world-writable
  if [[ -n "$DRILL_TMP" && -d "$DRILL_TMP" ]]; then
    # On Linux the Caddy dirs contain uid-10001 files the runner user cannot delete: fall back to sudo.
    rm -rf "$DRILL_TMP" 2>/dev/null || sudo -n rm -rf "$DRILL_TMP" 2>/dev/null
    if [[ -d "$DRILL_TMP" ]]; then record_fail "teardown: could not remove temp dir $DRILL_TMP"; else pass "teardown: temp dir removed"; fi
  fi
  leftovers="$(docker ps -a --filter "name=$PROJECT" -q)"
  if [[ -z "$leftovers" ]]; then pass "teardown: no '$PROJECT' containers remain (docker ps -a)"; else record_fail "teardown: containers remain: $leftovers"; fi
  leftovers="$(docker volume ls -q --filter "label=com.docker.compose.project=$PROJECT")"
  if [[ -z "$leftovers" ]]; then pass "teardown: no '$PROJECT' volumes remain"; else record_fail "teardown: volumes remain: $leftovers"; fi
  leftovers="$(docker network ls -q --filter "label=com.docker.compose.project=$PROJECT")"
  if [[ -z "$leftovers" ]]; then pass "teardown: no '$PROJECT' networks remain"; else record_fail "teardown: networks remain: $leftovers"; fi
  if [[ "$DEV_HEALTH_BEFORE" != "absent" ]]; then
    code="$(curl -sS -o "$OUT_HOST/dev-health-after.body" -w '%{http_code}' http://127.0.0.1:8080/health 2>/dev/null || true)"
    if [[ "$code" == "200" ]]; then pass "teardown: dev stack duovita-dev still healthy (http://127.0.0.1:8080/health -> 200)"
    else record_fail "teardown: dev stack duovita-dev health returned '$code' (expected 200; before the drill: $DEV_HEALTH_BEFORE)"; fi
  else
    log "INFO teardown: dev stack duovita-dev is not running on this host; nothing to verify"
  fi
  if [[ ${#FAILS[@]} -gt 0 ]]; then
    log "PROD DRILL FAIL (${#FAILS[@]} failed check(s)) after ${SECONDS}s:"
    for f in "${FAILS[@]}"; do echo "  - $f"; done
    exit 1
  fi
  if [[ "$rc" -ne 0 ]]; then log "PROD DRILL FAIL (aborted, exit $rc) after ${SECONDS}s"; exit "$rc"; fi
  log "PROD DRILL PASS after ${SECONDS}s (started $START_TS; artifacts: test-results/prod-drill/)"
  exit 0
}
trap cleanup EXIT

# ----------------------------------------------------------------------------- preflight
log "==> Production-profile drill $START_TS (project=$PROJECT domain=$DOMAIN)"
for tool in docker curl openssl awk diff; do
  command -v "$tool" >/dev/null 2>&1 || fail_now "missing tool: $tool"
done
docker info >/dev/null 2>&1 || fail_now "docker daemon is not reachable"
docker compose version >/dev/null 2>&1 || fail_now "docker compose v2 is not available"
for f in compose.prod.yaml infra/Caddyfile.prod scripts/ops/deploy.sh scripts/ops/backup.sh tests/load/k6/smoke.js; do
  [[ -f "$f" ]] || fail_now "missing file: $f"
done
# (JSON parser availability is proven by the json_get self-test once the evidence dir exists.)
if grep -qi schannel < <(curl --version 2>/dev/null); then
  # Windows Git Bash curl (Schannel) cannot check the revocation of Caddy's internal leaf (it has no
  # CRL/OCSP endpoint) and aborts the handshake. Only the revocation lookup is skipped; the chain and
  # the host name stay strictly verified against --cacert (see the negative TLS check below).
  CURL_EXTRA="--ssl-no-revoke"
  log "INFO curl uses Schannel: adding --ssl-no-revoke (chain + hostname verification stay strict)"
fi
for ref in "$API_IMAGE" "$WORKER_IMAGE" "$MIGRATIONS_IMAGE" "$CADDY_IMAGE"; do
  docker image inspect "$ref" >/dev/null 2>&1 || fail_now "image not present on this host: $ref (run: bash scripts/ops/ci-docker-build.sh)"
done
for ref in "$PG_IMAGE" "$K6_IMAGE"; do
  if ! docker image inspect "$ref" >/dev/null 2>&1; then log "==> Pulling $ref"; docker pull "$ref" >/dev/null; fi
done

# ----------------------------------------------------------------------------- work dirs, evidence dir, host facts
DRILL_TMP="$(mktemp -d)"
DRILL_TMP_HOST="$(host_path "$DRILL_TMP")"
OUT_HOST="$(host_path "$OUT")"
case "$DRILL_TMP_HOST" in *" "*) fail_now "temp dir path contains whitespace ($DRILL_TMP_HOST); set TMPDIR to a space-free directory";; esac
rm -rf "$OUT"
mkdir -p "$OUT/backup" "$OUT/bodies" "$OUT/k6" "$DRILL_TMP/caddy-data" "$DRILL_TMP/caddy-config"
# k6 (image uid 12345) writes the summary export into $OUT/k6: on Windows the Docker Desktop bind
# mount needs the world-writable directory; on Linux the container runs as the invoking user instead.
if [[ "$IS_WIN" == 1 ]]; then chmod 0777 "$OUT/k6"; fi
cp "$0" "$OUT/prod-drill.sh" 2>/dev/null || true
# JSON parser self-test, fail closed BEFORE deploying (jq -> python3/python -> node; see json_get).
printf '{"a":[{"b":1}]}' > "$OUT/json-selftest.json"
if [[ "$(json_get "$OUT/json-selftest.json" a.0.b)" == "1" ]]; then
  if command -v jq >/dev/null 2>&1; then JSON_PARSER="jq ($(jq --version 2>/dev/null))"
  elif py="$(command -v python3 || command -v python || true)"; [[ -n "$py" ]]; then JSON_PARSER="$("$py" --version 2>&1 | head -n1)"
  else JSON_PARSER="node $(node --version 2>/dev/null)"; fi
  pass "preflight: json_get self-test passed (a.0.b -> 1) with $JSON_PARSER"
else
  fail_now "json_get self-test failed (a.0.b of {\"a\":[{\"b\":1}]} must print 1): no working jq/python/node on PATH"
fi
{
  echo "host_os=$(uname -s)"
  echo "docker_ncpu=$(docker info --format '{{.NCPU}}')"
  echo "docker_mem_total_bytes=$(docker info --format '{{.MemTotal}}')"
  if [[ "$IS_WIN" == 0 ]]; then
    echo "nproc=$(nproc 2>/dev/null || echo unknown)"
    echo "mem_total_kb=$(awk '/MemTotal/ {print $2}' /proc/meminfo 2>/dev/null || echo unknown)"
  else
    echo "note=Docker Desktop on Windows: resources are those of the Docker VM (docker info), not the Windows host"
  fi
  echo "target=4 vCPU / 6144 MiB (one small VPS); compose limits: cpu 3.25 / memory 4352M"
} | tee "$OUT/host.txt"
HOST_CPU="$(sed -n 's/^docker_ncpu=//p' "$OUT/host.txt")"
HOST_MEM_MIB="$(awk -v b="$(sed -n 's/^docker_mem_total_bytes=//p' "$OUT/host.txt")" 'BEGIN{print int(b / 1048576)}')"
if [[ "$HOST_CPU" != "4" || "$HOST_MEM_MIB" -gt 6144 ]]; then
  log "NOTE the Docker host reports ${HOST_CPU} vCPU / ${HOST_MEM_MIB} MiB, not the 4 vCPU / 6 GB target: limits are enforced per container; absolute VPS capacity is NOT measured here"
fi
if [[ -n "$(docker ps --filter 'name=duovita-dev' -q)" ]]; then
  DEV_HEALTH_BEFORE="$(curl -sS -o "$OUT_HOST/dev-health-before.body" -w '%{http_code}' http://127.0.0.1:8080/health 2>/dev/null || true)"
  log "INFO dev stack duovita-dev is running: http://127.0.0.1:8080/health -> $DEV_HEALTH_BEFORE (must still be 200 after the drill)"
fi

# ----------------------------------------------------------------------------- derive the drill Caddyfile
# The ONLY change: `tls internal` becomes the first directive inside the site block (Caddy's local CA
# instead of public ACME, which cannot be issued on a disposable host). Anything else fails loudly.
CADDYFILE_SRC="$ROOT/infra/Caddyfile.prod"
CADDYFILE_DRILL="$DRILL_TMP/Caddyfile.drill"
awk -v site='{$DUOVITA_DOMAIN} {' -v repl='  tls internal' '
  $0 == site && !done { print; print repl; done = 1; next }
  { print }
  END { exit done == 1 ? 0 : 3 }
' "$CADDYFILE_SRC" > "$CADDYFILE_DRILL" || fail_now "could not insert 'tls internal' after the site block opener in infra/Caddyfile.prod"
added="$(diff "$CADDYFILE_SRC" "$CADDYFILE_DRILL" | grep -c '^>' || true)"
removed="$(diff "$CADDYFILE_SRC" "$CADDYFILE_DRILL" | grep -c '^<' || true)"
[[ "$added" == 1 && "$removed" == 0 ]] || fail_now "unexpected Caddyfile derivation (added=$added removed=$removed)"
cp "$CADDYFILE_DRILL" "$OUT/Caddyfile.drill"
diff "$CADDYFILE_SRC" "$CADDYFILE_DRILL" > "$OUT/Caddyfile.diff" || true
pass "caddyfile: derived from infra/Caddyfile.prod with exactly one added line (Caddyfile.diff):"
sed 's/^/    /' "$OUT/Caddyfile.diff"
docker run --rm -e DUOVITA_DOMAIN="$DOMAIN" -v "$DRILL_TMP_HOST/Caddyfile.drill:/etc/caddy/Caddyfile:ro" "$CADDY_IMAGE" \
  caddy validate --config /etc/caddy/Caddyfile --adapter caddyfile > "$OUT/caddy-validate.log" 2>&1 || { cat "$OUT/caddy-validate.log"; fail_now "caddy validate rejected the derived Caddyfile"; }
pass "caddyfile: caddy validate accepted the derived Caddyfile"

if [[ "$IS_WIN" == 0 ]]; then
  # deploy.sh requires the Caddy state directories to be owned by uid 10001 on Linux (Docker Desktop
  # bind mounts of Windows/macOS paths are writable for uid 10001 without it). Mode 0751 lets the
  # unprivileged runner user traverse the directory; the root CA is still copied out with sudo below
  # because Caddy may write it 0600.
  if [[ "$(id -u)" == 0 ]]; then install -d -o 10001 -g 10001 -m 0751 "$DRILL_TMP/caddy-data" "$DRILL_TMP/caddy-config"
  elif sudo -n true 2>/dev/null; then sudo -n install -d -o 10001 -g 10001 -m 0751 "$DRILL_TMP/caddy-data" "$DRILL_TMP/caddy-config"
  else fail_now "cannot create Caddy dirs owned by uid 10001 (deploy.sh requires it on Linux): run as root or with passwordless sudo"
  fi
fi
read_ca() { # prints the Caddy root CA PEM (the data dir is owned by uid 10001 on Linux)
  local f="$DRILL_TMP/caddy-data/caddy/pki/authorities/local/root.crt"
  if [[ -r "$f" ]]; then cat "$f"
  elif sudo -n true 2>/dev/null; then sudo -n cat "$f"
  else return 1; fi
}

# ----------------------------------------------------------------------------- drill env file + compose override
# Both files are handed to docker.exe by deploy.sh/backup.sh (--env-file, -f), so they use the
# host-form temp path; bash tools accept the same form on every platform.
ENV_FILE="$DRILL_TMP_HOST/drill.env"
OVERRIDE="$DRILL_TMP_HOST/compose.drill.override.yaml"
cat > "$ENV_FILE" <<EOF
# Synthetic drill env generated by scripts/ops/prod-drill.sh. NOT a production env file; never commit.
COMPOSE_PROJECT_NAME=$PROJECT
DUOVITA_DOMAIN=$DOMAIN
API_IMAGE=$API_IMAGE
WORKER_IMAGE=$WORKER_IMAGE
MIGRATIONS_IMAGE=$MIGRATIONS_IMAGE
CADDY_IMAGE=$CADDY_IMAGE
POSTGRES_IMAGE=$PG_IMAGE
POSTGRES_PASSWORD=$PG_PASSWORD
MIGRATIONS_COMMAND="dotnet DuoVita.Migrations.dll"
CADDY_DATA_DIR=$DRILL_TMP_HOST/caddy-data
CADDY_CONFIG_DIR=$DRILL_TMP_HOST/caddy-config
AUTH_ALLOW_SYNTHETIC_AUTH=true
# Drill-only: the k6 full-profile load gate would otherwise hit the #46 production rate limit (60/min per IP).
API_RATE_LIMIT_PERMIT_LIMIT=1000000
EOF
cat > "$OVERRIDE" <<EOF
# Drill-only Compose override (scripts/ops/prod-drill.sh). No backticks in this comment: the heredoc
# is unquoted so that the Caddyfile path expands, and backticks would be executed as commands.
#  - mounts the derived Caddyfile (tls internal) in place of infra/Caddyfile.prod (Compose merges
#    volumes by container path, so this replaces the production file bind);
#  - binds the published ports to 127.0.0.1 ONLY (Compose merges plain ports lists as a union, so the
#    !override tag replaces the production list; requires Docker Compose >= 2.24): the drill enables
#    the synthetic password-less admin login (AUTH_ALLOW_SYNTHETIC_AUTH=true), which must never be
#    reachable from the LAN. Production publishes on all interfaces behind its firewall and keeps
#    synthetic auth off. Everything else is the production file.
services:
  caddy:
    ports: !override
      - '127.0.0.1:80:80'
      - '127.0.0.1:443:443'
      - '127.0.0.1:443:443/udp'
    volumes:
      - '$DRILL_TMP_HOST/Caddyfile.drill:/etc/caddy/Caddyfile:ro'
EOF
cp "$ENV_FILE" "$OUT/drill.env"
# Verify the override took effect BEFORE anything is started: exactly three published ports, every
# one bound to 127.0.0.1 (a plain `ports` list would be merged as a union with the production 0.0.0.0
# bindings; `!override` replaces them, which is what the loop below asserts).
compose_drill config --format json > "$DRILL_TMP/compose-config.json"
: > "$OUT/ports.txt"
count=0
while :; do
  tgt="$(json_get "$DRILL_TMP/compose-config.json" "services.caddy.ports.$count.target" || true)"
  [[ -n "$tgt" ]] || break
  hip="$(json_get "$DRILL_TMP/compose-config.json" "services.caddy.ports.$count.host_ip" || true)"
  pub="$(json_get "$DRILL_TMP/compose-config.json" "services.caddy.ports.$count.published" || true)"
  proto="$(json_get "$DRILL_TMP/compose-config.json" "services.caddy.ports.$count.protocol" || true)"
  echo "caddy published: ${hip:-0.0.0.0 (ALL INTERFACES)}:$pub -> $tgt/$proto" >> "$OUT/ports.txt"
  [[ "$hip" == "127.0.0.1" ]] || fail_now "published port -> $tgt/$proto is bound to '${hip:-0.0.0.0}', expected 127.0.0.1 (loopback-only drill)"
  count=$((count + 1))
done
sed 's/^/    /' "$OUT/ports.txt"
[[ "$count" == 3 ]] || fail_now "caddy publishes $count port binding(s), expected exactly 3 (ports.txt)"
pass "override: all three published ports are loopback-bound (127.0.0.1:80/443/443udp)"
# backup.sh reads Compose variables from the environment (it has no --env-file support).
export COMPOSE_PROJECT_NAME="$PROJECT" POSTGRES_IMAGE="$PG_IMAGE" POSTGRES_PASSWORD="$PG_PASSWORD"
export API_IMAGE WORKER_IMAGE MIGRATIONS_IMAGE CADDY_IMAGE
export DUOVITA_DOMAIN="$DOMAIN"   # the drill's shell variable is DOMAIN; deploy.sh gets this from the env file
export MIGRATIONS_COMMAND="dotnet DuoVita.Migrations.dll" CADDY_DATA_DIR="$DRILL_TMP_HOST/caddy-data" CADDY_CONFIG_DIR="$DRILL_TMP_HOST/caddy-config"
export AUTH_ALLOW_SYNTHETIC_AUTH=true
# Production default: with AUTH_ALLOW_SYNTHETIC_AUTH unset (empty env file, process env only) the
# effective api environment must keep the synthetic login OFF. The drill enables it only in its own
# generated env file.
: > "$DRILL_TMP_HOST/empty.env"
if ! env -u AUTH_ALLOW_SYNTHETIC_AUTH docker compose -p "$PROJECT" --env-file "$DRILL_TMP_HOST/empty.env" -f compose.prod.yaml config --format json > "$DRILL_TMP/compose-config-default.json" 2>"$OUT/compose-config-default.err"; then
  cat "$OUT/compose-config-default.err"; fail_now "could not render the production-default Compose config"
fi
default_auth="$(json_get "$DRILL_TMP/compose-config-default.json" services.api.environment.Auth__AllowSyntheticAuth || true)"
[[ "$default_auth" == "false" ]] || fail_now "production default: services.api.environment.Auth__AllowSyntheticAuth is '$default_auth' with AUTH_ALLOW_SYNTHETIC_AUTH unset (expected false)"
pass "production default: Auth__AllowSyntheticAuth=false when AUTH_ALLOW_SYNTHETIC_AUTH is unset (the drill sets true only in its generated env)"

log "==> Removing leftovers of previous drill runs (project $PROJECT only)"
compose_drill down -v --remove-orphans >/dev/null 2>&1 || true
docker rm -f "$RESTORE_C" "$K6_C" >/dev/null 2>&1 || true
docker network rm "$RESTORE_NET" >/dev/null 2>&1 || true
leftovers="$(docker ps -a --filter "name=$PROJECT" -q)"
[[ -z "$leftovers" ]] || fail_now "containers named '*$PROJECT*' remain after cleanup: $leftovers"
if [[ -n "$(docker ps -a --filter 'label=com.docker.compose.project=duovita' -q)" ]]; then
  fail_now "a Compose project named 'duovita' (the production project name) exists on this host; refusing to run next to it"
fi
if [[ -n "$(docker ps --filter publish=80 --filter publish=443 -q)" ]]; then
  fail_now "host ports 80/443 are already published by another container: $(docker ps --filter publish=80 --filter publish=443 --format '{{.Names}} {{.Ports}}')"
fi

# ----------------------------------------------------------------------------- deploy through the real procedure
CA_SRC="$DRILL_TMP/caddy-data/caddy/pki/authorities/local/root.crt"
CA_HOST="$DRILL_TMP_HOST/caddy-data/caddy/pki/authorities/local/root.crt"   # Windows: readable bind mount
if [[ "$IS_WIN" == 0 ]]; then
  # Linux runner: caddy-data is owned by uid 10001 (0751) and root.crt may be 0600, so the unprivileged
  # curl in deploy.sh cannot read it. Copy it out with sudo as soon as Caddy writes it (about 1 s after
  # start) and point the health check at the copy; deploy.sh retries its curl for 150 s. The copy is
  # published (atomic mv) only once it parses as a certificate, so a half-written file is never used.
  CA_HOST="$OUT_HOST/caddy-root-ca.pem"
  ( for _ in $(seq 1 90); do
    # shellcheck disable=SC2024  # sudo is only needed to READ the uid-10001 file; the redirect target is user-owned
    if sudo -n cat "$CA_SRC" > "$OUT/caddy-root-ca.pem.tmp" 2>/dev/null && [[ -s "$OUT/caddy-root-ca.pem.tmp" ]] \
       && openssl x509 -in "$OUT_HOST/caddy-root-ca.pem.tmp" -noout >/dev/null 2>&1; then
        mv "$OUT/caddy-root-ca.pem.tmp" "$OUT/caddy-root-ca.pem"; exit 0
      fi
    sleep 1
  done; exit 1 ) &
  copier_pid=$!
fi
# Optional IMAGES_LOCK=<path>: when set (e.g. build/images/images.lock.json from scripts/ops/ci-docker-export.sh),
# it is handed to deploy.sh, which then verifies the local image IDs of all five image variables against the
# lock (ci-docker-export.sh records the pinned PostgreSQL image too, so a fresh lock covers all of them).
# Empty = not verified; the CI prod-drill job does not pass it (it compares the loaded tarball IDs itself).
IMAGES_LOCK="${IMAGES_LOCK:-}"
if [[ -n "$IMAGES_LOCK" ]]; then   # host form: deploy.sh reads it with bash and jq.exe (no MSYS path conversion)
  [[ -f "$IMAGES_LOCK" ]] || fail_now "IMAGES_LOCK file not found: $IMAGES_LOCK"
  IMAGES_LOCK="$(host_path "$IMAGES_LOCK")"
fi
log "==> deploy.sh: APPROVAL=yes is set for this DISPOSABLE drill ONLY. It is NOT a production approval."
log "    hooks: ENV_FILE=<drill env> COMPOSE_OVERRIDE=<derived Caddyfile override> PULL_POLICY=missing (images exist locally; no registry) DRILL_SYNTHETIC_AUTH=yes HEALTH_CURL_ARGS='--cacert <drill root CA copy> --resolve $DOMAIN:443:127.0.0.1 $CURL_EXTRA'${IMAGES_LOCK:+ IMAGES_LOCK=$IMAGES_LOCK}"
t0=$SECONDS
APPROVAL=yes ENV_FILE="$ENV_FILE" COMPOSE_OVERRIDE="$OVERRIDE" PULL_POLICY=missing DRILL_SYNTHETIC_AUTH=yes \
  HEALTH_CURL_ARGS="--cacert $CA_HOST --resolve $DOMAIN:443:127.0.0.1 $CURL_EXTRA" IMAGES_LOCK="$IMAGES_LOCK" \
  bash scripts/ops/deploy.sh 2>&1 | tee "$OUT/deploy.log"
if [[ -n "$copier_pid" ]]; then
  if wait "$copier_pid"; then pass "caddy CA: copied out with sudo for the unprivileged health check"; else record_fail "caddy CA: sudo copier could not read $CA_SRC"; fi
  copier_pid=""
fi
pass "deploy: scripts/ops/deploy.sh exited 0 in $((SECONDS - t0))s ($(grep -c '^DEPLOY PASS' "$OUT/deploy.log") DEPLOY PASS line in deploy.log)"
if [[ -n "$(docker ps -a --filter 'label=com.docker.compose.project=duovita' -q)" ]]; then
  record_fail "deploy: containers of a Compose project named 'duovita' exist (deploy.sh ignored COMPOSE_PROJECT_NAME)"
fi

log "==> Service status (docker compose -p $PROJECT ps -a)"
compose_drill ps -a --format '{{.Service}} {{.State}} {{.Health}} {{.ExitCode}}' | tee "$OUT/compose-ps.txt"
compose_drill ps -a --format '{{.Service}}|{{.State}}|{{.Health}}|{{.ExitCode}}' > "$OUT/compose-ps.pipes"
while IFS='|' read -r svc state health exitcode; do
  if [[ "$svc" == "migrate" ]]; then
    if [[ "$state" == "exited" && "$exitcode" == "0" ]]; then pass "status: migrate completed (state=exited exit=0)"
    else record_fail "status: migrate state=$state exit=$exitcode (expected exited/0)"; fi
  else
    if [[ "$state" == "running" && "$health" == "healthy" ]]; then pass "status: $svc running/healthy"
    else record_fail "status: $svc state=$state health=$health (expected running/healthy)"; fi
  fi
done < "$OUT/compose-ps.pipes"

check_runtime_state() { # check_runtime_state <phase label>
  local svc id st rc oom
  for svc in db api worker caddy; do
    id="$(compose_drill ps -q "$svc")"
    st="$(docker inspect --format '{{.State.Status}}' "$id")"
    rc="$(docker inspect --format '{{.RestartCount}}' "$id")"
    oom="$(docker inspect --format '{{.State.OOMKilled}}' "$id")"
    if [[ "$st" == "running" && "$rc" == "0" && "$oom" == "false" ]]; then pass "$1: $svc running, RestartCount=0, OOMKilled=false"
    else record_fail "$1: $svc status=$st RestartCount=$rc OOMKilled=$oom"; fi
  done
}
check_runtime_state "runtime(after-deploy)"

log "==> Container limits and runtime uids (docker inspect vs compose config)"
compose_drill config --format json > "$DRILL_TMP/compose-config.json"
LIMIT_LINES=()
for svc in db api worker caddy; do
  id="$(compose_drill ps -q "$svc")"
  [[ -n "$id" ]] || { record_fail "limits: $svc has no running container"; continue; }
  STATS_IDS+=("$id")
  declared_mem="$(json_get "$DRILL_TMP/compose-config.json" "services.$svc.deploy.resources.limits.memory")"
  declared_cpu="$(json_get "$DRILL_TMP/compose-config.json" "services.$svc.deploy.resources.limits.cpus")"
  mem_bytes="$(docker inspect --format '{{.HostConfig.Memory}}' "$id")"
  nano="$(docker inspect --format '{{.HostConfig.NanoCpus}}' "$id")"
  mem_mib="$(awk -v b="$mem_bytes" 'BEGIN{print b / 1048576}')"
  cpu_lim="$(awk -v n="$nano" 'BEGIN{print n / 1000000000}')"
  user="$(docker inspect --format '{{.Config.User}}' "$id")"
  proc_uid="$(docker exec "$id" id -u 2>/dev/null || echo unknown)"
  LIMIT_LINES+=("$svc: memory_limit=${mem_mib}MiB (declared $declared_mem) cpu_limit=${cpu_lim} (declared $declared_cpu) user=$user process_uid=$proc_uid")
  if awk -v a="$mem_mib" -v b="$(to_mib "$declared_mem")" 'BEGIN{exit (a == b) ? 0 : 1}'; then pass "limits: $svc memory limit ${mem_mib}MiB equals the declared ${declared_mem}"
  else record_fail "limits: $svc memory limit ${mem_mib}MiB != declared ${declared_mem}"; fi
  if awk -v a="$cpu_lim" -v b="$declared_cpu" 'BEGIN{exit (a == b) ? 0 : 1}'; then pass "limits: $svc cpu limit ${cpu_lim} equals the declared ${declared_cpu}"
  else record_fail "limits: $svc cpu limit ${cpu_lim} != declared ${declared_cpu}"; fi
  if [[ "$proc_uid" != "0" && "$proc_uid" != "unknown" && "$proc_uid" == "${user%%:*}" ]]; then pass "uid: $svc runs as uid $proc_uid (configured user $user), non-root"
  else record_fail "uid: $svc process uid '$proc_uid' / configured user '$user' (expected a matching non-root uid)"; fi
done
{ for l in "${LIMIT_LINES[@]}"; do echo "$l"; done; } | tee "$OUT/container-limits.txt"

# ----------------------------------------------------------------------------- HTTPS / health checks (strict TLS)
log "==> HTTPS checks (strict TLS with the Caddy drill root CA; --resolve $DOMAIN:443:127.0.0.1)"
if ! read_ca > "$OUT/caddy-root-ca.pem"; then fail_now "cannot read the Caddy root CA (caddy-data/caddy/pki/authorities/local/root.crt)"; fi
chmod 0644 "$OUT/caddy-root-ca.pem"
CA_HOST="$(host_path "$OUT/caddy-root-ca.pem")"
openssl x509 -noout -subject -enddate -in "$CA_HOST" | sed 's/^/    drill CA: /'
for path in /health /api/health /api/health/ready /api/health/live; do
  label="$(echo "$path" | tr '/' '_')"
  http_get "$label" "https://$DOMAIN$path"
  expect_code "GET https://$DOMAIN$path" 200
done
http_get worlds_anon "https://$DOMAIN/api/worlds"
expect_code "anonymous GET https://$DOMAIN/api/worlds" 401
if grep -qi '^strict-transport-security:' "$OUT/bodies/_health.headers"; then pass "https: Strict-Transport-Security header present on /health"
else record_fail "https: Strict-Transport-Security header missing on /health"; fi
http_get http_root "http://$DOMAIN/" --no-ca
redirect="$(grep -i '^location:' "$OUT/bodies/http_root.headers" | head -n1 | cut -d' ' -f2- | sed 's/[^[:print:]].*$//')"
if [[ "$CODE" =~ ^(301|302|307|308)$ && "$redirect" == "https://$DOMAIN/"* ]]; then pass "https: http://$DOMAIN/ redirects with HTTP $CODE to $redirect"
else record_fail "https: http://$DOMAIN/ -> HTTP $CODE Location='$redirect' (expected 301/302/307/308 to https://$DOMAIN/)"; fi
rc=0
# shellcheck disable=SC2086
curl -sS -o "$OUT_HOST/bodies/no_ca.body" --resolve "$DOMAIN:443:127.0.0.1" $CURL_EXTRA "https://$DOMAIN/health" 2>"$OUT/bodies/no_ca.curl-err" || rc=$?
if [[ "$rc" == "60" ]]; then pass "https: strict TLS enforced (the same request without the drill CA fails with curl exit 60)"
else record_fail "https: request without the CA returned curl exit $rc (expected 60 = certificate verification failed)"; fi
echo "    /health body:            $(head -c 200 "$OUT/bodies/_health.body")"
echo "    /api/health/ready body:  $(head -c 300 "$OUT/bodies/_api_health_ready.body")"
echo "    /api/worlds (anon) body: $(head -c 200 "$OUT/bodies/worlds_anon.body")"

# ----------------------------------------------------------------------------- backup + restore drill (local, no offsite copy)
ROOT_HOST="$(host_path "$ROOT")"
log "==> Backup: scripts/ops/backup.sh against the deployed drill stack. LOCAL DRILL ONLY: REQUIRE_OFFSITE=0, so NO offsite copy is made (production requires the independent encrypted offsite copy)."
COUNT_SQL="$(cat <<'SQL'
SELECT table_name || ' ' || (xpath('/row/cnt/text()', query_to_xml(format('select count(*) as cnt from %I.%I', table_schema, table_name), false, true, '')))[1]::text::bigint
FROM information_schema.tables
WHERE table_schema = 'public' AND table_type = 'BASE TABLE'
ORDER BY table_name;
SQL
)"
DB_ID="$(compose_drill ps -q db)"
# Synthetic APPLICATION data through the drilled API (the production proxy, synthetic login): without
# it the backup would only contain Orleans/EF bookkeeping rows. Same routes as the live smoke flow:
# alice proposes a purchase in demo-world-1, bob confirms it (one debit).
log "==> Synthetic application data through the drilled API: alice proposes, bob confirms one purchase in demo-world-1"
api_curl() { # api_curl <cookie jar> <label> <METHOD> <path> <json body> [Idempotency-Key] -> prints the HTTP code
  local jar="$1" label="$2" method="$3" path="$4" body="$5" idem="${6:-}" args=()
  args=(--cacert "$CA_HOST" --resolve "$DOMAIN:443:127.0.0.1" -b "$jar" -c "$jar" -o "$OUT_HOST/bodies/$label.body" \
    -w '%{http_code}' -X "$method" -H 'Content-Type: application/json' --data "$body")
  [[ -n "$idem" ]] && args+=(-H "Idempotency-Key: $idem")
  # shellcheck disable=SC2206
  [[ -n "$CURL_EXTRA" ]] && args+=($CURL_EXTRA)
  curl -sS "${args[@]}" "https://$DOMAIN$path" 2>"$OUT/bodies/$label.curl-err" || true
}
PURCHASE_ID=""
code="$(api_curl "$DRILL_TMP_HOST/alice.cookies" login_alice POST /api/auth/login '{"userName":"alice"}')"
[[ "$code" == "204" ]] || fail_now "synthetic login as alice returned HTTP $code: $(head -c 200 "$OUT/bodies/login_alice.body")"
code="$(api_curl "$DRILL_TMP_HOST/bob.cookies" login_bob POST /api/auth/login '{"userName":"bob"}')"
[[ "$code" == "204" ]] || fail_now "synthetic login as bob returned HTTP $code: $(head -c 200 "$OUT/bodies/login_bob.body")"
code="$(api_curl "$DRILL_TMP_HOST/alice.cookies" propose POST /api/worlds/demo-world-1/purchases '{"itemId":"flowers","quantity":2,"note":"drill"}' "drill-propose-$START_TS")"
[[ "$code" == "201" ]] || fail_now "propose (alice) returned HTTP $code: $(head -c 300 "$OUT/bodies/propose.body")"
PURCHASE_ID="$(json_get "$OUT/bodies/propose.body" purchaseId || true)"
[[ "$PURCHASE_ID" =~ ^[0-9a-fA-F-]{36}$ ]] || fail_now "propose response has no GUID purchaseId: $(head -c 300 "$OUT/bodies/propose.body")"
code="$(api_curl "$DRILL_TMP_HOST/bob.cookies" confirm POST "/api/worlds/demo-world-1/purchases/$PURCHASE_ID/confirm" '{}' "drill-confirm-$START_TS")"
[[ "$code" == "200" ]] || fail_now "confirm (bob) returned HTTP $code: $(head -c 300 "$OUT/bodies/confirm.body")"
confirm_status="$(json_get "$OUT/bodies/confirm.body" status || true)"
[[ "$confirm_status" == "confirmed" ]] || fail_now "confirm returned status '$confirm_status', expected confirmed"
echo "$PURCHASE_ID" > "$OUT/purchase-id.txt"
pass "synthetic data: alice proposed and bob confirmed purchase $PURCHASE_ID in demo-world-1 (status confirmed, ConfirmedBy=$(json_get "$OUT/bodies/confirm.body" confirmedBy || echo '?'))"
# The outbox consumer ingests approved product events into ProductEvents asynchronously (#54).
# Quiesce before snapshotting row counts so the before-backup snapshot cannot race the pipeline:
# require zero unpublished outbox rows and a stable ProductEvents count across two samples.
log "    quiesce: waiting for the async outbox -> ProductEvents ingest to settle"
prev_events=""
for _ in $(seq 1 30); do
  pending="$(docker exec "$DB_ID" psql -U duovita -d duovita -tA -c 'SELECT count(*) FROM "OutboxEvents" WHERE "PublishedAtUtc" IS NULL' | tr -d '[:space:]')"
  events="$(docker exec "$DB_ID" psql -U duovita -d duovita -tA -c 'SELECT count(*) FROM "ProductEvents"' | tr -d '[:space:]')"
  if [[ "$pending" == "0" && -n "$prev_events" && "$events" == "$prev_events" ]]; then break; fi
  prev_events="$events"
  sleep 2
done
pass "quiesce: outbox unpublished rows=$pending, ProductEvents=$events (stable)"
docker exec "$DB_ID" psql -U duovita -d duovita -tA -c "$COUNT_SQL" > "$OUT/db-counts-before-backup.txt"
log "    public tables in the drill DB before the backup: $(wc -l < "$OUT/db-counts-before-backup.txt")"
for table in Worlds Purchases OutboxEvents; do
  rows="$(awk -v t="$table" 'tolower($1) == tolower(t) {print $2}' "$OUT/db-counts-before-backup.txt")"
  if [[ -n "$rows" && "$rows" -gt 0 ]]; then pass "synthetic data: table $table has $rows row(s) before the backup"
  else record_fail "synthetic data: table $table has ${rows:-0} row(s) before the backup (expected > 0)"; fi
done
# backup.sh passes BACKUP_DIR to the native openssl and to docker (no --env-file support); on Windows
# the host-form path is required for both, on Linux it is identical to $OUT/backup.
export BACKUP_DIR="$OUT_HOST/backup" BACKUP_PASSPHRASE REQUIRE_OFFSITE=0 COMPOSE_FILE="$ROOT_HOST/compose.prod.yaml"
bash scripts/ops/backup.sh 2>&1 | tee "$OUT/backup.log"
artifact="$(grep '^Backup artifact: ' "$OUT/backup.log" | tail -n1 | cut -d' ' -f3-)"
[[ -n "$artifact" && -f "$artifact" ]] || fail_now "backup.sh did not produce an artifact"
grep -E '^[0-9a-f]{64}' "$artifact.sha256" | sed 's/^/    checksum (sha256): /'
(cd "$OUT/backup" && sha256sum -c "$(basename "$artifact").sha256") | sed 's/^/    sha256sum -c: /'
pass "backup: encrypted artifact $(basename "$artifact") ($(du -h "$artifact" | cut -f1)) with a verifying sha256 checksum"

log "==> Restore: decrypt (openssl aes-256-cbc + pbkdf2) and restore into a disposable PostgreSQL container ($PG_IMAGE)"
dec="$DRILL_TMP/restored.dump"
openssl enc -d -aes-256-cbc -pbkdf2 -in "$(host_path "$artifact")" -out "$(host_path "$dec")" -pass env:BACKUP_PASSPHRASE
[[ -s "$dec" ]] || fail_now "decrypted dump is empty"
docker network create "$RESTORE_NET" >/dev/null
docker run -d --name "$RESTORE_C" --network "$RESTORE_NET" -e POSTGRES_USER=drill -e POSTGRES_PASSWORD=drill-only-synthetic-not-a-secret -e POSTGRES_DB=drill "$PG_IMAGE" >/dev/null
# Wait on TCP: during initdb the image's temporary server listens on the unix socket only, so
# pg_isready without -h can report "accepting connections" before the real server is up.
for _ in $(seq 1 60); do docker exec "$RESTORE_C" pg_isready -h 127.0.0.1 -U drill -d drill >/dev/null 2>&1 && break; sleep 1; done
docker exec "$RESTORE_C" pg_isready -h 127.0.0.1 -U drill -d drill
docker cp "$(host_path "$dec")" "$RESTORE_C:/tmp/restored.dump"
t0=$SECONDS
docker exec "$RESTORE_C" pg_restore -U drill -d drill --no-owner --no-privileges /tmp/restored.dump
log "    pg_restore finished in $((SECONDS - t0))s"
docker exec "$RESTORE_C" psql -U drill -d drill -tA -c "$COUNT_SQL" > "$OUT/db-counts-restored.txt"
if diff "$OUT/db-counts-before-backup.txt" "$OUT/db-counts-restored.txt" > "$OUT/db-counts.diff"; then
  pass "restore: row counts identical for all $(wc -l < "$OUT/db-counts-restored.txt") public tables ($(awk '{s += $2} END {print s}' "$OUT/db-counts-restored.txt") rows); see db-counts-restored.txt"
else
  record_fail "restore: row counts differ between the drill DB and the restored DB (db-counts.diff)"
  sed 's/^/    /' "$OUT/db-counts.diff"
fi
PURCHASE_SQL="SELECT count(*) FROM \"Purchases\" WHERE \"PurchaseId\" = '$PURCHASE_ID' AND \"Status\" = 'confirmed'"
drill_purchase="$(docker exec "$DB_ID" psql -U duovita -d duovita -tA -c "$PURCHASE_SQL")"
restored_purchase="$(docker exec "$RESTORE_C" psql -U drill -d drill -tA -c "$PURCHASE_SQL")"
if [[ "$drill_purchase" == "1" && "$restored_purchase" == "1" ]]; then
  pass "restore: purchase $PURCHASE_ID exists in the restored DB with status confirmed (drill DB count=1, restored count=1)"
else
  record_fail "restore: purchase $PURCHASE_ID with status confirmed: drill DB count=$drill_purchase, restored DB count=$restored_purchase (expected 1/1)"
fi
echo "    table rows (drill DB before backup vs restored):"
paste -d' ' "$OUT/db-counts-before-backup.txt" <(awk '{print $2}' "$OUT/db-counts-restored.txt") | awk '$2 != $3 {print "MISMATCH " $0; next} {print "  " $1 " drill=" $2 " restored=" $3}' | head -60 | sed 's/^/   /'

# ----------------------------------------------------------------------------- resource usage under load (k6 full smoke profile)
log "==> Load test: $K6_IMAGE, SMOKE_PROFILE=full, BASE_URL=https://$DOMAIN, strict TLS via SSL_CERT_FILE=<drill root CA>, docker stats every ${SAMPLE_SECONDS}s"
cp "$OUT/caddy-root-ca.pem" "$OUT/k6/root.crt"; chmod 0644 "$OUT/k6/root.crt"
echo "timestamp,name,cpu_perc,mem_usage,mem_perc,pids" > "$OUT/docker-stats.csv"
sample_stats   # idle baseline after deploy
# The published ports are loopback-only, so k6 cannot use the Docker host gateway. It joins the
# drill's Compose `frontend` network and resolves the drill name to the Caddy container: the
# measurement goes through the production proxy (TLS, headers, routing) like an external client.
# Topology note (production, unchanged): api and worker also attach to `frontend` for egress, so k6
# could technically reach api:8080 directly; it never does (BASE_URL only), and db is unreachable
# (backend network only). No host-gateway attempt is made (it would be unreachable).
caddy_id="$(compose_drill ps -q caddy)"
K6_NET="$(docker inspect --format '{{range $k, $v := .NetworkSettings.Networks}}{{$k}}{{end}}' "$caddy_id")"
K6_CADDY_IP="$(docker inspect --format '{{range $k, $v := .NetworkSettings.Networks}}{{.IPAddress}}{{end}}' "$caddy_id")"
[[ "$K6_NET" == "${PROJECT}_frontend" && -n "$K6_CADDY_IP" ]] || fail_now "caddy container is not on ${PROJECT}_frontend with an IP (network='$K6_NET' ip='$K6_CADDY_IP')"
K6_MODE="compose network $K6_NET (--add-host $DOMAIN:$K6_CADDY_IP)"
log "    k6 route: $K6_MODE"
k6_user=()
if [[ "$IS_WIN" == 0 ]]; then k6_user=(--user "$(id -u):$(id -g)"); fi   # Linux: k6 writes the summary as the invoking user (no world-writable dir)
K6_ID="$(docker run -d --name "$K6_C" "${k6_user[@]}" --network "$K6_NET" --add-host "$DOMAIN:$K6_CADDY_IP" \
  -e SSL_CERT_FILE=/ca/root.crt -e BASE_URL="https://$DOMAIN" -e SMOKE_PROFILE=full -e PROFILE=full \
  -v "$ROOT_HOST/tests/load/k6/smoke.js:/scripts/smoke.js:ro" \
  -v "$OUT_HOST/k6/root.crt:/ca/root.crt:ro" -v "$OUT_HOST/k6:/out" \
  "$K6_IMAGE" run --summary-export=/out/k6-summary.json /scripts/smoke.js)"
while [[ "$(docker inspect --format '{{.State.Running}}' "$K6_ID")" == "true" ]]; do sample_stats; sleep "$SAMPLE_SECONDS"; done
k6_rc="$(docker wait "$K6_ID")"
docker logs "$K6_ID" > "$OUT/k6/k6.log" 2>&1
docker rm "$K6_ID" >/dev/null; K6_ID=""
sample_stats   # after load

SUMMARY_JSON="$OUT/k6/k6-summary.json"
# k6 1.0.0 --summary-export format: counters "count", rates "value" (the rate), trends "p(95)" etc.
iterations="$(json_get "$SUMMARY_JSON" 'metrics.iterations.count' || true)"
fail_rate="$(json_get "$SUMMARY_JSON" 'metrics.http_req_failed.value' || true)"
p95="$(json_get "$SUMMARY_JSON" 'metrics.http_req_duration.p(95)' || true)"
checks="$(json_get "$SUMMARY_JSON" 'metrics.checks.value' || true)"
log "    k6 exit code: $k6_rc (route: $K6_MODE)"
log "    k6 summary: iterations=$iterations http_req_failed=$fail_rate http_req_duration p(95)=${p95}ms checks=$checks"
sed -n '/k6 smoke summary/,$p' "$OUT/k6/k6.log" | grep -v '^$' | sed 's/^/    /'
if [[ "$k6_rc" == "0" ]]; then pass "load: k6 exited 0 (smoke.js thresholds passed: http_req_failed<1%, p(95)<500ms, p(99)<1000ms, checks>99%)"
else record_fail "load: k6 exited $k6_rc (99 = threshold failed; see k6/k6.log)"; fi
if [[ -n "$iterations" && "$iterations" != "0" ]]; then pass "load: $iterations iterations completed"
else record_fail "load: no k6 iterations recorded (summary unreadable or empty: $SUMMARY_JSON)"; fi
if awk -v r="${fail_rate:-1}" -v m="$HTTP_FAIL_RATE_MAX" 'BEGIN{exit (r <= m) ? 0 : 1}'; then pass "load: http_req_failed=$fail_rate <= $HTTP_FAIL_RATE_MAX (drill threshold: more than 1% fails)"
else record_fail "load: http_req_failed=$fail_rate exceeds $HTTP_FAIL_RATE_MAX"; fi
if awk -v p="${p95:-99999}" -v m="$P95_MAX_MS" 'BEGIN{exit (p <= m) ? 0 : 1}'; then pass "load: http_req_duration p(95)=${p95}ms <= ${P95_MAX_MS}ms (drill threshold)"
else record_fail "load: http_req_duration p(95)=${p95}ms exceeds ${P95_MAX_MS}ms"; fi

SAMPLES="$(awk 'NR > 1' "$OUT/docker-stats.csv" | wc -l | tr -d ' ')"
if [[ "${SAMPLES:-0}" -ge "$MIN_SAMPLES" ]]; then pass "resources: $SAMPLES docker stats samples recorded (>= $MIN_SAMPLES)"
else record_fail "resources: only ${SAMPLES:-0} docker stats samples (< $MIN_SAMPLES); the peaks would under-report"; fi

awk -F ',' -v OFMT=%.1f '
  function mib(v,   n, u) {
    n = v; gsub(/[A-Za-z]/, "", n); u = v; gsub(/[0-9.]/, "", u)
    if (u == "GiB" || u == "GB" || u == "G") return n * 1024
    if (u == "KiB" || u == "kB" || u == "K") return n / 1024
    if (u == "TiB") return n * 1048576
    if (u == "") return n / 1048576
    return n }
  NR > 1 { cpu = $3; sub(/%/, "", cpu); split($4, m, / /); mem = mib(m[1])
    if (cpu > maxcpu[$2]) maxcpu[$2] = cpu
    if (mem > maxmem[$2]) maxmem[$2] = mem
    if ($5 + 0 > maxperc[$2]) maxperc[$2] = $5 + 0
    seen[$2] = 1; n++ }
  END { for (c in seen) { print "PEAK " c " cpu_max_percent=" maxcpu[c] " mem_peak_mib=" maxmem[c] " mem_limit_percent_max=" maxperc[c]; sum += maxmem[c]; cnt++ }
        print "SUMMARY samples=" n " containers=" cnt " sum_peak_mem_mib=" sum }' "$OUT/docker-stats.csv" | tee "$OUT/docker-stats-peaks.txt"
SUM_PEAK="$(sed -n 's/^SUMMARY .*sum_peak_mem_mib=//p' "$OUT/docker-stats-peaks.txt")"
LIMIT_SUM_MIB=0
for svc in db migrate api worker caddy; do
  LIMIT_SUM_MIB=$((LIMIT_SUM_MIB + $(to_mib "$(json_get "$DRILL_TMP/compose-config.json" "services.$svc.deploy.resources.limits.memory")")))
done
log "    host: Docker NCPU=$HOST_CPU, MemTotal=$HOST_MEM_MIB MiB (host.txt); compose memory limits sum=${LIMIT_SUM_MIB} MiB (db+migrate+api+worker+caddy); target VPS=${TARGET_MEM_MIB} MiB"
if awk -v s="${SUM_PEAK:-999999}" -v t="$TARGET_MEM_MIB" 'BEGIN{exit (s <= t) ? 0 : 1}'; then pass "resources: sum of memory peaks ${SUM_PEAK} MiB <= 6 GB target (${TARGET_MEM_MIB} MiB)"
else record_fail "resources: sum of memory peaks ${SUM_PEAK} MiB exceeds the ${TARGET_MEM_MIB} MiB target"; fi
if awk -v s="${SUM_PEAK:-999999}" -v t="$LIMIT_SUM_MIB" 'BEGIN{exit (s <= t) ? 0 : 1}'; then pass "resources: sum of memory peaks ${SUM_PEAK} MiB <= sum of Compose limits (${LIMIT_SUM_MIB} MiB)"
else record_fail "resources: sum of memory peaks ${SUM_PEAK} MiB exceeds the Compose limit sum (${LIMIT_SUM_MIB} MiB)"; fi
check_runtime_state "runtime(after-load)"

log "==> Done: ${#FAILS[@]} failed check(s), ${SECONDS}s elapsed; artifacts in test-results/prod-drill/"
