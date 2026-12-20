# Backup and restore — DuoVita

Status: production CANDIDATE. No production repository, provider credentials or real data exist.
The local restore drill is verified below; the pgBackRest/WAL path against an independent provider
is **NOT VERIFIED** until a provider is selected and a restore is executed.

## Requirements

- PostgreSQL WAL archiving plus regular full/differential backups via pgBackRest.
- Repository on an **independent provider** (not the VPS provider), S3-compatible, TLS verified.
- Client-side encryption (`aes-256-cbc`) with the passphrase in a secret manager, never in Git.
- Retention, monitoring of backup age, and a restore drill before any public pilot.
- No real user data in development, CI or drills. Synthetic data only.

## Configure

1. Copy `infra/backup/pgbackrest.conf` to `/etc/pgbackrest/pgbackrest.conf` on the DB host
   (or mount it into a pgBackRest sidecar). Fill endpoint, bucket, region, keys and passphrase.
2. Create the bucket with versioning/object-lock where available (deletion resistance).
3. On PostgreSQL set `archive_mode=on` and:
   `archive_command = 'pgbackrest --stanza=main archive-push %p'`.
4. Create the stanza and verify:
   ```bash
   sudo -u postgres pgbackrest --stanza=main stanza-create
   sudo -u postgres pgbackrest --stanza=main check
   sudo -u postgres pgbackrest --stanza=main info
   ```
5. Take a full backup, then schedule differentials/incrementals from cron or systemd timers:
   ```bash
   sudo -u postgres pgbackrest --stanza=main --type=full backup
   sudo -u postgres pgbackrest --stanza=main --type=diff backup
   ```
6. Verify every backup with `pgbackrest --stanza=main verify` and monitor `info` JSON age.

## Offsite independence

The backup repository must be on a provider that can survive the loss of the VPS provider.
Record provider, region, bucket, retention and object-lock settings in the release evidence.
Do not store the only copy on the same host or provider. Test deletion resistance.

## Restore procedure (production)

1. Stop writes (API/worker), keep the database stopped for a physical restore.
2. Restore the latest usable backup, preferring delta restore:
   ```bash
   sudo systemctl stop postgresql
   sudo -u postgres pgbackrest --stanza=main --delta restore
   sudo systemctl start postgresql
   ```
3. Verify row counts and application health; run the smoke checks.
4. Record backup label, restore duration, verification output and operator approval.

If the schema migration is destructive, restore the matching pre-migration backup rather than
rolling application images only.

## Local restore drill (verified)

`scripts/ops/restore-drill.sh` starts two disposable PostgreSQL containers, creates synthetic
data, dumps it, encrypts/decrypts with openssl, restores into a fresh instance and verifies
`count=3` and `total=425`. It validates logical restore mechanics and encryption round-trip, not
pgBackRest WAL recovery. Run:

```bash
bash scripts/ops/restore-drill.sh
```

Expected final line: `RESTORE DRILL PASS: 3 synthetic rows restored and verified (count=3, total=425).`

## Backup + restore inside the production-profile drill (verified 2026-12-20)

`scripts/ops/prod-drill.sh` additionally runs `backup.sh` against the deployed production Compose
stack (`duovita-drill`, synthetic data, `REQUIRE_OFFSITE=0`: local drill without an offsite copy),
verifies the artifact checksum, decrypts it with openssl and restores it with `pg_restore` into a
disposable PostgreSQL container, then compares the row counts of every `public` table between the
drill database and the restored database (13 tables, 32 rows identical on the recorded run). This
validates the logical backup/restore path against the real production schema (EF + Orleans
tables); it still does not exercise pgBackRest/WAL or an offsite repository. Run
`bash scripts/ops/prod-drill.sh`; evidence lands in `test-results/prod-drill/` (`backup.log`,
`backup/*.enc.sha256`, `db-counts-*.txt`).

## Pre-rollback logical backup

`scripts/ops/backup.sh` dumps the running Compose database. For production it requires
`BACKUP_PASSPHRASE` (openssl AES-256-CBC + PBKDF2) and, unless `REQUIRE_OFFSITE=0`, an explicit
`OFFSITE_COPY_CONFIRMED=yes` after the artifact is copied and checksum-verified offsite.

## Evidence log

| Date | Command | Result | Notes |
|---|---|---|---|
| 2026-12-19 | `bash scripts/ops/restore-drill.sh` | PASS: `rows=3 total_cents=425`, `RESTORE DRILL PASS` | local Docker Desktop, synthetic data only |
| 2026-12-20 | `bash scripts/ops/prod-drill.sh` (backup + restore of the deployed `duovita-drill` stack) | PASS: encrypted artifact 36 KB, `sha256sum -c` OK, restore identical counts for 13 public tables (32 rows) | local Docker Desktop, synthetic data only, `REQUIRE_OFFSITE=0` (no offsite copy) |
