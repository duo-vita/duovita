# Test-stand update/rollback and backup/restore rehearsal (Issue #55)

Date: **2026-12-22, 22:03–22:19 UTC** (2026-12-23 01:03–01:19 MSK). Authorized maintenance
window on the shared-host TEST stand `test.duovita.ru` (host `185.225.200.173`, user
`pilot`, project directory `/opt/duovita-test`, compose project `duovita-test`). The rehearsal
closes the operational evidence gaps of Issue #44 items recorded as NOT VERIFIED in
`infra/README.md` ("Shared-host test stand"): the update/rollback drill and a logical database
backup/restore of `duovita_test`. Production deployment and the production synthetic-auth guard
were **not** touched. No Caddy host config, firewall, PostgreSQL instance settings, co-tenant
project or operator worktree was changed.

Scope guardrails honoured: only the `duovita-test-*` containers, the `duovita-test*` volumes and
networks, the `duovita_test` database, and files under `/opt/duovita-test/` were touched. The
host-level Caddy, `pg_hba.conf`, `listen_addresses`, UFW and every other tenant (samodok,
tinyteams, brotax, amnezia) were only observed, never modified.

## Environment facts (recorded at rehearsal start)

| Fact | Value |
|---|---|
| Stand checkout HEAD | `cf86fb1b4b479778a0322f010a7eb9179c539394` (merge of `ac90cad` into `881ef58`), `git status --porcelain -- infra/test scripts/ops` clean |
| Running images | `duovita-api:cf86fb1b4b47` (`9d0168375c20…`), `duovita-worker:cf86fb1b4b47` (`a709d826636e…`), `duovita-landing:cf86fb1b4b47` (`952b10e1ba8d…`), migrations image `duovita-migrations:cf86fb1b4b47` (`31303b9bc0f4…`) |
| Previous healthy revision | `2e97cda1aeb3babf0841f5ca92758af17589b69f` ("patch YamlDotNet advisory …"); images still loaded and tagged on the host |
| Host software | Debian 13, Docker 29 (classic `overlay2` store), Compose v2 plugin, Caddy 2.11.9, PostgreSQL 17.12 |
| Stand database | `duovita_test`, owner role `duovita_test`, 8710 kB, 17 public tables (11 application + `__EFMigrationsHistory` + 5 Orleans ADO tables) |
| Migration history | `…Initial`, `…IdempotencyScopingAndOutboxAttempts`, `…FirstPlayableChapterPersistence`, `…ExpandIdempotencyOperation`, `20261222222000_AcceptancePairFixture` |
| Schema delta `2e97cda → cf86fb1` | exactly one new migration `20261222222000_AcceptancePairFixture`: purely additive (two `INSERT … ON CONFLICT DO NOTHING` rows into `"SyntheticUsers"`), so an image-only rollback is allowed under the `infra/README.md` rule; verified with `git diff 2e97cda1aeb3 cf86fb1b4b47 -- src/` (only the new migration, `WorldReadModel.cs` and contract/display changes) |
| Env template delta | `API_RATE_LIMIT_PERMIT_LIMIT` default 5 → 30 only; `scripts/ops/deploy-test.sh` byte-identical between the revisions (`diff` → identical); the stand's env file pins 30/10s explicitly, so the effective Compose configuration is identical at both revisions |
| CI artifact of the previous revision | `duovita-images-2e97cda1aeb3babf0841f5ca92758af17589b69f` of run [51082190355](https://github.com/duo-vita/duovita/actions/runs/51082190355) (412 MB, not expired) |
| CI artifact of the deployed revision | `duovita-images-cf86fb1b4b479778a0322f010a7eb9179c539394` of run [51163342174](https://github.com/duo-vita/duovita/actions/runs/51163342174) (412 MB, not expired) |

## Finding 0: the resident CI artifact was stale (evidence gap, fixed during the rehearsal)

`deploy-test.sh --check` is documented as the pre-state capture. The first two runs failed —
correctly, and this failure is itself evidence:

```
22:04:01Z  ENV_FILE=/opt/duovita-test/deploy/.env bash scripts/ops/deploy-test.sh --check
					 ERROR: AUTH_ALLOW_SYNTHETIC_AUTH=true needs SYNTHETIC_AUTH_APPROVED=yes → RC=1 (0s)
22:04:08Z  ... SYNTHETIC_AUTH_APPROVED=yes bash scripts/ops/deploy-test.sh --check
					 ==> Validating Compose (effective Auth__AllowSyntheticAuth=true, admin=false, 30/10s)
					 ERROR: images.lock.json was exported from cad619151fa0d1bc27816db016ad135974c665ce
									but this checkout is at cf86fb1b4b479778a0322f010a7eb9179c539394 → RC=1 (1s)
```

The `/opt/duovita-test/images/` directory still held the artifact of the *original*
2026-12-21 deployment (`cad619151fa0…`): the 2026-12-22 update to `cf86fb1` had been performed
with an artifact that was not left in place, so the stand had **no on-host proof of the identity
of its running images** until this remediation. The remediation (22:14:37Z) installed the
`cf86fb1` CI artifact as the resident `images/` directory after `sha256sum -c SHA256SUMS` (all
five tarballs OK) and archived the stale one to `/opt/duovita-test/images-archive-cad61915/`.
Afterwards `--check` passed (see below). **Rule going forward (recorded in `infra/README.md`):
every deploy must leave its verified artifact in `/opt/duovita-test/images/`; a revision whose
artifact is absent cannot be proven or health-checked.**

## Phase 0: baseline of the healthy stand (22:03:42–22:05:55Z)

| Check | Command | Result |
|---|---|---|
| Health | `curl -H "Host: test.duovita.ru" http://127.0.0.1:8085/api/health/ready` | 200, 0.006 s |
| Synthetic login | `POST /api/auth/login {"userName":"alice"}` via `https://test.duovita.ru` (`--resolve test.duovita.ru:443:127.0.0.1`, strict TLS) | 204, cookie `duovita.auth` |
| Session | `GET /api/auth/me` | 200 `{"userName":"alice","isAuthenticated":true,"roles":["participant"]}` |
| Catalog | `GET /api/catalog` | 200 |
| Worlds | `GET /api/worlds` | 200, **2** worlds visible to alice |
| Admin guard | `POST /api/auth/login {"userName":"admin"}` | 403 |
| Row counts | `sudo -u postgres psql -d duovita_test -Atc "select count(*) from …"` | `Worlds=5`, `SyntheticUsers=6` (`admin, alice, bob, mallory, pm-alice, pm-bob`), `WorldParticipants=10`, `SyntheticPairInvitations=5`, `orleansmembershiptable=4` |
| Loopback host guard | `curl http://127.0.0.1:8085/api/...` without the domain `Host` header | 400 "Invalid Hostname" (AllowedHosts works) |
| Co-tenants | `docker ps` | samodok-web, tinyteams-web, tinyteams-mailpit, brotax-app-1, amnezia-* all up (2 days / 6 weeks uptimes), untouched |

(The first app-state attempt at 22:05:15Z ran the login probes over plain loopback HTTP and the
worlds request returned 401: the session cookie is `Secure` outside Development
(`src/DuoVita.Api/Auth/CookieAuthenticationSetup.cs`), so the session probes must go through the
public HTTPS endpoint. Recorded as a rehearsal note, not a defect.)

## Phase 1: pre-rollback logical backup (22:08:11Z)

```
sudo -u postgres pg_dump --format=custom --no-password duovita_test -f /tmp/dv-dump-…dump
sudo mv /tmp/dv-dump-…dump /opt/duovita-test/backups/duovita_test-20261222T220811-pre-rollback.dump
sudo chown pilot:pilot …; chmod 600 …
```

* elapsed: 0 s (58 KB — synthetic data only), sha256
	`5a4112c826178cfdfe0ef3bf2132ca11ff92be2ff7f9025787e6bf568d8d21a6`
* archive verified: `pg_restore --list` → `Format: CUSTOM`, `TOC Entries: 84`, dumped from
	PostgreSQL 17.12.
* The first attempt (22:08:05Z) failed with `Permission denied` because `pg_dump` runs as the
	`postgres` OS user, which cannot write into the pilot-owned `backups/` directory; the dump was
	staged under `/tmp` and moved with `sudo`. Kept as a procedure note.

The backup stays on the host at `/opt/duovita-test/backups/` (mode 600). It is a same-host
logical copy; the encrypted *independent offsite* backup remains NOT VERIFIED (see Residuals).

## Phase 2: isolated restore rehearsal (22:12:57–22:13:27Z)

The live database was never touched; the restore went into a scratch database on the same
instance:

```
sudo -u postgres dropdb --if-exists duovita_test_restore
sudo -u postgres createdb -O duovita_test duovita_test_restore          # ~0s
sudo -u postgres pg_restore --dbname=duovita_test_restore /tmp/dv-restore-work.dump   # ~1s
```

Row-count and content comparison (`live` = `duovita_test`, restored = `duovita_test_restore`):

| Table | live | restored | result |
|---|---|---|---|
| `Worlds` | 5 | 5 | MATCH |
| `SyntheticUsers` | 6 | 6 | MATCH |
| `WorldParticipants` | 10 | 10 | MATCH |
| `SyntheticPairInvitations` | 5 | 5 | MATCH |
| `Purchases` | 6 | 6 | MATCH |
| `OutboxEvents` | 26 | 26 | MATCH |
| `IdempotencyKeys` | 23 | 23 | MATCH |
| `ChapterFinishRequests` / `ChapterKeepsakes` / `WorldInventory` / `WorldWishes` | 2 / 2 / 3 / 7 | same | MATCH |
| `orleansstorage` / `orleansmembershiptable` / `orleansquery` / `orleansreminderstable` / `orleansmembershipversiontable` | 0 / 4 / 21 / 0 / 1 | same | MATCH |
| `__EFMigrationsHistory` | 5 | 5 | MATCH |

Content digests also matched exactly (`md5` over the ordered id/scenario pairs):
`Worlds` → `ac024605cffca5dc49d32aa780ef1cca` in both, `WorldParticipants` →
`62cbb6885746013097ef4b87276050c8` in both; `SyntheticUsers` usernames identical. Public table
count 17 in both. Ownership-faithful restore (without `--no-owner`): all objects owned by
`duovita_test`; a read probe over TCP as the role `duovita_test` against the scratch database
returned `Worlds=5` (ROLE-READ-OK). Cleanup: `dropdb duovita_test_restore`, working copies
removed; afterwards `select datname from pg_database where datname like '%restore%'` returns
nothing.

Procedure notes recorded: (1) the first restore attempt used `--no-owner` and left objects owned
by `postgres` — redone ownership-faithfully; (2) `pg_restore` as the `postgres` OS user cannot
read a mode-600 dump owned by `pilot`, so a `/tmp` working copy (mode 644, removed afterwards) is
required; (3) creating/dropping the scratch database changes the PostgreSQL instance only by
temporary objects owned by the stand's own role, and was dropped again within the window.

## Phase 3: controlled rollback to the previous accepted revision (22:15:10–22:16:18Z)

Fully guarded path, exactly the documented rollback procedure (`infra/README.md` "Updates and
rollback"): previous accepted checkout + that revision's verified CI artifact + previous image
references, executed by `scripts/ops/deploy-test.sh`.

Preparation (22:10:29–22:10:43Z):

```
cd /opt/duovita-test && git worktree add --detach rollback-worktree 2e97cda1aeb3babf0841f5ca92758af17589b69f
# worktree HEAD: 2e97cda1aeb3… ; status under infra/test + scripts/ops: clean
diff scripts/ops/deploy-test.sh rollback-worktree/scripts/ops/deploy-test.sh   # identical
diff rollback-worktree/infra/test/compose.test.yaml infra/test/compose.test.yaml  # rate-limit default only
cp deploy/.env deploy/.env.rollback-2e97cda && chmod 600 …
# sed only the four image keys → duovita-{api,worker,migrations,landing}:2e97cda1aeb3 (verified by diff: only those four lines changed; key sets identical; both env files git-ignored)
# artifact staged to /opt/duovita-test/images-rollback/ after sha256sum -c SHA256SUMS (all OK, lock sourceRevision=2e97cda1aeb3…)
```

Execution:

```
22:15:13Z  cd /opt/duovita-test/rollback-worktree
APPROVAL=yes LOAD_IMAGES=yes CHECK_PUBLIC=yes SYNTHETIC_AUTH_APPROVED=yes \
	IMAGES_DIR=/opt/duovita-test/images-rollback \
	ENV_FILE=/opt/duovita-test/deploy/.env.rollback-2e97cda \
	bash scripts/ops/deploy-test.sh
```

Result: **`TEST STAND PASS: revision=2e97cda1aeb3babf0841f5ca92758af17589b69f`, RC=0,
ELAPSED=65 s.** All five tarballs verified against `SHA256SUMS`, `docker load` + retag to
`:2e97cda1aeb3`, image IDs proven against the artifact's `images.lock.json` (locked manifest
digests `c6d21a91…`, `6117702f…`, `5148c055…`, `e6033025…`; local config digests `9c803560…`,
`cd1256b4…`, `7b23f793…`, `866455a2…`), migrate exit 0, api/worker/web healthy, loopback gates
OK, OpenAPI 404, public strict-TLS gates OK, public admin login 403, rate limit 429 with
`Retry-After=10s`, recovery 200.

App state at the rolled-back revision (22:16:25Z): login alice 204, `/api/auth/me` 200
(participant), catalog 200, **worlds 200 with 1 world** (the older revision hides the chapter
world from the list — the intended behaviour difference of `cf86fb1`'s "surface chapter worlds
in /api/worlds"), admin login still 403. Database untouched: `Worlds=5`, `SyntheticUsers=6`,
`WorldParticipants=10`, `SyntheticPairInvitations=5`; `__EFMigrationsHistory` still contains
`20261222222000_AcceptancePairFixture` — tolerated, because the migration is additive and the
older code simply does not reference its rows (login as `pm-alice` still worked, proving the
fixture rows remain functional across the rollback boundary).

## Phase 4: roll-forward to the deployed revision (22:16:34–22:17:38Z)

The previous env file was kept at `/opt/duovita-test/deploy/.env.rollback-2e97cda`; the live
`deploy/.env` was restored to the `cf86fb1` image references (verified by `grep` before the
deploy), then the same guarded script ran from the main checkout with the resident `cf86fb1`
artifact:

```
22:16:34Z  cd /opt/duovita-test
APPROVAL=yes LOAD_IMAGES=yes CHECK_PUBLIC=yes SYNTHETIC_AUTH_APPROVED=yes \
	IMAGES_DIR=/opt/duovita-test/images \
	ENV_FILE=/opt/duovita-test/deploy/.env \
	bash scripts/ops/deploy-test.sh
```

Result: **`TEST STAND PASS: revision=cf86fb1b4b479778a0322f010a7eb9179c539394`, RC=0,
ELAPSED=64 s.** Image IDs again proven against the lock (same digests as Phase 0), migrate exit
0 (no pending migrations — the re-applied revision finds its migration already in history),
api/worker/web healthy, all loopback and public gates OK (403 / 429 + `Retry-After=10s` / 200).

## Phase 5: post-rehearsal verification (22:17:55–22:18:10Z)

* Standalone `deploy-test.sh --check`: RC=0, ELAPSED=19 s,
	`TEST STAND PASS: revision=cf86fb1b4b47…`.
* App state: login alice 204, `/api/auth/me` 200, `/api/worlds` 200 with **2 worlds** (equals the
	pre-rehearsal baseline), admin login 403.
* Database: `Worlds=5`, `SyntheticUsers=6`, `WorldParticipants=10` — equals the backup baseline
	(no row-count drift from the whole cycle).
* `RestartCount=0` for api/worker/web.
* Final image identities on the host (repository:tag → ID):

| Tag | Image ID |
|---|---|
| `duovita-api:cf86fb1b4b47` | `9d0168375c20` |
| `duovita-worker:cf86fb1b4b47` | `a709d826636e` |
| `duovita-landing:cf86fb1b4b47` | `952b10e1ba8d` |
| `duovita-migrations:cf86fb1b4b47` | `31303b9bc0f4` |
| `duovita-caddy:cf86fb1b4b47` | `da5287d34fc9` (not run on the stand; part of the artifact) |
| `duovita-{api,worker,landing,migrations,caddy}:2e97cda1aeb3` | `9c803560245c` / `cd1256b4cbc9` / `866455a2f4eb` / `7b23f79336c7` / `f6bfdc654c93` (rollback images, retained loaded) |
| `duovita-{…}:cad619151fa0`, `duovita-{…}:1da0f9636372` | `b25d2423dee8` / `51aa7f5aaacf` / `a008f5db46b0` / `925fe20e2b5b` / `653ee630db09` and `0eed8d69b92c` / `a328cb366083` / `d2dbcb7126ce` / `9f2bafb8c74c` / `451e4fce7d4c` (older retained tags) |

Each running image ID matches the `images.lock.json` of the deployed revision (proved by the
`--check` runs above through the verified export archives).

* Co-tenant isolation: `duovita-test-api-1/worker-1/web-1` are attached only to
	`duovita-test_default`; the only project volume is `duovita-test_api-keys`; every other
	container on the host (samodok-web, tinyteams-web, tinyteams-mailpit, brotax-app-1,
	amnezia-socks5proxy, amnezia-awg2) shows the same images and uptimes as the baseline;
	`/etc/caddy/sites/duovita-test.caddy` mtime still 2026-12-21 (never rewritten); no other
	site file, the top-level Caddyfile, PostgreSQL settings or firewall were touched by any
	command in this report.

## Timing summary

| Step | Start (UTC) | Elapsed | Result |
|---|---|---|---|
| Baseline evidence | 22:03:42 | — | healthy cf86fb1 |
| Pre-state `--check` (found stale artifact) | 22:04:01 / 22:04:08 | 0 s / 1 s | RC=1 (expected refusals) |
| Artifact remediation | 22:14:37 | — | cf86fb1 artifact resident |
| Pre-state `--check` (remediated) | 22:14:44 | 18 s | **TEST STAND PASS** |
| Backup (pg_dump) | 22:08:11 | <1 s | 58 KB, 84 TOC entries |
| Restore rehearsal (scratch DB) | 22:12:57 / 22:13:27 | ~1 s | all counts/digests MATCH |
| **Rollback deploy (guarded)** | 22:15:13 | **65 s** | **TEST STAND PASS @2e97cda** |
| Rolled-back app/DB state | 22:16:25 | — | consistent; chapter world hidden |
| **Roll-forward deploy (guarded)** | 22:16:34 | **64 s** | **TEST STAND PASS @cf86fb1** |
| Final `--check` + state/isolation | 22:17:55 | 19 s | equals baseline |
| Cleanup | 22:18:23 | — | scratch/temp/worktree removed |

Total live-downtime window across both recreations: about 2.5 minutes of api/worker/web restarts
(each recreation health-gates services before the next starts; public gates passed immediately
after each).

## Left on the host (deliberate stand state)

* `/opt/duovita-test/images/` — the `cf86fb1` CI artifact (resident proof of the running
	revision; SHA256SUMS-verified).
* `/opt/duovita-test/images-rollback/` — the `2e97cda` CI artifact, retained to make the next
	rollback instant (an image-only rollback still requires this verified artifact and the
	documented previous-env workflow).
* `/opt/duovita-test/images-archive-cad61915/` — the superseded 2026-12-21 artifact (archive;
	its lock no longer matches the checkout, so it can never pass a deploy check).
* `/opt/duovita-test/backups/duovita_test-20261222T220811-pre-rollback.dump` — the pre-rollback
	logical backup (mode 600).
* `/opt/duovita-test/deploy/.env.rollback-2e97cda` — the previous-env file with the `2e97cda`
	image references (mode 600; holds the same stand secrets as `deploy/.env`).
* Removed: the `rollback-worktree` git worktree, all `/tmp` staging, the empty scratch database,
	the duplicate `deploy/.env.cf86fb1-restore`.

## Residuals / NOT VERIFIED after this rehearsal

1. **Encrypted independent offsite backup and verified offsite restore remain NOT VERIFIED** —
	 unchanged from `infra/README.md` ("Backup and restore"): this rehearsal proved only a
	 same-host logical `pg_dump`/`pg_restore` of synthetic data. pgBackRest + WAL archiving to an
	 independent encrypted repository is designed (`infra/backup/README.md`) but has no real
	 repository, credentials or restore evidence.
2. **Provider decision outstanding**: no cloud provider is selected for the production
	 candidate (`infra/README.md` "Provider and provisioning"); capacity evidence beyond the
	 one-host 4 vCPU/6 GB target is therefore not collectable yet. The shared host had 90 GB of
	 118 GB disk free after the rehearsal (21 % used) and absorbed the cycle without pressure.
3. **Production deployment remains out of scope** and requires separate human approval; the
	 production `deploy.sh`/`rollback.sh` guards (including the synthetic-auth refusal outside a
	 disposable drill) were not modified.
4. The `duovita-caddy` image is part of both artifacts but is not run by the test-stand compose
	 profile (the host Caddy terminates TLS); its identity is proven only against the lock, not by
	 serving traffic on the stand.
5. The rollback rehearsal covered the *image-only* case explicitly allowed by the README rule
	 (schema-compatible revisions). The destructive-migration rollback path (restore the matching
	 database backup first) was not exercised because no destructive migration exists in the
	 deployed history.
