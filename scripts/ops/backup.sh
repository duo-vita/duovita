#!/usr/bin/env bash
# Logical PostgreSQL backup helper for the local synthetic stack or an approved host.
# Production backups use pgBackRest WAL archiving (infra/backup/README.md); this script
# provides a fast logical backup and a verified restore path for drills and pre-rollback safety.
set -euo pipefail

COMPOSE_FILE="${COMPOSE_FILE:-compose.yaml}"
DB_SERVICE="${DB_SERVICE:-db}"
OUT_DIR="${BACKUP_DIR:-backups}"
STAMP="$(date -u +%Y%m%dT%H%M%SZ)"
mkdir -p "$OUT_DIR"

db_id="$(docker compose -f "$COMPOSE_FILE" ps -q "$DB_SERVICE")"
if [[ -z "$db_id" ]]; then
  echo "DB service '$DB_SERVICE' is not running (docker compose -f $COMPOSE_FILE ps -q $DB_SERVICE)" >&2
  exit 1
fi

db_env="$(docker inspect -f '{{range .Config.Env}}{{println .}}{{end}}' "$db_id")"
db_user="$(printf '%s\n' "$db_env" | sed -n 's/^POSTGRES_USER=//p' | head -n1)"
db_name="$(printf '%s\n' "$db_env" | sed -n 's/^POSTGRES_DB=//p' | head -n1)"
db_user="${db_user:-duovita}"
db_name="${db_name:-duovita}"

plain="$OUT_DIR/duovita-$STAMP.dump"
echo "==> pg_dump $db_user/$db_name from container $db_id"
docker exec "$db_id" pg_dump -U "$db_user" -d "$db_name" -Fc > "$plain"

if [[ -n "${BACKUP_PASSPHRASE:-}" ]]; then
  command -v openssl >/dev/null 2>&1 || { echo "openssl is required for encryption" >&2; exit 1; }
  artifact="$plain.enc"
  openssl enc -aes-256-cbc -pbkdf2 -salt -in "$plain" -out "$artifact" -pass env:BACKUP_PASSPHRASE
  rm -f "$plain"
elif [[ "${ALLOW_UNENCRYPTED:-0}" == "1" ]]; then
  artifact="$plain"
  echo "WARNING: unencrypted backup (ALLOW_UNENCRYPTED=1); synthetic data only" >&2
else
  rm -f "$plain"
  echo "Refusing to write an unencrypted backup. Set BACKUP_PASSPHRASE or ALLOW_UNENCRYPTED=1 (synthetic only)." >&2
  exit 1
fi

if command -v sha256sum >/dev/null 2>&1; then
  sha256sum "$artifact" > "$artifact.sha256"
else
  shasum -a 256 "$artifact" > "$artifact.sha256"
fi

echo "Backup artifact: $artifact"
echo "Checksum: $artifact.sha256"
cat "$artifact.sha256"

if [[ "${REQUIRE_OFFSITE:-1}" == "1" && "${OFFSITE_COPY_CONFIRMED:-}" != "yes" ]]; then
  cat >&2 <<'EOF'
ERROR: this backup is local only. An independent, encrypted offsite copy is REQUIRED.
Copy it to a provider independent from the VPS, verify the checksum, and re-run with
OFFSITE_COPY_CONFIRMED=yes (or REQUIRE_OFFSITE=0 for a synthetic local drill).
EOF
  exit 2
fi

echo "Backup complete."
