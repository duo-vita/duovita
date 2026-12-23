# Infrastructure — DuoVita

Status: **production candidate**. Nothing has been deployed to a production host: no production domain, cloud provider, registry or production approval exists (the TEST stand under `test.duovita.ru`, application-only profile on the shared host, is deployed since 2026-12-21 - see "Shared-host test stand"). The local Compose stack builds the real API, worker and landing images from current sources (`docker compose up --build -d` PASS); db/api/worker/web are healthy through Caddy, the worker is connected to the Orleans silo at `api:30000` (`RestartCount=0`), and the k6 full profile, OpenAPI drift, backup/restore drill and deploy/rollback guards pass. Playwright e2e (chromium, firefox), the native Android and iOS builds and the production-profile drill are part of the `CI` workflow (see `## CI`) and execute on disposable GitHub-hosted runners. Deployment to a production host (production profile, provider, domain) is **NOT VERIFIED** (see the end of this file).

## Layout

| Path | Purpose |
|---|---|
| `compose.yaml` | Loopback-only synthetic dev/smoke stack (PostgreSQL, API, worker, landing + Caddy) |
| `compose.prod.yaml` | Production candidate: immutable images, non-root, internal DB/silo networks, limits, Caddy TLS |
| `Caddyfile` | Dev HTTP routing: API/SignalR/OpenAPI proxies, landing, web client at `/app/`, RU/EN 404 pages |
| `Caddyfile.prod` | Production HTTPS termination; OpenAPI/Swagger intentionally not exposed |
| `env.prod.example` | Production env template (immutable refs, domain, secrets, AllowedHosts coordination) |
| `test/` | Shared-host test stand (`test.duovita.ru`, Issue #44): application-only Compose profile, env template, web-container and host Caddy templates (see "Shared-host test stand") |
| `backup/` | pgBackRest template, backup/restore runbook, local drill evidence |
| `tofu/` | OpenTofu provider adapter skeleton (provider not selected) |
| `ansible/` | Ubuntu hardening playbook (SSH CIDR fail-fast assertion, ufw, unattended-upgrades, Docker, fail2ban) |
| `monitoring/` | Liveness/readiness, Prometheus scrape/alert examples, metrics implementation status |
| `scripts/ops/` | Deploy, rollback, backup, restore drill, production-profile drill (`prod-drill.sh`), immutable image export (`ci-docker-export.sh`), OpenAPI drift, CI image build, test-stand deploy (`deploy-test.sh`) with its image lock check (`images_lock_check.py`) |

## Local synthetic smoke

```bash
cp .env.example .env            # set a local password
docker compose config
docker compose up --build -d    # builds db/api/worker/landing from current sources
curl --fail http://127.0.0.1:8080/health
curl --fail http://127.0.0.1:8080/
curl -i http://127.0.0.1:8080/no-such-page    # RU 404 with the built Astro page
curl -i http://127.0.0.1:8080/en/no-such-page # EN 404 with the built Astro page
docker compose down             # add -v only for synthetic data (also deletes api-keys → sessions reset)
```

Loopback only (`127.0.0.1:8080`), synthetic data, no real users. If `POSTGRES_PASSWORD`
changes, remove the synthetic volume first with `docker compose down -v`; PostgreSQL ignores
`POSTGRES_PASSWORD` when the data directory exists.

> Integration note (2026-12-19): `dotnet build DuoVita.slnx -c Release` passes (0 warnings,
> 0 errors) and `docker compose up --build -d` exits 0. db/api/worker/web are healthy through
> Caddy; the worker connects to `api:30000` (`RestartCount=0`) and polls the outbox with
> `FOR UPDATE SKIP LOCKED`. The earlier backend DI/compile blockers are fixed.

## Production candidate

### Prerequisites

- Ubuntu LTS host, 4 vCPU / 6 GB, Docker Compose v2.
- Immutable images: tag or digest, never `latest` or a bare name. No registry exists yet: the CI
  `docker-build` job exports the scanned candidate images as the `duovita-images-<sha>` artifact
  (`docker save | gzip` tarballs + `SHA256SUMS` + `images.lock.json`); transfer them to the host with
  `docker load` (see "Transferring images to a host") and deploy with `IMAGES_LOCK=images.lock.json`
  so that `deploy.sh` verifies every image ID before touching containers.
- DNS for `DUOVITA_DOMAIN` pointing to the host; ports 80/443 reachable.
- Secrets in `.env.prod` outside Git (`.env.*` is gitignored); no secrets in Compose or CI.
- `AllowedHosts` must match `DUOVITA_DOMAIN`: `compose.prod.yaml` sets
  `AllowedHosts=${DUOVITA_DOMAIN}` on the api service (the backend's appsettings default is
  `*`, so the production override matters). Never ship `AllowedHosts=*` in production.
- Caddy state directories owned by uid 10001:
  `install -d -o 10001 -g 10001 -m 0750 /var/lib/duovita/caddy /var/lib/duovita/caddy-config`

### Deploy (requires human approval)

```bash
cp infra/env.prod.example .env.prod
# fill immutable references, secrets, domain, MIGRATIONS_COMMAND, Caddy directories
APPROVAL=yes ENV_FILE=.env.prod bash scripts/ops/deploy.sh
```

`deploy.sh` refuses without `APPROVAL=yes`, rejects tracked env files and floating tags,
validates Compose, pulls images with `PULL_POLICY` (default `missing`: only images absent from the
host are pulled, which covers both registry-pushed images and images transferred with
`docker save`/`docker load`; `always` forces a registry pull of every image and therefore rejects
local-only images), runs the one-shot migration and starts the stack with health gates. It does
not approve anything by itself. Two optional hooks exist for the disposable production-profile
drill only and stay empty in production: `COMPOSE_OVERRIDE` (an extra Compose file applied after
`compose.prod.yaml`) and `HEALTH_CURL_ARGS` (extra curl arguments for the final health check, e.g.
a private CA and `--resolve`); see "Production-profile drill (disposable)".

Production guards (deploy.sh and rollback.sh alike): an effective `Auth__AllowSyntheticAuth=true`
is refused unless `DRILL_SYNTHETIC_AUTH=yes` is also set (reserved for the drill on a disposable
host; the value is compared case-insensitively, so `True`/`TRUE` are refused too). `HEALTH_CURL_ARGS`
may not disable or redirect TLS verification (the health check is the only TLS proof of a
deployment): rejected are `-k`/`--insecure`, also inside a short-option cluster such as `-sk` or
`-kfsS`, `-K`/`--config` (could load the same settings from a file), `--proxy`, `--preproxy` and
`--connect-to`; `HEALTH_URL` must start with `https://`. `--cacert`, `--resolve` and
`--ssl-no-revoke` stay allowed for private-CA drills. The effective curl arguments are always logged,
an active `COMPOSE_OVERRIDE` is logged with its sha256, and the hooks (`PULL_POLICY`,
`COMPOSE_OVERRIDE`, `HEALTH_CURL_ARGS`, `HEALTH_URL`, `IMAGES_LOCK`, `DRILL_SYNTHETIC_AUTH`) are
operator shell variables: setting one of them inside the env file is refused.

`IMAGES_LOCK=<path>` (requires `jq`) looks every image variable up in `images.lock.json` from
`scripts/ops/ci-docker-export.sh` and refuses to deploy on a missing entry: tag refs by exact
`tag`; digest refs (`repo:tag@sha256:...`, `repo@sha256:...` or a bare `sha256:...` image ID) by
digest suffix over `repoDigests`/`localRepoDigests` or by `imageId`. The primary check stays the
comparison of the local `docker image inspect` ID with the recorded `imageId` ("refusing to deploy a
different image"). A fresh lock covers all five variables (`API_IMAGE`, `WORKER_IMAGE`,
`MIGRATIONS_IMAGE`, `POSTGRES_IMAGE`, `CADDY_IMAGE`): the exporter records the pinned PostgreSQL
image (`tarball: null`, `digestSource: "pulled"`) when it is present locally. `IMAGES_LOCK` is
REQUIRED in the runbook for images transferred with `docker save`/`docker load` (there is no
registry to pull from, so the lock is the only proof that the host runs the scanned image).
`deploy.sh` always prints the local image IDs of the images that `PULL_POLICY=missing` did not
pull. Proven locally with a `docker` shim that intercepts `compose up`: 7 refusal paths and 3 accept
paths (exact tag, digest-suffix match, bare `sha256:` ref) reached the start stage without starting
anything; the drill below handed `build/images/images.lock.json` to `deploy.sh` (5 × "image ID
matches").

### Resource budgets (4 vCPU / 6 GB target)

| Service | CPU limit | Memory limit | CPU reservation | Memory reservation |
|---|---:|---:|---:|---:|
| db | 0.75 | 1280M | 0.25 | 256M |
| migrate | 0.50 | 384M | – | – |
| api | 1.25 | 1792M | 0.50 | 512M |
| worker | 0.50 | 768M | 0.20 | 256M |
| caddy | 0.25 | 128M | – | – |
| **Total** | **3.25** | **4352M** | **0.95** | **1024M** |

Limits are ceilings, not guarantees; roughly 1.6 GB remains for the OS and page cache. Measure
the real VPS and tune after load/restore tests.

### Network and security

- `db` is only on the internal `backend` network: no host port, no egress.
- `api` and `worker` additionally join the internal `silo` network for Orleans traffic; `caddy`
  is only on `frontend`, and `api` keeps `frontend` solely for :8080.
- **Residual silo exposure:** Docker networks cannot filter ports. Caddy shares `frontend` with
  `api`, so the silo port (30000) remains reachable from the Caddy container; full segmentation
  requires Orleans connection filtering/token auth (follow-up, not claimed here).
- All containers drop all capabilities except Caddy's `NET_BIND_SERVICE`; `no-new-privileges`,
  read-only root filesystems with tmpfs, non-root users, JSON logs with rotation.
- Caddy terminates TLS with HTTP/3, HSTS and security headers; admin API is localhost-only.
- The API only accepts `Host` = `DUOVITA_DOMAIN`: `compose.prod.yaml` sets
  `AllowedHosts=${DUOVITA_DOMAIN}` on the api service (the backend's appsettings default is
  `*`, so the production override matters). Requests without a Host header and the bash
  `/dev/tcp` readiness check are still allowed.
- Health checks distinguish liveness from readiness: `/health` and `/api/health/live` are
  liveness (process up), `/api/health/ready` checks database + Orleans. Compose healthchecks,
  `deploy.sh` and `rollback.sh` gate on `/api/health/ready`; the worker healthcheck is process
  liveness via `/proc/*/cmdline` (compatible with `init: true`).
- The API image must expose `/health` on port 8080; the Compose healthcheck uses bash `/dev/tcp`
  because the .NET base image has no curl/wget.
- API and worker root filesystems are read-only. The API persists its DataProtection key ring in
  the `api-keys` named volume at `/keys` (see "API data-protection keys"); `/tmp` is tmpfs for
  ephemeral files only. The worker does not use DataProtection.
- `db` runs as uid 70 (the `postgres:17-alpine` user). Adjust the uid if a different image is pinned.
- The repo-root build context needs a root `.dockerignore` (`.git`, `node_modules`, `bin/obj`)
  once the backend Dockerfile builds from the root; otherwise image builds are slow and may copy
  local artifacts.

### Hardened Caddy (production TLS terminator)

The production candidate does not use the upstream `caddy:2.11.9-alpine` image directly: its
binary is built with Go 1.27.3 and carries 13 fixed HIGH CVEs (busybox/ssl_client, openssl QUIC
DoS, klauspost/compress zstd CVE-2026-116591, x/net DoS), and zstd (`encode zstd gzip` in
`Caddyfile.prod`) plus HTTP/3 make those paths Internet-reachable. `infra/caddy/Dockerfile`
builds the hardened image with the same two stages as `apps/landing/Dockerfile` (keep the two
Dockerfiles in sync):

- `caddy:2.11.9-builder-alpine@sha256:9b3b78b3...` with
  `CGO_ENABLED=0 xcaddy build v2.11.9 --replace golang.org/x/net=golang.org/x/net@v0.64.0
  --replace github.com/klauspost/compress=github.com/klauspost/compress@v1.20.2 --output /out/caddy`
- `caddy:2.11.9-alpine@sha256:003a9780...` + `apk upgrade --no-cache` + the rebuilt binary at
  `/usr/bin/caddy` (no landing dist).

The image keeps the upstream entrypoint conventions (command
`caddy run --config /etc/caddy/Caddyfile --adapter caddyfile`, workdir `/srv`, exposed ports
80/443/443udp/2019) but, like the landing image, defaults to the non-root user `10001:10001`;
`compose.prod.yaml` pins the same user, adds `NET_BIND_SERVICE` for 80/443 and mounts
`Caddyfile.prod` at `/etc/caddy/Caddyfile`.

Build and scan locally (no push):

```bash
docker build -f infra/caddy/Dockerfile -t duovita-caddy:ci .
docker run --rm -v //var/run/docker.sock:/var/run/docker.sock -v trivy-cache:/root/.cache/ \
  aquasec/trivy:0.70.0 image --scanners vuln,secret --severity HIGH,CRITICAL \
  --ignore-unfixed --exit-code 1 duovita-caddy:ci
```

`scripts/ops/ci-docker-build.sh` builds it as `duovita-caddy:ci` (CI adds a Trivy HIGH,CRITICAL
gate for that tag). `CADDY_IMAGE` in `infra/env.prod.example` references the hardened image with
an immutable tag or digest; `deploy.sh` rejects `:latest` and bare names.

Gate scope and residuals: the gate tolerates vulnerabilities without a fix (`--ignore-unfixed`;
at the time of writing one unfixed HIGH in `go-jose`, an ACME dependency, plus MEDIUMs). The
image deployed to a host is an operator-local build transferred with `docker save`/`docker load`
under an immutable tag, so it is not byte-bound to the scanned CI image and no registry digest
exists yet (NOT VERIFIED on a host). Before transferring, scan the exact tag you deploy and record
its image ID; after loading, compare the IDs and scan again:

```bash
docker build -f infra/caddy/Dockerfile -t duovita-caddy:0.1.0 .
docker image inspect --format '{{.Id}}' duovita-caddy:0.1.0 > duovita-caddy-0.1.0.image-id
# ... docker save / copy / docker load on the host ...
docker image inspect --format '{{.Id}}' duovita-caddy:0.1.0   # must equal the recorded ID
```

**NOT VERIFIED:** no registry exists yet, so no registry-pushed digest is pinned. The image must
be built and transferred to the host with `docker save`/`docker load` (see
`infra/env.prod.example`).

### Authentication and synthetic login

Production runs with `ASPNETCORE_ENVIRONMENT=Production`, so the backend's
`AllowSyntheticAuth` is **false**: `POST /api/auth/login` returns 403 and the production
candidate has **no default login path**. Real authentication is out of scope for 001.

`compose.prod.yaml` forwards `AUTH_ALLOW_SYNTHETIC_AUTH` (default `false`, documented in
`infra/env.prod.example`) as `Auth__AllowSyntheticAuth`. Until 2026-12-20 the variable was
documented but not forwarded, so setting it in `.env.prod` had no effect. `true` is an **opt-in
for an isolated, disposable host only**: it issues password-less admin-capable sessions and must
never be enabled on a public host or in a real `.env.prod`. `scripts/ops/prod-drill.sh` sets it in
its own generated drill env so the k6 authenticated scenario (POST `/api/auth/login`, GET
`/api/worlds`) can run through the production proxy; the same drill proves that anonymous API
access is refused (401) even with the opt-in enabled. The production default (`false` → login
403) is covered by the backend tests, not by the drill.

**Amendment for the TEST stand (owner decisions 2026-12-21 / 2026-12-22, Issues #44 / #46).** The
participant synthetic login may be enabled for the dedicated test domain because the stand has no
other participant login path and holds synthetic data only. `scripts/ops/deploy-test.sh` refuses
`AUTH_ALLOW_SYNTHETIC_AUTH=true` unless the operator passes `SYNTHETIC_AUTH_APPROVED=yes` and the env
file names the decision in `SYNTHETIC_AUTH_APPROVAL_REF`. The seeded `admin` login is a separate
operator capability and remains disabled on this public stand: `Auth__AllowSyntheticAdminAuth=false`
is forwarded explicitly, and the deploy script refuses `AUTH_ALLOW_SYNTHETIC_ADMIN_AUTH=true`.
Anonymous and participant `/api/*` requests use a low-volume, no-queue fixed window configured by
`API_RATE_LIMIT_PERMIT_LIMIT` and `API_RATE_LIMIT_WINDOW_SECONDS`; 429 responses include RFC 7807
Problem Details and `Retry-After`. No private values are committed. The production candidate
(`compose.prod.yaml`, `deploy.sh`, its guards and `infra/env.prod.example`) is unchanged: synthetic
admin authentication remains off.

### Image build notes

- `apps/landing/Dockerfile` runs `apk upgrade --no-cache`, so the final landing image depends on
  the Alpine package repositories **at build time**: the base images are digest-pinned, but the
  upgraded package versions (busybox, busybox-binsh, ssl_client, c-ares, curl, ca-certificates,
  mailcap) come from the Alpine 3.24 repositories during the build, not from a digest. Builds
  need egress to the Alpine CDN, and a rebuild can pick newer package versions. The Caddy binary
  itself is built from the pinned builder image with pinned module replacements (see the
  Dockerfile).
- The `--only-upgrade perl-base` lines in the three .NET Dockerfiles
  (`src/DuoVita.Api/Dockerfile`, `src/DuoVita.Worker/Dockerfile`,
  `src/DuoVita.Migrations/Dockerfile`) exist only to clear 6 MEDIUM perl-base CVEs in the
  aspnet base image. They are **not** a general package upgrade: every other package stays at
  the base image version.

### Rollback

```bash
APPROVAL=yes bash scripts/ops/rollback.sh .env.prod.previous
```

The script takes a fresh encrypted logical backup (requires `BACKUP_PASSPHRASE`), switches
`API_IMAGE`/`WORKER_IMAGE`/`MIGRATIONS_IMAGE` to the previous immutable references, recreates the
services and health-checks. A destructive schema migration requires restoring the matching backup
instead of an image-only rollback.

### Production-profile drill (disposable)

`scripts/ops/prod-drill.sh` deploys the production candidate with the documented procedure on a
**disposable** Docker host — locally on Docker Desktop, in CI on a GitHub `ubuntu-latest` runner —
under the Compose project `duovita-drill` (the dev stack `duovita-dev` is never touched) and records
evidence under `test-results/prod-drill/` (gitignored). Synthetic values only; the `APPROVAL=yes`
it passes to `deploy.sh` is explicitly **not** a production approval.

**Exposure.** The drill's Compose override binds the published ports to `127.0.0.1` only
(`ports: !override` with `127.0.0.1:80:80`, `127.0.0.1:443:443`, `127.0.0.1:443:443/udp`; Compose
merges plain `ports` lists as a union with the production 0.0.0.0 bindings, so `!override` — Docker
Compose ≥ 2.24 — is required, and the drill asserts exactly three loopback-bound entries against
`docker compose config` before anything starts; see `ports.txt`), because the drill enables the
synthetic password-less admin login (`AUTH_ALLOW_SYNTHETIC_AUTH=true`) inside the drill project: the
CI runner is isolated, but a local run would otherwise expose the drill API to the LAN for the two
minutes of the drill. The synthetic login exists only in the drill project; teardown removes every
container, volume, network and temp directory. Production keeps synthetic auth off and publishes on
all interfaces behind its firewall.

What it proves (exit 0 only if every check passes):

- `deploy.sh` + `compose.prod.yaml`: `DEPLOY PASS` on `https://drill.duovita.local/api/health/ready`
  with strict TLS; `compose ps` shows api/worker/caddy/db healthy and `migrate` exited 0;
  `docker inspect` confirms the declared memory/CPU limits (db 1280M/0.75, api 1792M/1.25,
  worker 768M/0.50, caddy 128M/0.25) and the runtime uids (70, 1654, 1654, 10001);
  `RestartCount=0` and `OOMKilled=false` after deploy and after load.
- HTTPS through the production Caddy routing: `/health`, `/api/health`, `/api/health/ready`,
  `/api/health/live` → 200 with the drill root CA (`curl --cacert ... --resolve`), HTTP → HTTPS
  redirect (308), HSTS header, anonymous `GET /api/worlds` → 401, and the same request without the
  CA fails verification (curl exit 60).
- Synthetic application data through the production proxy with the synthetic login (cookie
  sessions): alice proposes and bob confirms one purchase in `demo-world-1` (`POST
  /api/worlds/demo-world-1/purchases`, then `.../purchases/{id}/confirm`, each with an
  `Idempotency-Key` header). The drill FAILs unless `Worlds`, `Purchases` and `OutboxEvents` have
  rows before the backup.
- `backup.sh` on the deployed stack (`BACKUP_PASSPHRASE`, `REQUIRE_OFFSITE=0`: local drill, no
  offsite copy), checksum verification, openssl decryption and `pg_restore` into a disposable
  PostgreSQL container; row counts of every `public` table must be identical between the drill DB
  and the restored DB (13 tables / 38 rows on the recorded run) and the confirmed purchase must
  exist with status `confirmed` in the restored database.
- Resource usage under the k6 full smoke profile (`tests/load/k6/smoke.js`, 13 VUs / 30 s, strict
  TLS via `SSL_CERT_FILE`; k6 pinned as `grafana/k6:1.0.0@sha256:f21270290d70…`): the published
  ports are loopback-only, so k6 joins the drill's Compose
  `frontend` network with `--add-host drill.duovita.local:<caddy container IP>` and measures through
  the production proxy exactly like an external client (no host-gateway attempt). Topology note:
  api/worker also attach to `frontend` in production (egress), so k6 could technically reach
  `api:8080` directly but never does (BASE_URL only); db is unreachable (backend network only).
  `docker stats` is sampled every 5 s into `docker-stats.csv`: per-container CPU/memory peaks, the
  sum of memory peaks against the 6 GB target and the Compose limit sum, and the k6 summary
  (iterations, `http_req_failed`, p95). Thresholds: no restart/OOM, `http_req_failed` ≤ 1%,
  p(95) ≤ 500 ms, at least 10 stats samples, k6 exit 0.
- Teardown always (`down -v --remove-orphans` for `duovita-drill` only, temp dirs removed): no
  drill containers, volumes or networks remain and the dev stack is still healthy.

What it does NOT prove: public ACME issuance, real VM provisioning, the offsite pgBackRest
restore, Ansible or OpenTofu execution, and the absolute capacity of a 4 vCPU/6 GB VPS when the
Docker host is larger (`host.txt` records the host; only the per-container limits are enforced).

Run locally (Git Bash on Windows or any Linux shell; the images must exist locally):

```bash
bash scripts/ops/ci-docker-build.sh          # builds duovita-{api,worker,migrations,caddy}:ci
bash scripts/ops/prod-drill.sh               # about 2 minutes; exit 0 = PROD DRILL PASS
```

The drill reads Compose `config --format json` through `json_get` (jq, then python3, then node) and
runs a parser self-test before anything is deployed, so a broken parser fails closed. The local
evidence below was produced on Windows with a user-local jq 1.7.1 on `PATH` (logged as
`JSON parser: jq`); the Linux runner path of the script (Caddy data/config directories owned by
uid 10001 with mode 0751, `sudo -n` copy of the drill root CA for the unprivileged health-check
curl, `sudo -n rm -rf` fallback in teardown, k6 `--user "$(id -u):$(id -g)"`) was verified by
reading only — the CI `prod-drill` run is the proof.

**CI flow (FR-005: immutable images without a registry; owner decision 2026-12-20).** The
`docker-build` job builds the five fixed `:ci` tags, runs every Trivy scan and only afterwards exports
them with `scripts/ops/ci-docker-export.sh`: one `docker save | gzip` tarball per image plus
`SHA256SUMS` (verified with `sha256sum -c`) and `images.lock.json` (tag, image ID, repo digests,
tarball, sha256, size, source revision, Docker engine/os/arch, archive format) under `build/images/`,
uploaded as the `duovita-images-<commit sha>` artifact (30 days). A failed scan never publishes
images because the export step has no `if: always()`. The `prod-drill` job (`needs: docker-build`,
ubuntu-latest, `timeout-minutes: 30`) downloads that artifact, runs `sha256sum -c`, loads only the
tarballs listed in `SHA256SUMS` (`gunzip -c <tarball> | docker load`), asserts the five `:ci` tags
exist and that every loaded image ID equals the `imageId` recorded in `images.lock.json` (jq), then
runs `scripts/ops/prod-drill.sh` without rebuilding anything; its evidence is uploaded as `prod-drill`
(14 days, `if: always()`). `ci-summary` requires `prod-drill` to succeed (only `native-ios` may be
skipped). The CI job itself is NOT VERIFIED until the workflow has run on the committed revision.

**Transferring images to a host.** Download the `duovita-images-<sha>` artifact, then on the host:

```bash
sha256sum -c SHA256SUMS                                   # every tarball must print OK
for f in *.tar.gz; do gunzip -c "$f" | docker load; done   # "Loaded image: duovita-<name>:ci"
docker image inspect --format '{{.Id}}' duovita-caddy:ci   # must equal images.lock.json imageId
```

Reference the immutable tag in `.env.prod` (`API_IMAGE`, `WORKER_IMAGE`, `MIGRATIONS_IMAGE`,
`CADDY_IMAGE`) and deploy with the procedure above plus `IMAGES_LOCK=images.lock.json` so that
`deploy.sh` refuses any image whose local ID differs from the recorded `imageId`;
`PULL_POLICY=missing` leaves locally loaded images untouched. A fresh lock also carries the pinned
PostgreSQL entry (`tarball: null`, `digestSource: "pulled"`), so it covers all five image variables;
`digestSource` labels every digest list honestly (`local` = mirrors the local image ID, `pulled` =
registry pull by that digest, `registry` = real registry digests, `none` = no digests). The
`localRepoDigests` entries in the
lock are not pullable digests: under the containerd image store they merely mirror the local image
ID because no registry exists, so never paste them into `.env.prod`. `images.lock.json` records the
archive format per image: Docker Engine 25+ with the containerd image store (Docker Desktop 29
locally) emits **OCI layout** archives (`oci-layout` + `index.json`, plus a compatibility
`manifest.json`), and loading those needs **Docker Engine 25 or newer**; the legacy Docker archive
(`manifest.json` without `oci-layout`) loads everywhere. Cross-engine load compatibility (older
engines, Podman) is NOT VERIFIED — check `archiveFormat` before transferring to an older host.
The two image stores also *name* the same image differently: the CI runner's containerd store recorded
the OCI manifest digest as the image ID (a containerd setup with buildx attestations, e.g. Docker
Desktop, may record an image-*index* digest instead), the classic store (`overlay2`) reports the
config digest after `docker load`. `images_lock_check.py` therefore accepts a local image whose ID is
not a lock `imageId` only through the export archive next to the lock: the tarball must hash to the
locked `sha256`, its OCI `index.json` must carry the locked manifest digest, that manifest's config
digest must be the local image ID, and the manifest and config blobs must hash to their digests.
On a classic-store host the tarballs must therefore stay next to `images.lock.json` in the export
directory, also for `LOAD_IMAGES=no` re-runs. Legacy archives, image-index-typed lock IDs and
archives whose top-level index only wraps the image manifest in a nested index cannot be proven
that way and stay refused.

**Internal-CA substitution.** Production issues public certificates through ACME, which cannot
happen on a disposable host. The drill derives its Caddyfile from `infra/Caddyfile.prod` at run
time with exactly one change — `tls internal` is inserted as the first directive of the site
block (verified with `diff`: one line added, none removed, plus `caddy validate`); the derived file
is mounted in place of the production file through a Compose override passed to `deploy.sh` via
`COMPOSE_OVERRIDE`. Everything else (headers, routing, hardening) is the production file. Caddy's
root CA is exported from the data directory (`caddy/pki/authorities/local/root.crt`) and used by
curl (`--cacert`) and k6 (`SSL_CERT_FILE`). On Windows the Git Bash curl is a Schannel build that
cannot check the revocation of the internal leaf, so the drill adds `--ssl-no-revoke` there; chain
and host name verification stay strict (the negative check proves it).

Artifacts: `deploy.log`, `compose-ps.txt`, `container-limits.txt`, `ports.txt`, `https-checks.txt` plus response
bodies/headers, `caddy-root-ca.pem`, `Caddyfile.drill` + `Caddyfile.diff`, `backup/` (encrypted
dump + `.sha256`), `db-counts-*.txt`, `docker-stats.csv` + `docker-stats-peaks.txt`,
`k6/k6.log` + `k6/k6-summary.json`, `host.txt`, `drill.env` (synthetic values only).

### API data-protection keys (session cookies)

The API's synthetic cookie authentication (`src/DuoVita.Api/Auth/CookieAuthenticationSetup.cs`) is
protected with ASP.NET Core DataProtection. By default the key ring lives under `HOME`
(`~/.aspnet/DataProtection-Keys`); with a read-only root and a tmpfs `/home/app` it died with the
container, so after `docker compose restart api` every existing cookie session returned 401
(reproduced 2026-12-19 20:01 MSK). Both Compose files now set `DataProtection__KeyDirectory=/keys`
(config `DataProtection:KeyDirectory`, application name `DuoVita`) and mount the named volume
`api-keys` at `/keys` (`duovita-dev_api-keys` / `duovita_api-keys`). Only the API consumes
DataProtection: `src/DuoVita.Worker` and `src/DuoVita.Infrastructure` contain no DataProtection or
authentication usage, so the worker gets no key volume.

- **Not part of pgBackRest.** pgBackRest backs up PostgreSQL only. Losing the key ring is no data
  loss: existing cookies can no longer be decrypted, every client gets 401 and must log in again.
- **Must survive deploy/rollback.** `deploy.sh` (`compose up -d --wait`) and `rollback.sh`
  (`compose up -d --force-recreate`) recreate containers, not volumes, so the same `api-keys` volume
  is reused. Never run `docker compose down -v` or `docker volume rm` in production.
  (`scripts/ops/openapi-drift.sh` runs `down -v` only against the synthetic dev stack it started.)
- **Ownership.** Docker copies the image's `/keys` ownership (`src/DuoVita.Api/Dockerfile`:
  `mkdir -p /keys && chown $APP_UID:$APP_UID /keys`, 1654 in .NET 10) into the new named volume;
  verified locally: `/keys` is `1654:1654` and the key file is written by `app`. If `API_UID`/`API_GID`
  differ from the image's `APP_UID`, the API cannot persist keys — keep them equal, or use a bind
  mount instead: `install -d -o <API_UID> -g <API_GID> -m 0700 /var/lib/duovita/api-keys` and mount
  it at `/keys` (bind mounts get no image-provided ownership). Bind-mount variant: NOT VERIFIED.
- **Backup.** Key files are secrets (they decrypt/forge session cookies). Back them up only to the
  same encrypted, access-controlled location as other secrets, e.g.
  `docker run --rm -v duovita_api-keys:/keys:ro -v "$PWD":/backup alpine tar -C /keys -czf /backup/api-keys.tgz .`
  A backup avoids forced re-login after a host rebuild; it is not required for data recovery.
  Restore: stop `api`, create the volume, extract with `API_UID:API_GID` as owner, start `api`.
  Backup/restore of the keys: NOT VERIFIED.
- **Single host only.** Sharing one key ring between several API hosts is not implemented (no shared
  repository or key encryption); NOT VERIFIED. Compose runs one API container.

Runtime proof (synthetic dev, 2026-12-19 20:14 MSK): `POST /api/auth/login` 204 → `/api/auth/me` 200
→ `docker compose restart api` → `/api/auth/me` with the same cookie jar 200; the same
`key-*.xml` stayed in `/keys`. See Evidence.

## Shared-host test stand

Owner decision 2026-12-21 (Issue #44): a **TEST** stand of the production candidate on the existing
shared host under `test.duovita.ru`. The host already serves other sites through a host-level Caddy
and a host PostgreSQL 17; the stand reuses both and must not change anything of the other sites.
It follows the host's shared-server guide: an application-only Compose project under
`/opt/<project>`, one `127.0.0.1:<port>` per container, a site file in the shared Caddy and a
dedicated database and role on the host PostgreSQL. Synthetic data only; the stand is never the
production candidate, and its only host is `test.duovita.ru` (`AllowedHosts`). The deployed revision
must be an accepted commit with a successful required CI run; the images are the ones that CI
exported (verified by image ID, see below).

| Path | Purpose |
|---|---|
| `infra/test/compose.test.yaml` | Application services only: `migrate`, `api`, `worker`, `web`. No database and no reverse-proxy container, no `networks:` (the project's default network), every published port on `127.0.0.1`, the host PostgreSQL through `host.docker.internal`, `pull_policy: never` with immutable `*_IMAGE` references, the production hardening (non-root, read-only root, all capabilities dropped, memory limits) and the same `api-keys` volume. `migrate` replaces the entry point (`entrypoint: ["sh", "-c", "$MIGRATIONS_COMMAND"]`), so the command really runs once. |
| `infra/test/env.test.example` | Env template: `/opt/<project>/deploy/.env`, `chmod 600`, owned by the deploy user, never in Git (the script refuses a tracked env file). |
| `infra/test/Caddyfile.web` | Caddy config of the `web` container (mounted read-only): the landing site at `/` and the web client at `/app/` (SPA fallback). Static only: nothing is proxied and `/openapi` stays internal. Its `/app` block is identical to `infra/Caddyfile` (pinned by `scripts/tests`). |
| `infra/test/duovita-test.caddy` | Site file of the host-level Caddy: `/health`, `/api/*` and `/hubs/*` go to the api loopback port, everything else to the web loopback port; TLS is issued by the host Caddy. Read its three variables from the Caddy service environment (`/etc/caddy/env`). |
| `scripts/ops/deploy-test.sh` | Guarded deploy of this Compose project only: refuses without `APPROVAL=yes`; refuses unknown arguments, a dirty checkout of `infra/test`/`scripts/ops`, a `.git` Git cannot read, env files tracked by Git and any env-file key that is not a stand variable; validates the project/domain/ports/image roles, canonical synthetic-participant posture, disabled synthetic-admin posture and positive rate-limit values; optionally verifies CI tarballs against `SHA256SUMS`, loads and retags them; requires the lock's full `sourceRevision` to equal `HEAD` in a checkout and verifies every local image ID against `images.lock.json` before anything starts. Deploy mode runs `compose up --wait`. `--check` is also read-only and requires the exact same revision/image/config checks, then proves loopback/public health, strict TLS, public admin login 403, rate-limit 429 plus `Retry-After`, and successful recovery. No secrets are printed. It never edits Caddy, PostgreSQL, `pg_hba.conf`, `listen_addresses` or the firewall. Its behaviour is pinned by `scripts/tests/test_deploy_test_script.py`, which drives it against fake `docker`/`curl` tools. |

The web image (`apps/landing/Dockerfile`) additionally builds the web client with
`VITE_BASE_PATH=/app/` and ships it as `/srv-app` next to the landing (`/srv`); `/api` and `/hubs`
stay at the origin root. The default client build (base `/`) used by the dev stack, `vite preview`
and the native shells is unchanged (`apps/client/README.md` "Base path").

### Operator procedure (host, with human approval)

Host prerequisites: Docker Engine with the Compose v2 plugin, `git`, `curl`, `python3`, `sha256sum` and
`gunzip` on `PATH` (`jq` is not needed); all present on the host, verified 2026-12-21.

1. **DNS.** `test.duovita.ru` points to the host; the host firewall already admits 80/443 (the
   shared Caddy terminates TLS for every site).
2. **Database and role** on the host PostgreSQL 17, least privilege: the role owns its database
   and nothing else. The containers reach it through `host.docker.internal` as the shared-server
   guide prescribes; the guide's prerequisites must already hold (the server accepts connections
   from Docker containers). This step changes neither `pg_hba.conf` nor `listen_addresses`; if the
   connection is refused, that is a blocker to report, not a setting to change.
   The password appears in the `CREATE ROLE` statement, so first confirm that the server does not log
   statements (`sudo -u postgres psql -Atc 'show log_statement'` must print `none` and `show
   log_min_duration_statement` must print `-1`; both do on this host, verified 2026-12-21), check that the
   role does not exist yet (a *failed* statement is logged with its text there,
   `log_min_error_statement=error`) and pass the statement through `psql` stdin, never on a command line.
   ```sql
   CREATE ROLE duovita_test LOGIN PASSWORD '<long random password>';
   CREATE DATABASE duovita_test OWNER duovita_test;
   ```
3. **Project directory.** Check out the accepted revision (the deploy script, the Compose file and
   `Caddyfile.web` are read from it) into `/opt/duovita-test/` (the checkout root *is* the project
   directory), copy `infra/test/env.test.example` to `/opt/duovita-test/deploy/.env` (`chmod 600`,
   owner = the deploy user; `.env` files are git-ignored) and fill every value: two free loopback ports
   (`APP_PORT`, `API_PORT`), the database values, the domain and the image references from step 4;
   `SYNTHETIC_AUTH_APPROVAL_REF` when participant synthetic login is enabled. Keep
   `AUTH_ALLOW_SYNTHETIC_ADMIN_AUTH=false` and positive `API_RATE_LIMIT_PERMIT_LIMIT` /
   `API_RATE_LIMIT_WINDOW_SECONDS` values from the reviewed test-stand template. Keep `DUOVITA_PROJECT=duovita-test`
   (the script accepts only `duovita-test` or `duovita-test-<suffix>`: the name scopes every container,
   network, volume and `--remove-orphans`), `DUOVITA_DOMAIN` a lowercase host name, and only the keys of
   the template — any other key (operator variables, `PATH`, `LOCK_CHECK`, ...) is refused. Keep
   `WEB_CADDYFILE=./Caddyfile.web`: Compose resolves it against the Compose file's directory
   (`infra/test/`), and the script refuses a path that is not an existing file.
4. **Images from the green CI run of that revision.** Download the `duovita-images-<sha>` artifact
   into `/opt/duovita-test/images/` (`duovita-*.tar.gz`, `SHA256SUMS`, `images.lock.json`).
   `LOAD_IMAGES=yes` makes the script verify every tarball against `SHA256SUMS`, `docker load` it
   and retag it to `<repo>:<12-character source revision>` (for example `duovita-api:0ca56a38f9e2`);
   the lock records that revision. Put those tags into `API_IMAGE`, `WORKER_IMAGE`,
   `MIGRATIONS_IMAGE` and `WEB_IMAGE` (never `latest`). Before any container starts the script
   compares the local image IDs with the lock: a different image is refused.
5. **Caddy site.** Copy `infra/test/duovita-test.caddy` to `/etc/caddy/sites/`, add
   `DUOVITA_TEST_DOMAIN=test.duovita.ru`, `DUOVITA_TEST_PORT=<APP_PORT>` and
   `DUOVITA_TEST_API_PORT=<API_PORT>` to `/etc/caddy/env` (the systemd `EnvironmentFile`; values with `$`,
   spaces or quotes must be single-quoted). Validate exactly the way the service loads its environment —
   the host guide forbids sourcing that file in a shell, because a shell expands `$` inside values —
   then reload and check the journal. Nothing else in the host Caddy changes; the top-level `Caddyfile`
   already imports `/etc/caddy/sites/*`.
   ```bash
   sudo systemd-run --wait --pipe --quiet -p EnvironmentFile=/etc/caddy/env caddy validate --config /etc/caddy/Caddyfile
   sudo systemctl reload caddy
   sudo journalctl -u caddy -n 30 --no-pager
   ```
   The DNS `A` record must point at the host before this reload; the host Caddy issues the Let's Encrypt
   certificate on the first request.
6. **First start** (before the site exists: `CHECK_PUBLIC=no`; afterwards run with the public
   check). From the project directory `/opt/duovita-test/`:
   ```bash
   APPROVAL=yes LOAD_IMAGES=yes CHECK_PUBLIC=no \
     IMAGES_DIR=/opt/duovita-test/images ENV_FILE=/opt/duovita-test/deploy/.env \
     bash scripts/ops/deploy-test.sh
   ENV_FILE=/opt/duovita-test/deploy/.env bash scripts/ops/deploy-test.sh --check   # loopback + https://test.duovita.ru (strict TLS)
   ```
   The script ends with `TEST STAND PASS` only when the lock proves the exact revision/image IDs;
   `/api/health/ready`, `/`, `/app/` and an `/app/` deep link answer on loopback and (when enabled)
   through the host Caddy with strict TLS; `/openapi` is not public; public admin login returns 403;
   the configured low-volume limit returns 429 with `Retry-After`; and the same client recovers with
   200 after that window. The loopback API check sends `Host: $DUOVITA_DOMAIN` explicitly: the API
   accepts only that host (`AllowedHosts`) and answers an IP `Host` header with 400, while the
   container health check (HTTP/1.0 without a `Host` header) stays allowed.
7. **Synthetic login (owner decision, this stand only).** `AUTH_ALLOW_SYNTHETIC_AUTH=true` enables
   participant fixtures in the env file together with
   `SYNTHETIC_AUTH_APPROVAL_REF=<who decided, when, where>`; the operator passes
   `SYNTHETIC_AUTH_APPROVED=yes` in the shell environment. The independent
   `AUTH_ALLOW_SYNTHETIC_ADMIN_AUTH` must stay `false`; the public script refuses any other value.
8. **Verify from the Internet** and record the evidence below: the three URLs with a publicly
   trusted certificate, `docker compose ... ps` (healthy), the images proven against the lock
   (`images_lock_check.py`: by image ID, or on a classic-store host through the verified export
   archive), and every pre-existing site of the host still answering as before.
   Items that cannot be checked are reported as NOT VERIFIED, never as passed.

**Updates and rollback.** A new accepted revision repeats steps 3–6 with its CI artifact and tags
(`LOAD_IMAGES=yes`), then runs `deploy-test.sh --check`; the `api-keys` volume survives, so sessions
stay valid. Before an update, record the accepted revision, `images.lock.json`, image IDs and a
logical database backup when schema compatibility requires it. Rollback is a separately approved
operator action: return to the previously accepted checkout, use that revision's matching artifact
and env references, run `deploy-test.sh` with `LOAD_IMAGES=yes`, and rerun `--check` (including
strict TLS, admin 403 and 429 recovery). An image-only rollback is allowed only when the previous
images are compatible with the current schema; for destructive or incompatible migrations restore
the matching database backup first. Record the previous/current revisions, digests, checks and
rollback result (or **NOT VERIFIED**) rather than claiming evidence from source alone.
**Leave the deployed revision's verified artifact in `images/` after every deploy**: on 2026-12-22
the stand still held the stale 2026-12-21 artifact (`cad619151fa0…`) while running `cf86fb1b4b47…`,
so `--check` refused (lock revision ≠ checkout HEAD) and the running images were unprovable until
the current artifact was installed (Issue #55). The first controlled rollback/roll-forward
rehearsal (previous revision `2e97cda1aeb3…`, image-only, additive fixture migration) was executed
on 2026-12-22 with the guarded script from a temporary worktree of the previous checkout, its
verified CI artifact and a previous-env file: both deploys ended in `TEST STAND PASS` (65 s / 64 s),
app state and row counts matched the baseline at every step — full commands, timestamps and
digests in [`infra/test-stand-rehearsal-2026-12-22.md`](test-stand-rehearsal-2026-12-22.md).

**Teardown.** This project only: `docker compose --env-file deploy/.env -f infra/test/compose.test.yaml
down` (never `-v` while the stand is kept), remove the site file, validate and reload Caddy; dropping
the database and role is a separate, approved step.

**Deviations from the host guide, deliberate.** The guide models one published port per project; the
stand publishes two (`APP_PORT` static web, `API_PORT` API) because the host Caddy routes `/health`,
`/api/*` and `/hubs/*` around the static web front straight to the API (one hop, as in the production
candidate). The guide's `<project>` database/role name would contain a hyphen (`duovita-test`); the
stand uses `duovita_test` (PostgreSQL identifiers, enforced by the script). The guide's checklist item
"a backup job for the database" is not part of this slice: the stand holds synthetic data only
(follow-up, owner decision).

**Host facts verified read-only on 2026-12-21 (Debian 13, Docker 29.9.3, Compose v5.7.0, Caddy v2.11.9,
PostgreSQL 17.12).** The top-level `Caddyfile` is `import /etc/caddy/sites/*`; the unit loads
`EnvironmentFile=/etc/caddy/env`. Ports `8081`-`8083` and `8025` are taken by the other projects, so the
template defaults to `8084`/`8085`. `pg_hba.conf` admits `172.16.0.0/12` with `scram-sha-256` and UFW
allows `5432/tcp` from that range only, but `listen_addresses` is the fixed list
`127.0.0.1,172.17.0.1,172.18.0.1,172.19.0.1`. A new Compose project gets a new bridge gateway outside that
list, which is why the template maps `host.docker.internal` through `host-gateway`: on this host that
resolves to the default bridge gateway `172.17.0.1`, where PostgreSQL listens. Proven from a container on a
throw-away user-defined network: `getent hosts host.docker.internal` → `172.17.0.1`, TCP 5432 OPEN. No
host setting had to change. If the daemon's `host-gateway-ip` is ever changed, the stand loses its
database route — report it, do not edit `listen_addresses`.

**Status (2026-12-21).** Repository part complete and covered by `scripts/tests`
(`test_shared_host_test_stand.py` for the properties, `test_deploy_test_script.py` for the deploy
script's behaviour, `test_images_lock_check.py`) and the client tests. First host run 2026-12-21
(operator = coordinator under the owner's approval of this session): project directory, checkout,
env file, database and role created; the export of accepted commit `2f06bc01` (push run 50906386006)
transferred, checksums and revision link verified, images loaded and retagged; the Caddy site installed
with a validated configuration and the three other sites byte-identical before and after the reload.
The deploy then stopped at the lock check - fail-closed, nothing started - because the runner's
containerd store and the host's classic store name the same image differently (manifest vs. config
digest). The chain was proven by hand on the host (every verified tarball's manifest digest equals the
lock, its config digest equals the loaded image ID) and `images_lock_check.py` now performs exactly that
proof; the new checker accepted the four stand images on the host and refused a wrong image under the
API tag and a truncated tarball. The second run, with the export of the accepted commit below, deployed
the stand.

**Deployed 2026-12-21** (operator run, coordinator under the owner's approval; the record that step 8
asks for). Revision `cad619151fa0d1bc27816db016ad135974c665ce` (accepted tree `352e6bf4`, PR #45; push run
[50917382639](https://github.com/duo-vita/duovita/actions/runs/50917382639) success, CodeQL run
[50917382211](https://github.com/duo-vita/duovita/actions/runs/50917382211) success, pull_request run
[50917392120](https://github.com/duo-vita/duovita/actions/runs/50917392120): 13 of 15 jobs success on the
first attempt; the native iOS job was cancelled by GitHub for macOS runner capacity - annotation "The job
was not acquired by Runner of type hosted even after multiple attempts" - and the CI summary job therefore
failed; the rerun (attempt 2) ended the same way, the iOS job cancelled again after 15 minutes in the
queue (23:16Z) and the CI summary job failed again, so native iOS on this revision is NOT VERIFIED and a
further rerun is needed before the pull request can be merged). Images: the artifact
`duovita-images-cad619151fa0d1bc27816db016ad135974c665ce` of that push run (SHA256SUMS OK locally and on
the host, lock `sourceRevision` == the checkout's HEAD). Host facts: Debian 13, Docker 29.9.3 (classic
`overlay2` store), Compose v5.7.0, Caddy 2.11.9, PostgreSQL 17.12. Procedure steps 2-4: database
`duovita_test` owned by the login role `duovita_test` (no superuser, createdb or createrole);
`/opt/duovita-test` with the checkout, `deploy/.env` (mode 600, the 21 stand keys) and `images/`. Step 5:
`/etc/caddy/sites/duovita-test.caddy` plus `DUOVITA_TEST_DOMAIN/_PORT/_API_PORT` in `/etc/caddy/env`,
"Valid configuration", reload; the three co-tenant sites of the shared host (hostnames withheld from this
public repository; kept in the operator's notes) answered byte-identically before the change and after
the deploy. Measurement: from the host, minutes apart, `curl -s --max-time 15 https://<site>/` as the
status and the sha256 of the body (bash character count in brackets) - 200 / `0d1b56518bcc2d74` [1339],
200 / `683395b76c909dfe` [12737], 200 / `214ace943166d6f2` [11051]; only the before/after equality from
that one vantage point is claimed (a reviewer measuring from elsewhere received different bodies). Step 6:
`APPROVAL=yes LOAD_IMAGES=yes CHECK_PUBLIC=no SYNTHETIC_AUTH_APPROVED=yes IMAGES_DIR=/opt/duovita-test/images
ENV_FILE=/opt/duovita-test/deploy/.env bash scripts/ops/deploy-test.sh` -> exit 0: images loaded and
retagged to `:cad619151fa0`; the lock check accepted all four role images *through the verified export
archives* (locked manifest digests `c716e77a...`, `bb817691...`, `ce330b57...`, `f33f4f70...`; local
config digests `b25d2423...`, `51aa7f5a...`, `925fe20e...`, `a008f5db...`); migrations exit 0 ("DuoVita
schema is ready"); api, worker and web healthy; loopback gates ready / landing / `/app/` / deep link OK,
OpenAPI 404. `--check` with the public gate (strict TLS through the host Caddy) -> exit 0. Steps 7-8 from
the Internet: `/`, `/app/`, `/app/some/deep/route`, `/api/health/ready`, `/api/health/live` 200 with
certificate verification OK (Let's Encrypt, `CN=test.duovita.ru`, valid to 2027-03-21, TLS 1.3);
`/openapi/v1/generated.json`, `/swagger/v1/swagger.json`, `/metrics` 404; HSTS, `nosniff`,
`X-Frame-Options DENY`, `Referrer-Policy` and `Permissions-Policy` present, no `Server` header (Caddy's
`Via: 1.1 Caddy` is present); `http://` -> 308 `https://`; anonymous `/api/me` and `/api/worlds` 401.
Synthetic login by the recorded owner decision: `POST /api/auth/login {"userName":"alice"}` 204 with the
cookie `duovita.auth` (`secure; samesite=lax; httponly`) -> `/api/auth/me` 200 (alice, participant) and
`/api/worlds` 200; unknown user 401. `AllowedHosts`: a wrong `Host` on the API's loopback port -> 400;
through the public listener the host Caddy answers an unmatched host with an empty 200 (no site is routed,
the API never sees that request) and refuses an unknown SNI at the TLS handshake. Container spot check on
`duovita-test-api-1`: user `1654:1654`, read-only root, all capabilities dropped, no-new-privileges, 1 GiB
limit. Created on the host: the four containers with their logs, the Compose project's default network,
the volume `duovita-test_api-keys`, the loaded images, the certificate Caddy issued for the domain, the
site file, three env lines, the database and role, `/opt/duovita-test` - nothing else; no other project's
files, the top-level Caddyfile, `pg_hba.conf`, `listen_addresses` or UFW were changed; the superseded
`2f06bc01` image tags were removed. NOT VERIFIED on the stand: in-browser routing under `/app/` by hand
(deep links serve the SPA document; a real browser session is pending), the update/teardown drill, a
database backup of `duovita_test`.

**Known residuals.** (1) Cross-store image naming is handled by the archive proof described above
(verified on the host 2026-12-21); what is NOT VERIFIED is the proof's behaviour on a *containerd*
host loading these archives (there the image ID equals the lock entry directly and the archive is not
consulted) and on any engine other than Docker 29. An `imageId` that is an image-index digest
(buildx attestations) is refused rather than proven. The production `scripts/ops/deploy.sh` and the
prod drill still compare image IDs strictly, so they would stop fail-closed on a classic-store host
until the same proof is ported (production owner; out of this slice). (2) The router
`basename` under `/app/` is covered by the image/Caddy checks (deep links serve the SPA document) but not
by an automated in-browser test, nor by hand in a real browser on the stand (NOT VERIFIED,
pending). (3) The production
`scripts/ops/deploy.sh` lower-cases `AUTH_ALLOW_SYNTHETIC_AUTH` without trimming whitespace (found by
the Issue #44 reviews); its approval guard needs the same canonicalisation in a separate change.
(4) On the stand the synthetic password-less login also covers the seeded `admin` demo user, and the
host Caddy applies no rate limit to `/api/*` (containers are bounded by CPU/memory limits; the shared
PostgreSQL and disk are not) - owner follow-up: decide whether the stand needs a request rate limit.

## Backup and restore

See `infra/backup/README.md`. Production uses pgBackRest with WAL archiving to an independent,
encrypted S3-compatible repository; the passphrase and keys live in a secret manager. The local
`scripts/ops/restore-drill.sh` verifies logical dump/encrypt/decrypt/restore with synthetic data.
The pgBackRest/offsite restore itself is not verified yet. A stand-level rehearsal of the same-host
logical backup/restore of `duovita_test` (pg_dump custom format, 84 TOC entries, restore into a
scratch database `duovita_test_restore` owned by the stand role, row counts and content digests
matched for every table, scratch dropped) passed on 2026-12-22 —
[`infra/test-stand-rehearsal-2026-12-22.md`](test-stand-rehearsal-2026-12-22.md); it does not close
the encrypted independent offsite requirement above.

## Provider and provisioning

The provider is not selected. `infra/tofu` defines the adapter interface and a placeholder; no
provider block, credentials or resources are fabricated. After a legal/region/provider decision,
implement `infra/tofu/providers/<provider>.tf` and apply only with human approval. Provision the
host with `infra/ansible/playbook.yml` (SSH, ufw, unattended-upgrades, Docker, fail2ban). The
playbook fails fast when `duovita_allowed_ssh_cidrs` is empty; there is no allow-SSH-from-anywhere
fallback.

## CI

`.github/workflows/ci.yml` runs: agent catalog (`scripts/check-agents.py`), .NET build + test
(with Docker for Testcontainers), web install/typecheck/test/build, Playwright e2e (chromium,
firefox), OpenAPI drift (regenerate + normalized diff against `contracts/openapi.json`), Docker
build (no push) + Trivy image scans, Compose smoke, k6 smoke, the native Android and iOS (simulator) builds, the production-profile drill on the exported images, and security jobs: Trivy filesystem
vulnerability scan of the lockfiles gating HIGH,CRITICAL, Trivy secrets/misconfig gating
HIGH,CRITICAL (`exit-code: 1`). A `policy` job opens the run and a final `CI summary` job fails it unless every required job succeeded (both described below). Every
`actions/checkout` uses `persist-credentials: false`; `aquasecurity/trivy-action` is pinned to
commit `ed142fd0673e97e23eac54620cfb913e5ce36c25` (v0.36.0); the API image gets an SPDX SBOM
artifact. No secrets are used. Image gates (api, worker, landing, hardened Caddy, migrations) scan
`--scanners vuln,secret --severity HIGH,CRITICAL --ignore-unfixed --exit-code 1`.

**CodeQL and `actions/dependency-review-action` were removed while the repository was private** (on
the Free plan code scanning and the Dependency graph are unavailable for private repositories).
The repository became public on 2026-12-21 (Issue #40) and the settings were switched on and read
back the same day: CodeQL default setup (`csharp`, `javascript-typescript`, `python`, weekly,
standard runners), secret scanning with push protection (0 open alerts at enablement), the
Dependency graph with Dependabot alerts and security updates, private vulnerability reporting, a
`main` ruleset (pull requests only, six required checks, strict up-to-date, no force pushes or
deletion, administrator bypass only through a pull request), fork pull request workflow approval
for all external contributors, a read-only default token, artifact and log retention of 14 days,
the allow-list policy for actions (GitHub-owned, verified creators and the patterns
`aquasecurity/*`, `docker/setup-buildx-action@*`, `gradle/actions/*`, `pnpm/*`; an exact
`owner/repo` pattern did not match `pnpm/action-setup`, an `owner/*` pattern did) and mandatory
SHA pinning. `ci.yml` has a SHA-pinned `dependency-review` job for every pull request (HIGH and
CRITICAL advisories introduced by the change, runtime scope, no license gating, no PR comment; its
first real execution is the CI run of the pull request that adds it, see NOT VERIFIED); the
Trivy filesystem vulnerability scan of `Directory.Packages.props` and `pnpm-lock.yaml` at
HIGH,CRITICAL with `ignore-unfixed` remains the gate for the committed tree.
Accepted coverage gaps: NuGet *transitive* packages are not resolved by that scan
(vulnerabilities without a fix are not gated; transitive *version consistency* is now enforced by
the Issue #47 gates below).
Every action is pinned to a full commit SHA with the version in a trailing comment (Issue #40);
Dependabot keeps the pins current through the `github-actions` ecosystem (verified 2026-12-21:
Dependabot rewrote the pins inside pull requests #8, #14, #15 and #16 after the change).
attestation for the images remains a follow-up. These acceptances are recorded by the
implementing agent and need tech-lead acknowledgement before a production release. Trivy (image +
filesystem + secrets/misconfig) remains the vulnerability gate.

### Dependency graph gates (Issue #47, closes the #45 runtime-mismatch class)

The #45 incident (Relational 10.0.15 shipped while `DuoVita.Migrations.dll` was compiled against
10.0.16; API exited 139 at startup) is now structurally hard to reintroduce. Strategy chosen:
**central transitive pinning plus MSB3277-as-error**. NuGet lock files
(`RestorePackagesWithLockFile` + locked-mode restore) were evaluated and rejected: a regenerated
lock records a split graph instead of rejecting it, so locked mode would still require these gates
on top while adding per-project lockfile churn to every Dependabot bump.

1. `Directory.Packages.props` sets `CentralPackageTransitivePinningEnabled=true`: every transitive
   dependency with a central version is pinned to it, and a partially bumped graph (a Dependabot
   bump touching `Microsoft.EntityFrameworkCore` but not `Relational`) fails restore with NU1109
   before any build. The existing `YamlDotNet 18.1.2` override (GHSA-r5w3-c3gf-w53h) is the
   maintenance pattern for intentional overrides.
2. `Directory.Build.props` sets `MSBuildWarningsAsErrors=$(MSBuildWarningsAsErrors);MSB3277`:
   C# `TreatWarningsAsErrors` does NOT escalate MSBuild task warnings (proven by run 50884009099,
   where 200 MSB3277 warnings coexisted with `TreatWarningsAsErrors=true`), but
   `Microsoft.Build.Tasks.ResolveAssemblyReference` consults
   `IBuildEngine8.ShouldTreatWarningAsError("MSB3277")`, which is driven by this property. Any
   assembly-version conflict in the resolved graph - the exact #45 mechanism - is now an error.
   The CI `.NET build and tests` job restates `-p:MSBuildWarningsAsErrors=MSB3277` on the
   `dotnet build` step so the policy is visible in the CI log independent of `Directory.Build.props`.

Evidence (local, scratch tree under `C:\projects\iss47-scratch`, .NET SDK 10.0.405, not committed):
- Inconsistent-graph probe #1 (NU1109): scratch project referencing
  `Npgsql.EntityFrameworkCore.PostgreSQL 10.0.4` with a deliberate central pin of
  `Microsoft.EntityFrameworkCore.Relational 10.0.9` (below the provider's `>= 10.0.15` minimum).
  `dotnet restore` exits 1: `error NU1109: Detected package downgrade:
  Microsoft.EntityFrameworkCore.Relational from 10.0.15 to centrally defined 10.0.9.`
- Inconsistent-graph probe #2 (MSB3277): a library compiled against Relational 10.0.16 (via
  `Microsoft.EntityFrameworkCore.Design 10.0.16`, the #45 shape) consumed as a binary reference by
  a project whose graph ships Relational 10.0.15 (`Npgsql.EntityFrameworkCore.PostgreSQL 10.0.4`).
  With the gate: `dotnet build` exits 1 with `error MSB3277` ("References which depend on or have
  been unified to `Microsoft.EntityFrameworkCore.Relational, Version=10.0.16.0`"). Control with
  `-p:MSBuildWarningsAsErrors=` (gate cleared): the same condition is a plain warning and the build
  exits 0 - proving the gate, not the graph, is what fails.
- Positive control: the real solution restores (NU1109-free), builds (`dotnet build DuoVita.slnx
  -c Release`, 0 warnings / 0 errors) and tests green with both gates enabled; see the Issue #47
  report for the recorded commands and the container startup probe.

The workflow runs on `push` (`main`, `feature/**`), `pull_request` and `workflow_dispatch`. The
`native-ios` job (kept small because macOS runners were billed at 10x while the repository was
private; standard GitHub-hosted runners are free for public repositories) is additionally skipped
on feature-branch pushes;
`ci-summary` fails on any other skipped, failed or cancelled job. CI results are evidence of the
exact commit they ran on and live in the PR/issue acceptance reports, not in this README. If no run
appears for a push or pull request, check `gh workflow list --all` for a `disabled_manually`
workflow first (`ci.yml` was left in that state during the private-repository quota exhaustion and
was re-enabled on 2026-12-21); a `startup_failure` run names in its annotation the action that the
allow-list policy or the SHA-pinning rule refused.

**Dependabot CI budget policy (Issue #27, D1).** While the repository was private, GitHub Free
included 2,000 Actions minutes per month and billed macOS at 10x; on 2026-12-20 twenty Dependabot
pull requests each queued a full CI run (five Docker builds, the production drill, the Android
build and the macOS iOS build), the queue starved the default-branch run and exhausted the quota
(runners refused to start until the next period). The policy is kept after the move to a public
repository: standard GitHub-hosted minutes are free there, but the skip still bounds queue time,
runner concurrency and the log/artifact volume, and it keeps the Dependabot pull requests readable.
The `policy` job therefore runs
`scripts/ci_job_policy.py` and exports `skip_heavy`. The script itself fails open (always exit 0,
unknown inputs keep the heavy jobs); its output is untrusted and is normalised to a boolean with
`jq` under `bash -e`, so malformed output fails the `policy` job instead of skipping work. A
Dependabot dependency pull
request (actor `dependabot[bot]`, head ref not under `dependabot/docker/`) skips the heavy jobs
`e2e`, `compose-smoke`, `k6-smoke`, `native-android`, `native-ios`, `docker-build` and
`prod-drill`, while the cheap gates `agent-catalog`, `dotnet`, `web`, `openapi-drift`, `trivy` and
`ci-summary` always run and `dependency-review` is configured for every pull request (the .NET build and
tests, the web checks, the Trivy gates and the dependency review still cover such a PR).
everything; to run the full workflow for a dependency pull request use
`gh workflow run ci.yml --ref <branch>` (required before merging a major version update, for
example a GitHub Action major; see "Merging a dependency pull request" below). `ci-summary` derives its tolerance from the server-set
event context (`github.event_name`, `github.actor`, `github.head_ref`), not from the policy job
output, so a pull request that edits the policy script cannot make the summary accept skipped gates.
The policy output is a normalised boolean (`jq -r '.skip_heavy == true'`) and the summary reads the
job results from the environment instead of interpolating them into the shell, so a pull request
that edits the policy script can neither skip gates nor inject shell into the summary. The policy is verified statically, by local
simulation and once on a real Dependabot pull request: PR #35 (`dependabot/docker/apps/landing/node-26.15.1-alpine`, run 50754073382,
2026-12-21) logged `skip_heavy: false` for the docker head ref and all 14 jobs ran and passed. The cheap-gates-only path for
`dependabot/nuget/` and `dependabot/github_actions/` head refs has not run on GitHub yet: PR #18/#19 only have runs from
2026-12-20 that were cancelled before the policy merged (a re-run repeats the old workflow; `@dependabot rebase` triggers the current one).

**Dependabot update policy (Issue #34).** `.github/dependabot.yml` runs routine version checks
**monthly** and groups compatible minor/patch updates per ecosystem, so one pull request covers a
coordinated set: `Microsoft.Extensions.*`, EF Core with Npgsql (`Microsoft.EntityFrameworkCore*`,
`Npgsql*`), `Microsoft.Orleans.*`, out-of-band `Microsoft.AspNetCore.*`, `Aspire.*`, remaining NuGet
packages, GitHub Actions, npm (production and development separately) and Docker base images. Major
version updates are blocked for NuGet, npm, Docker and the development Compose file with
`ignore` rules that use `update-types` only — never `versions`, because `versions` would also suppress
Dependabot security-update pull requests. Major GitHub Action versions stay individual pull requests
on purpose and need a full CI run before merging. Limits: 3 (Actions), 4 (npm), 5 (NuGet), 3 (Docker),
1 (Compose) open version-update pull requests per ecosystem. Docker entries list exactly the
directories that contain a Dockerfile (`src/DuoVita.Api`, `src/DuoVita.Worker`,
`src/DuoVita.Migrations`, `apps/landing`, `infra/caddy`). `scripts/tests/test_dependabot_policy.py`
locks these rules (schedule, limits, groups, no `versions`, no auto-merge options); validate a change
with `uv run --no-project --python 3.12 python -m unittest scripts/tests/test_dependabot_policy.py`
and, with the SchemaStore schema downloaded outside the repository,
`DEPENDABOT_SCHEMA=<path to dependabot-2.0.json> uv run --no-project --python 3.12 --with pyyaml --with jsonschema python -m unittest scripts/tests/test_dependabot_policy.py`
(the `--with` flags provide PyYAML and jsonschema for the reader cross-check and the schema check; without
them those two checks are reported as skipped, never silently passed).

**Security fixes are a repository setting, not a file setting.** Dependabot alerts and security updates
are switched on under Settings > Code security (Dependency graph, Dependabot alerts, Dependabot
security updates, grouped security updates); `dependabot.yml` cannot enable them. They were disabled on
this repository until 2026-12-21 08:47Z (`GET /repos/duo-vita/duovita/automated-security-fixes` ->
`enabled: false`), then switched on within the approved Issue #34 scope
(`PUT /repos/duo-vita/duovita/vulnerability-alerts` -> 204, `PUT .../automated-security-fixes` ->
204, read back `enabled: true`). Enabling the alerts surfaced 7 open npm alerts at once (medium:
`css-what` x3, `glob` x2, `minimatch` x2, all transitive entries of `pnpm-lock.yaml`: `css-what` 7.0.0,
`glob` 11.1.0, `minimatch` 10.2.6); they are not fixed by the Issue #34 change. Every fix is a major
version jump (`css-what` -> 8.1.0, `glob` -> 13.0.7, `minimatch` -> 11.0.1), so the `npm-security` group
(patch + minor) does not bundle them: Dependabot security updates open individual pull requests where the
parent packages' version ranges allow the fixed version; otherwise the alert stays open until the lockfile
is fixed with `pnpm overrides` or a parent package upgrade - a dependency change with its own approval.
Docker images have no Dependabot security updates at all; Trivy image scans cover them.

**What the major-ignore rules do and do not guarantee.** `ignore` with `update-types:
version-update:semver-major` blocks version-update pull requests only: the Dependabot options reference
states under `allow` that "`update-types` only affects version updates, not security updates" (the sentence
is not restated for `ignore`), and Dependabot's security-update jobs honour only `versions` (an
implementation detail confirmed by reading dependabot-core, not runtime-tested here).
Dependabot alerts are never affected by `dependabot.yml`, so a security fix that needs a major version
stays visible as an open alert and is escalated for an explicit architectural decision instead of being
silently dropped. The first security-update run after the settings were enabled is the decisive runtime
check of exactly this: all 7 open alerts need major fixes (see above), so security pull requests for them
are opened despite the `*` major-ignore only if `update-types` really does not affect security jobs
(NOT VERIFIED until that run). Because the rule matches every npm and NuGet dependency, major versions of
non-pinned packages (test, instrumentation and tooling libraries) are hidden as well: look for them with
`dotnet list package --outdated` and `pnpm outdated` during maintenance, or narrow the rule to the pinned
families if those pull requests are wanted.

**Merging a dependency pull request.** No dependency pull request is merged automatically. What must
pass depends on what the pull request changes, because the CI policy skips the integration gates
(`compose-smoke`, `k6-smoke`, Playwright e2e, image build, production drill) for every Dependabot head
ref except `dependabot/docker/`: `dependabot/nuget/`, `dependabot/npm/`, `dependabot/github_actions/` and
`dependabot/docker-compose/`:
- Runtime-critical NuGet groups (`microsoft-extensions`, `ef-core-npgsql`, `orleans`,
  `microsoft-aspnetcore-packages`, `aspire`) and the npm production group: the cheap gates alone are not
  enough (a minor EF Core, Npgsql or Orleans bump can pass unit tests and break the real PostgreSQL or
  silo paths). Run the full workflow first with `gh workflow run ci.yml --ref <branch>` and record the
  run in the pull request.
- Compose minor/patch updates (the `postgres` image in `compose.yaml`): the full run as well, because
  its only CI consumers (`compose-smoke`, `k6-smoke`; the production drill uses its own digest-pinned
  default in `scripts/ops/prod-drill.sh`) are skipped for `dependabot/docker-compose/` head refs.
- NuGet catch-all and npm development groups: the cheap gates (`.NET` build and tests, web, OpenAPI
  drift, Trivy) suffice for test, tooling and instrumentation packages; a catch-all package that runs in
  production (for example FluentValidation, OpenTelemetry, JsonSchema.Net) gets the full run as well.
  Docker base-image pull requests run every job anyway (the
  CI policy keeps the heavy jobs for `dependabot/docker/` head refs).
- GitHub Actions (every `dependabot/github_actions/` pull request, any version): the full workflow
  with `gh workflow run ci.yml --ref <branch>` before merging, because the cheap gates do not exercise
  the actions used only by heavy jobs (`setup-java`, `gradle/actions`,
  `download-artifact`, `setup-buildx`), and read the action's release notes and diff first for a major
  version. `workflow_dispatch` executes the pull request's own workflow file with the dispatch token.
  After a bump confirm that the `# vX` comment next to the SHA still names the version Dependabot
  installed (Dependabot rewrites the comment on a bump; a stale comment means the pin was hand-edited
  or Dependabot did not rewrite it).
A major runtime migration (.NET 11, Node 27, PostgreSQL 18, Caddy 3) needs an owner decision and its
own issue; remove the matching ignore rule only in that change.

## Metrics and alerts

See `infra/monitoring/README.md`: `/health` is liveness, `/api/health/ready` is readiness
(database + Orleans), and a remote Prometheus scrape config plus alert examples are provided.
Because the production candidate sets `AllowedHosts=${DUOVITA_DOMAIN}`, any future `/metrics`
scrape must send that Host (not `127.0.0.1`); the example config tunnels to 127.0.0.1 and is
NOT VERIFIED until the backend exposes `/metrics`.
The backend `/metrics` or OTLP exporter is **NOT VERIFIED** in this slice (owner: backend); no
self-hosted observability stack runs on the small VPS.

## NOT VERIFIED / blockers

- Shared-host test stand (Issue #44, 2026-12-21): the repository part (application-only
  `infra/test/compose.test.yaml`, `scripts/ops/deploy-test.sh`, the web client under `/app/`, the
  Caddy templates and their tests) is exercised locally and in CI; the deployment to the shared
  host (`test.duovita.ru`, host PostgreSQL, public TLS, other sites unaffected) is recorded in
  "Shared-host test stand" (deployed 2026-12-21 at `cad61915`). NOT VERIFIED on the stand: in-browser
  routing under `/app/` by hand, the update/teardown drill, a backup of `duovita_test`.
- No Linux VM, cloud provider, production domain, production ACME account or production secrets exist
  (the test stand's domain and its Let's Encrypt certificate exist since 2026-12-21).
- `compose.prod.yaml` has been brought up only through the disposable production-profile drill
  (`scripts/ops/prod-drill.sh`, local Docker Desktop, 2026-12-20: deploy, strict HTTPS, synthetic
  application data, backup + restore and load PASS, latest run 110 s with jq and `IMAGES_LOCK`); it has
  never run on a real VM/host. The CI `prod-drill` job (disposable ubuntu-latest VM, AS-12 evidence)
  has run post-commit since: `Production-profile drill (disposable VM)` success on `main` (run
  50756189069, `a5ac576`, 2026-12-21) and on PR #35 (run 50754073382); the job logs of those runs were
  not re-audited line by line for this README. The CI job compares the loaded tarball image IDs itself
  and does not pass `IMAGES_LOCK` to the drill; the local drill run did pass the lock.
- `compose.prod.yaml` `migrate` sets `command:` on an image that has an ENTRYPOINT, so the container
  actually runs `dotnet DuoVita.Migrations.dll sh -c "dotnet DuoVita.Migrations.dll"`. It works
  because the migrations entry point ignores its arguments (drill: `migrate` exited 0), but
  `MIGRATIONS_COMMAND` does not really replace the command line. Clarification item for the backend
  runbook (not changed in this slice): either the image keeps ignoring arguments, or the service must
  use `entrypoint: ["sh", "-c", "${MIGRATIONS_COMMAND}"]`.
- Cross-engine load compatibility of the exported OCI-layout image archives (Docker Engine < 25,
  Podman) is NOT VERIFIED; see "Transferring images to a host".
- Public TLS issuance through the shared host's Caddy was verified for the test stand's domain
  (`test.duovita.ru`, 2026-12-21); HTTP/3 and issuance in the production profile were not tested.
- pgBackRest/WAL offsite backup and restore were not executed against a real provider.
- The Ansible playbook was not executed against a host (YAML parsed; Ansible not installed).
- OpenTofu provider is not selected; no plan/apply was run (OpenTofu not installed).
- iOS and Android builds/device runs are not verified in this slice (mobile slices own execution).
- Playwright e2e was not run by the infra slice (frontend/QA reports 30 passed / 4 skipped and a
  4/4 live smoke on this workstation).
- GitHub Actions: the full `CI` workflow (14 jobs at that revision) has run on `main` (run 50756189069 on `a5ac576`,
  2026-12-21, success) and, after the repository became public, again as run 50805158407
  (`workflow_dispatch`, `main` @ `5d69110c`, 2026-12-21 12:54Z): 14/14 success including
  `Playwright e2e`, `Production-profile drill`, native Android and native iOS on standard hosted
  runners; while the repository was private the quota had kept `Playwright e2e` and
  `Production-profile drill` from starting in run 50771001697 and `Playwright e2e`, `Compose smoke`,
  native Android and `Production-profile drill` in run 50771018401. The earlier "validated locally
  only" statement is superseded. See `## CI`.
- Dependabot alerts and Dependabot security updates were disabled until 2026-12-21 08:47Z and are
  enabled since (read back `enabled: true`, re-read after the visibility change: enabled, not
  paused). NOT VERIFIED: the first security-update run and the pull requests it opens for the 7
  open npm alerts (`css-what`, `glob`, `minimatch`; major fixes, separate remediation approval);
  until such a fix is merged Trivy, the dependency review and the alerts list are the npm gates.
- The Issue #34 `dependabot.yml` was validated offline (SchemaStore schema, policy tests) and has
  run for real since: grouped pull requests were opened from it (#38, #39 and #41 between 11:09Z
  and 11:17Z on 2026-12-21; #41 `nuget-minor-patch` was merged later that day as 760d449e - its
  partial EF Core bump is the incident recorded under the NuGet lock-file gap below - and the other
  two were closed),
  Dependabot rewrote the SHA pins in #8/#14/#15/#16 from the `github-actions`
  ecosystem (2026-12-21 12:50Z), closed #12 (gradle/actions 4 -> 6) after the pin change and did
  not reopen the ignored .NET 11 pull requests. NOT VERIFIED: whether `ignore.update-types` also
  applies to security updates; two Dependabot updater runs failed right after the publication (log
  pages 1807615164/1807615165 need an interactive web session, not inspected; Dependabot retries).
- The `dependency-review` job has not executed on GitHub at the time of writing (the CI run of the
  pull request that adds it is the first); its behaviour for fork pull requests is reasoned from the
  action source, not exercised.
- Backend `/metrics` or OTLP exporter is not implemented/verified (owner: backend).
- `src/**/Dockerfiles` use mutable .NET base tags (`sdk:10.0`, `aspnet:10.0`); digest pinning is
  backend-owned. `apps/landing/Dockerfile` is digest-pinned.
- NuGet lock-file gap: no `packages.lock.json`, no `RestorePackagesWithLockFile`/`RestoreLockedMode`
  (backend owner). This gap let a partial bump break `main` on 2026-12-21: Dependabot #41 pinned
  `Microsoft.EntityFrameworkCore`/`.Design` to 10.0.16 while nothing pinned
  `Microsoft.EntityFrameworkCore.Relational`; the Npgsql provider accepts `Relational >= 10.0.15` and
  EF Core 10.0.16 does not depend on Relational, so `dotnet publish` shipped Relational 10.0.15 for the
  API and worker images while `DuoVita.Migrations.dll` (compiled through Design 10.0.16) references
  10.0.16 - the API exited 139 at startup with `FileNotFoundException`. `dotnet build`/`dotnet test`
  stayed green because MSBuild only warned (200 `MSB3277` lines, "Found conflicts between different
  versions of `Microsoft.EntityFrameworkCore.Relational`", in run 50884009099 job ".NET build and tests";
  the Docker build logs showed the same warnings) and the in-process test host binds the 10.0.15 file
  even against the 10.0.16.0 reference - only the published app's host enforces the version, so an
  in-process cold-start test does not catch this class of defect. Mitigated in PR #45 by pinning
  Relational centrally in `Directory.Packages.props` and referencing it directly from
  `DuoVita.Infrastructure` (every project whose graph contains Relational now resolves 10.0.16 and the
  warnings are gone). Closed in Issue #47 (see "Dependency graph gates (Issue #47)" below):
  fail the build on MSB3277 and enable `CentralPackageTransitivePinningEnabled` so a partial bump fails
  restore with NU1109. NuGet lock files in locked mode were evaluated and rejected: a regenerated
  lock alone records the split instead of rejecting it, so locked mode would still need the pin or
  the MSB3277 gate on top, while adding per-project lockfile churn to every Dependabot bump.
- Actions are pinned to commit SHAs (Issue #40). Dependabot's major-version pull requests for
  those actions (#8, #12, #14, #15, #16) need an owner decision each; `actions/checkout` v4
  is forced to Node 24 by the runner (`##[warning]Node.js 20 is deprecated ... actions/checkout@v4`, run
  50754073382, job `CI job policy`). New version-update pull requests for those ecosystems are queued
  behind the open ones: 5 action pull requests are open against the new limit of 3 and 10 NuGet pull
  requests against the limit of 5.
- The production landing vhost (deployed separately) must apply the same error routing:
  `handle_errors { @en path /en/*; rewrite @en /en/404.html; rewrite * /404.html; file_server }`.
- Silo port exposure remains possible from Caddy through the shared frontend network (Docker
  networks cannot filter ports); Orleans connection filtering/token auth is a follow-up.
- Backup age/metrics alerting is documented but not deployed.
- DataProtection key backup/restore, the bind-mount variant and multi-host key sharing are NOT
  VERIFIED (see "API data-protection keys").

## Evidence (local, 2026-12-19)

| Command | Result |
|---|---|
| `docker compose config` (dev, `api-keys` volume + `DataProtection__KeyDirectory=/keys` added, 20:10 MSK) | PASS, exit 0; `config --volumes` → `pgdata`, `api-keys` |
| `docker compose -f compose.prod.yaml --env-file infra/env.prod.example config` (same change) | PASS, exit 0 (`-q` and full); `config --volumes` → `pgdata`, `api-keys` |
| `caddy validate` dev + prod via `caddy:2.10.2-alpine` (synthetic `DUOVITA_DOMAIN`) | PASS: `Valid configuration`, exit 0 (pre-existing `caddy fmt` warning only) |
| `docker compose build api` (current sources incl. backend DataProtection change) | PASS, exit 0; `/keys` created and chowned 1654:1654 |
| `docker compose build web` | PASS: landing image with digest-pinned bases and RU/EN 404 routing |
| Trivy gate on `duovita-landing:ci` (base `caddy:2.11.9-alpine@sha256:003a9780...`, `apk upgrade --no-cache`, Caddy v2.11.9 rebuilt with pinned `caddy:2.11.9-builder-alpine@sha256:9b3b78b3...` / Go 1.27.5 and pinned `--replace` x/net v0.64.0 + klauspost/compress v1.20.2) | Exit 0: 76 (HIGH 72, CRITICAL 4) → 0; Alpine packages 0, gobinary 0; image 83 MB → 173 MB |
| `dotnet build DuoVita.slnx -c Release` | PASS: 0 warnings, 0 errors |
| `docker compose up --build -d` (db/api/worker/web) | PASS, exit 0: all four services healthy from current sources |
| `docker compose up -d --wait api` (recreate with `duovita-dev_api-keys`) | PASS: `duovita-dev_api-keys` created, api healthy; log `Data Protection keys are persisted to /keys for application DuoVita` |
| `/keys` in api container | `drwxr-xr-x app app` (1654:1654) with `key-*.xml` owned by `app` |
| login → `restart api` → `/api/auth/me` (same cookie jar) | PASS: 204 → 200 → restart (healthy ~9 s) → 200; same `key-*.xml` kept; no-cookie control 401 |
| `docker compose ps` | db/api/worker/web all `Up (healthy)` |
| `docker compose logs worker` + restart count | PASS: `Connected to endpoint S172.18.0.2:30000:0`, `RestartCount=0`; outbox polling (`FOR UPDATE SKIP LOCKED`) with no errors after the API recreate |
| Worker healthcheck positive/negative proofs | PASS: check exits 0 while a dotnet process hosts `DuoVita.Worker.dll`; exits 1 with a non-existent pattern; exits 1 for the shell's own cmdline pattern (comm=sh excluded); `docker compose ps` worker healthy |
| `/health`, `/api/health`, `/api/health/live`, `/api/health/ready` | 200 each |
| `/` and `/en/` | 200 each |
| `curl -i /no-such-page` | HTTP 404, 4093 bytes, RU page, "Страница не найдена" + adults-only notice present |
| `curl -i /en/no-such-page` | HTTP 404, 3448 bytes, EN page, "Adults only" present |
| Landing image build + `/` | PASS: Astro HTML contains `Только для совершеннолетних`; `/api/health` 200; `/health` 200 |
| Dev OpenAPI routes | PASS: `/swagger/v1/swagger.json` 200, `/openapi/v1.json` 200 (prod keeps them internal) |
| Caddy `/api/*` prefix preservation (path-echo stub) | PASS: `/api/catalog` → `/api/catalog`, `/api/auth/login` → `/api/auth/login` |
| `.dockerignore` context check | PASS: root props + `src/**` present; `.git`, `node_modules`, `bin/obj`, `dist` excluded |
| `bash scripts/ops/restore-drill.sh` | PASS: `rows=3 total_cents=425`, `RESTORE DRILL PASS` |
| k6 full profile against real API through Caddy | PASS: 1871 iterations, 0 failed, `http_req_failed=0`, p(95) 14.53 ms, checks 100%, exit 0 |
| `OPENAPI_EXPORT_COMMAND="docker compose exec -T web wget -qO- http://api:8080/openapi/v1.json" bash scripts/ops/openapi-drift.sh` | PASS: `OpenAPI drift check: PASS`, exit 0 |
| OpenAPI drift with security comparison (securitySchemes + global/per-operation security) | PASS: `OpenAPI drift check: PASS`; negative proof: temp contract copy without global security → FAIL |
| `python scripts/check-agents.py` | PASS: `Validated 20 agent profiles (static only)` |
| Production Compose assertions (JSON config) | PASS: internal `backend`/`silo` networks, no DB ports, non-root users, read-only API, no-new-privileges, `/api/health/ready` healthcheck, worker `/proc` healthcheck |
| YAML/JSON parse (ci.yml, `compose.yaml`, `compose.prod.yaml`, dependabot, Ansible, alerts) | PASS (PyYAML + JSON parsers) |
| `deploy.sh` without `APPROVAL=yes` | PASS: refused |
| `deploy.sh` with `API_IMAGE=...:latest` | PASS: rejected floating tag |
| `deploy.sh` with `APPROVAL=yes` (synthetic dev stack) | PASS: `DEPLOY PASS`, api/worker healthy |
| `rollback.sh` without `APPROVAL=yes` | PASS: refused |
| `rollback.sh` with `APPROVAL=yes` + `ROLLBACK_SERVICES="api worker web"` (synthetic) | PASS: `ROLLBACK PASS`, api/worker healthy |
| `bash -n scripts/ops/*.sh` (6 scripts, none modified in this slice) | PASS, exit 0 each |
| `git diff --check` (infra files) | PASS, exit 0 |
| `bash scripts/ops/prod-drill.sh` (local Docker Desktop 29.9.2, Docker VM 8 vCPU / 32 GB, 2026-12-20 14:49 MSK; six consecutive re-runs, last one recorded) | PASS, exit 0 in 113 s: `DEPLOY PASS` (deploy.sh 26 s); api/worker/caddy/db healthy, migrate exited 0; limits 1280M/1792M/768M/128M and uids 70/1654/1654/10001 confirmed by `docker inspect`; strict TLS 200 ×4 over HTTP/1.1, anonymous `/api/worlds` 401, HTTP→HTTPS 308, no-CA curl exit 60; backup `duovita-…dump.enc` 36 KB with checksum OK, restore identical counts for 13 public tables (32 rows); k6 full 1851 iterations, 0 failed, p(95) 18.7 ms via host-gateway; memory peaks api 142.5 / worker 83.4 / db 52.4 / caddy 17.6 MiB = 295.8 MiB (Compose limits 4352 MiB, target 6144 MiB); no restarts/OOM; teardown clean, `duovita-dev` still 200 |
| `docker compose ... pull --policy always --dry-run` against the local `duovita-caddy:ci` (defect proof, 2026-12-20) | FAIL as documented: `denied: requested access to the resource is denied` — `--policy always` ignores the service-level `pull_policy: never`, so the old `deploy.sh` could not deploy `docker load`-transferred images; `deploy.sh` now uses `PULL_POLICY` (default `missing`, verified by the drill: all images "Skipped Image is already present locally") |
| `bash scripts/ops/ci-docker-export.sh` (local Docker Desktop 29.9.2, containerd image store, 2026-12-20 14:59 MSK) | PASS, exit 0 in 44 s: 5 tarballs under `build/images/` (api 110,623,017 B; worker 110,237,108 B; migrations 96,944,176 B; landing 46,554,511 B; caddy 46,542,625 B), all `archiveFormat=oci-layout` (`oci-layout` + `index.json` + compatibility `manifest.json`), `gzip -t` OK, `sha256sum -c SHA256SUMS` 5/5 OK, `images.lock.json` validated; a second run produced byte-identical tarballs (same sha256) |
| Round trip: `docker rmi duovita-caddy:ci` → `gunzip -c build/images/duovita-caddy-ci.tar.gz \| docker load` | PASS: `Loaded image: duovita-caddy:ci`; loaded image id `sha256:451d1efd7a15…` equals the `images.lock.json` imageId; `build/images/` deleted afterwards |
| `docker run --rm -v "$PWD:/repo" rhysd/actionlint:latest -color /repo/.github/workflows/ci.yml` (export step, `prod-drill` job, `ci-summary.needs`) | PASS, exit 0 (a draft with a lost shell line continuation was rejected with shellcheck SC1061/SC1072 and fixed before recording) |
| `deploy.sh` guards and `IMAGES_LOCK` matcher (2026-12-20 16:14 MSK; a `docker` shim on PATH intercepted `compose up`, nothing was started) | PASS 12/12. Refused with exit 1 before any container: `HEALTH_CURL_ARGS=-k`, `-kfsS`, `--config /tmp/curlrc`, `--proxy http://127.0.0.1:1`, `HEALTH_URL=http://...`, `AUTH_ALLOW_SYNTHETIC_AUTH=True` without `DRILL_SYNTHETIC_AUTH=yes`, lock with a wrong `imageId` ("refusing to deploy a different image"), lock without the caddy entry ("has no entry"), `HEALTH_CURL_ARGS` set inside the env file. Accepted (reached `compose up` with 5 x "image ID matches"): the fresh 6-entry lock, a lock whose PostgreSQL entry has only the tag `postgres:17.12-alpine` (digest-suffix match over repoDigests), and `CADDY_IMAGE=sha256:535c7ec1...` (imageId match); 0 `duovita-locktest` containers afterwards |
| `bash scripts/ops/ci-docker-export.sh` re-run with the PostgreSQL lock entry (2026-12-20 16:10 MSK) | PASS, exit 0: 5 tarballs unchanged in size and sha256, `sha256sum -c` 5/5 OK; `images.lock.json` now has 6 entries: five with `digestSource: local` plus `postgres:17.12-alpine@sha256:84962f84...` with `tarball: null`, `digestSource: pulled`, `repoDigests: ["postgres@sha256:84962f84..."]`, imageId equal to the manifest digest (containerd image store); `build/images/` deleted afterwards |
| `IMAGES_LOCK=build/images/images.lock.json bash scripts/ops/prod-drill.sh` with jq 1.7.1 on PATH (2026-12-20 16:17 MSK) | PASS, exit 0 in 110 s: `deploy.sh` verified all five local image IDs against the lock before `DEPLOY PASS` (28 s); production default `false` asserted; strict TLS 200 x4, anonymous 401, HTTP->HTTPS 308; purchase `fb225b94-f54d-4215-aadc-b1aacc94e109` confirmed by bob (Worlds 1 / Purchases 1 / OutboxEvents 2); backup `duovita-20261220T131814Z.dump.enc` checksum OK; restore identical for 13 tables / 38 rows and the purchase confirmed; k6 1909 iterations, 0 failed, p(95) 6.9 ms via `duovita-drill_frontend`; 28 stats samples, memory peaks 298.73 MiB (limits 4352 MiB, target 6144 MiB); teardown clean, `duovita-dev` still 200 |
