#!/usr/bin/env bash
# Independent local restore drill with synthetic data only.
# Starts two disposable PostgreSQL containers, creates a synthetic table, dumps it,
# encrypts/decrypts the dump with openssl, restores into a fresh instance, and verifies row counts.
# This validates logical restore mechanics; it does NOT replace the pgBackRest/WAL drill
# against the real offsite repository (see infra/backup/README.md).
set -euo pipefail

IMAGE="${POSTGRES_IMAGE:-postgres:17.12-alpine}"
NETWORK="duovita-restore-drill"
SRC="duovita-restore-src"
DST="duovita-restore-dst"
WORKDIR="$(mktemp -d)"
PASSPHRASE="drill-only-synthetic-passphrase"

cleanup() {
  docker rm -f "$SRC" "$DST" >/dev/null 2>&1 || true
  docker network rm "$NETWORK" >/dev/null 2>&1 || true
  rm -rf "$WORKDIR"
}
trap cleanup EXIT

command -v openssl >/dev/null 2>&1 || { echo "openssl is required" >&2; exit 1; }

echo "==> Pulling $IMAGE"
docker pull "$IMAGE" >/dev/null

echo "==> Creating isolated network $NETWORK"
docker network create "$NETWORK" >/dev/null

for c in "$SRC" "$DST"; do
  echo "==> Starting $c"
  docker run -d --name "$c" --network "$NETWORK" \
  -e POSTGRES_USER=drill -e POSTGRES_PASSWORD=drill -e POSTGRES_DB=drill \
  "$IMAGE" >/dev/null
done

for c in "$SRC" "$DST"; do
  echo "==> Waiting for $c"
  # Wait on TCP: during initdb the image's temporary server listens on the unix socket only, so
  # pg_isready without -h can report "accepting connections" before the real server is up (race
  # observed 2026-12-20 in the production-profile drill: temp server then "rejecting connections").
  for _ in $(seq 1 60); do
  if docker exec "$c" pg_isready -h 127.0.0.1 -U drill -d drill >/dev/null 2>&1; then break; fi
  sleep 1
  done
  docker exec "$c" pg_isready -h 127.0.0.1 -U drill -d drill
done

echo "==> Creating synthetic data in $SRC"
docker exec "$SRC" psql -v ON_ERROR_STOP=1 -U drill -d drill -c "CREATE TABLE purchases (id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY, world_id text NOT NULL, amount_cents integer NOT NULL, created_at timestamptz NOT NULL DEFAULT now());"
docker exec "$SRC" psql -v ON_ERROR_STOP=1 -U drill -d drill -c "INSERT INTO purchases (world_id, amount_cents) VALUES ('world-a', 100), ('world-a', 250), ('world-b', 75);"

src_count="$(docker exec "$SRC" psql -U drill -d drill -tAc 'SELECT count(*) FROM purchases')"
if [[ "$src_count" != "3" ]]; then
  echo "source verification failed: expected 3 rows, got $src_count" >&2
  exit 1
fi
echo "source rows: $src_count"

dump="$WORKDIR/drill.dump"
enc="$WORKDIR/drill.dump.enc"
dec="$WORKDIR/drill.dump.dec"

echo "==> pg_dump from $SRC"
docker exec "$SRC" pg_dump -U drill -d drill -Fc > "$dump"
ls -l "$dump"

echo "==> Encrypting with aes-256-cbc + pbkdf2"
openssl enc -aes-256-cbc -pbkdf2 -salt -in "$dump" -out "$enc" -pass "pass:$PASSPHRASE"
ls -l "$enc"

echo "==> Decrypting"
openssl enc -d -aes-256-cbc -pbkdf2 -in "$enc" -out "$dec" -pass "pass:$PASSPHRASE"
ls -l "$dec"

echo "==> Restoring into $DST"
docker exec -i "$DST" pg_restore -U drill -d drill --no-owner --no-privileges < "$dec"

echo "==> Verifying restored data"
count="$(docker exec "$DST" psql -U drill -d drill -tAc 'SELECT count(*) FROM purchases')"
sum="$(docker exec "$DST" psql -U drill -d drill -tAc 'SELECT COALESCE(sum(amount_cents), 0) FROM purchases')"
echo "rows=$count total_cents=$sum"
if [[ "$count" != "3" || "$sum" != "425" ]]; then
  echo "RESTORE DRILL FAILED: expected 3 rows and 425 cents" >&2
  exit 1
fi

echo "RESTORE DRILL PASS: 3 synthetic rows restored and verified (count=3, total=425)."
