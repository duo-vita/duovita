# Infrastructure — DuoVita

Status: **production candidate**. Nothing has been deployed to a real host: no domain, cloud provider, registry or production approval exists. The local Compose stack builds the real API, worker and landing images from current sources (`docker compose up --build -d` PASS); db/api/worker/web are healthy through Caddy, the worker is connected to the Orleans silo at `api:30000` (`RestartCount=0`), and the k6 full profile, OpenAPI drift, backup/restore drill and deploy/rollback guards pass. Playwright e2e is reported by the frontend/QA slice (30 passed / 4 skipped, live smoke 4/4 on this workstation); the infra slice did not run it. Everything requiring a Linux VM, provider, domain or public TLS is **NOT VERIFIED** (see the end of this file).

## Layout

| Path | Purpose |
|---|---|
| `compose.yaml` | Loopback-only synthetic dev/smoke stack (PostgreSQL, API, worker, landing + Caddy) |
| `compose.prod.yaml` | Production candidate: immutable images, non-root, internal DB/silo networks, limits, Caddy TLS |
| `Caddyfile` | Dev HTTP routing: API/SignalR/OpenAPI proxies, landing + RU/EN 404 pages |
| `Caddyfile.prod` | Production HTTPS termination; OpenAPI/Swagger intentionally not exposed |
| `env.prod.example` | Production env template (immutable refs, domain, secrets, AllowedHosts coordination) |
| `backup/` | pgBackRest template, backup/restore runbook, local drill evidence |
| `tofu/` | OpenTofu provider adapter skeleton (provider not selected) |
| `ansible/` | Ubuntu hardening playbook (SSH CIDR fail-fast assertion, ufw, unattended-upgrades, Docker, fail2ban) |
| `monitoring/` | Liveness/readiness, Prometheus scrape/alert examples, metrics implementation status |
| `scripts/ops/` | Deploy, rollback, backup, restore drill, OpenAPI drift, CI image build |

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
- Immutable images pushed to a registry: tag or digest, never `latest` or a bare name.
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
validates Compose, pulls the pinned images, runs the one-shot migration and starts the stack
with health gates. It does not approve anything by itself.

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

`Auth__AllowSyntheticAuth=true` is an **opt-in for synthetic staging verification only**: it
issues password-less admin-capable sessions. It is documented (commented, default off) in
`infra/env.prod.example` and must never be enabled on a public host.

Synthetic verification of the prod Compose stack (isolated host, synthetic data only):

```bash
cp infra/env.prod.example .env.prod          # fill immutable refs, secrets, domain, Caddy dirs
echo 'Auth__AllowSyntheticAuth=true' >> .env.prod
docker compose -f compose.prod.yaml --env-file .env.prod up -d
curl -fsS -c /tmp/duovita.cookies -H 'Content-Type: application/json' \
  -d @synthetic-login.json -X POST https://<host>/api/auth/login  # body per contracts/openapi.json
curl -fsS -b /tmp/duovita.cookies https://<host>/api/auth/me   # Host header must equal DUOVITA_DOMAIN (AllowedHosts)
docker compose -f compose.prod.yaml --env-file .env.prod down     # remove the opt-in afterwards
```

Remove the opt-in line from `.env.prod` after the check. This procedure is **NOT VERIFIED**
in this slice (no production images/domain).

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

## Backup and restore

See `infra/backup/README.md`. Production uses pgBackRest with WAL archiving to an independent,
encrypted S3-compatible repository; the passphrase and keys live in a secret manager. The local
`scripts/ops/restore-drill.sh` verifies logical dump/encrypt/decrypt/restore with synthetic data.
The pgBackRest/offsite restore itself is not verified yet.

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
build (no push) + Trivy image scans, Compose smoke, k6 smoke, and security jobs: Trivy filesystem
vulnerability scan of the lockfiles gating HIGH,CRITICAL, Trivy secrets/misconfig gating
HIGH,CRITICAL (`exit-code: 1`). Every
`actions/checkout` uses `persist-credentials: false`; `aquasecurity/trivy-action` is pinned to
commit `ed142fd0673e97e23eac54620cfb913e5ce36c25` (v0.36.0); the API image gets an SPDX SBOM
artifact. No secrets are used. Image gates (api, worker, landing, hardened Caddy, migrations) scan
`--scanners vuln,secret --severity HIGH,CRITICAL --ignore-unfixed --exit-code 1`.

**CodeQL was removed:** GitHub Advanced Security/code scanning is unavailable for this
repository, so CodeQL cannot run; this is an explicit risk acceptance, not a silent removal.

**`actions/dependency-review-action` was removed for the same reason** (it requires Advanced
Security and the Dependency graph): its replacement gate is the Trivy filesystem vulnerability
scan of `Directory.Packages.props` and `pnpm-lock.yaml` at HIGH,CRITICAL with `ignore-unfixed`.
Accepted coverage gaps: NuGet *transitive* packages are not resolved by that scan (no
`packages.lock.json`, no transitive pinning), and vulnerabilities without a fix are not gated.
Non-Trivy actions use major tags; full SHA pinning and SLSA provenance are follow-ups. These
acceptances are recorded by the implementing agent and need tech-lead acknowledgement before a
production release. Trivy (image + filesystem + secrets/misconfig) remains the vulnerability gate.

Playwright e2e on this workstation is reported by the frontend/QA slice as 30 passed / 4 skipped
plus a 4/4 live smoke; the infra slice did not execute it. GitHub Actions itself was not run.

## Metrics and alerts

See `infra/monitoring/README.md`: `/health` is liveness, `/api/health/ready` is readiness
(database + Orleans), and a remote Prometheus scrape config plus alert examples are provided.
Because the production candidate sets `AllowedHosts=${DUOVITA_DOMAIN}`, any future `/metrics`
scrape must send that Host (not `127.0.0.1`); the example config tunnels to 127.0.0.1 and is
NOT VERIFIED until the backend exposes `/metrics`.
The backend `/metrics` or OTLP exporter is **NOT VERIFIED** in this slice (owner: backend); no
self-hosted observability stack runs on the small VPS.

## NOT VERIFIED / blockers

- No Linux VM, cloud provider, DNS, domain, ACME account or production secrets exist.
- `compose.prod.yaml` `up` was not executed against a host: only `docker compose config`
  (dev/prod) and the deploy/rollback guard scripts were validated, on the synthetic local stack.
- Public TLS issuance and HTTP/3 were not tested with a real domain.
- pgBackRest/WAL offsite backup and restore were not executed against a real provider.
- The Ansible playbook was not executed against a host (YAML parsed; Ansible not installed).
- OpenTofu provider is not selected; no plan/apply was run (OpenTofu not installed).
- iOS and Android builds/device runs are not verified in this slice (mobile slices own execution).
- Playwright e2e was not run by the infra slice (frontend/QA reports 30 passed / 4 skipped and a
  4/4 live smoke on this workstation).
- GitHub Actions was not executed; the workflow is validated locally for YAML/structure only.
- Backend `/metrics` or OTLP exporter is not implemented/verified (owner: backend).
- `src/**/Dockerfiles` use mutable .NET base tags (`sdk:10.0`, `aspnet:10.0`); digest pinning is
  backend-owned. `apps/landing/Dockerfile` is digest-pinned.
- NuGet lock-file gap: no `packages.lock.json`, no `RestorePackagesWithLockFile`/`RestoreLockedMode`
  (backend owner).
- Non-Trivy actions use major tags; residual risk accepted.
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