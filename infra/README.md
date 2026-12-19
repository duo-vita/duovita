# Infrastructure — DuoVita

Status: **production candidate**. Nothing here has been deployed to a real host, no domain or
cloud provider is configured, and no production approval exists. The local Compose stack builds
the real API, worker and landing images; db/api/web are healthy through Caddy, landing and OpenAPI
routes work, the k6 full profile and OpenAPI drift pass, and backup/restore, build-context and
guard checks are verified. The worker is blocked by a backend DI registration; everything requiring
a Linux VM/provider/domain is **NOT VERIFIED** (see the end of this file).

## Layout

| Path | Purpose |
|---|---|
| `compose.yaml` | Loopback-only synthetic dev/smoke stack (PostgreSQL, API, worker, landing + Caddy) |
| `compose.prod.yaml` | Production candidate: immutable images, non-root, internal DB, limits, Caddy TLS |
| `Caddyfile` | Local HTTP routing |
| `Caddyfile.prod` | Production HTTPS termination and security headers |
| `env.prod.example` | Production env template (copy to `.env.prod`, gitignored) |
| `backup/` | pgBackRest template, backup/restore runbook, local drill evidence |
| `tofu/` | OpenTofu provider adapter skeleton (provider not selected) |
| `ansible/` | Ubuntu hardening playbook (SSH, ufw, unattended-upgrades, Docker, fail2ban) |
| `monitoring/` | Health/metrics contract and example alerts |
| `scripts/ops/` | Deploy, rollback, backup, restore drill, OpenAPI drift, CI image build |

## Local synthetic smoke

```bash
cp .env.example .env            # set a local password
docker compose config
docker compose up --build -d
curl --fail http://127.0.0.1:8080/health
curl --fail http://127.0.0.1:8080/
docker compose down             # add -v only for synthetic data
```

Loopback only (`127.0.0.1:8080`), synthetic data, no real users. If `POSTGRES_PASSWORD`
changes, remove the synthetic volume first with `docker compose down -v`; PostgreSQL ignores
`POSTGRES_PASSWORD` when the data directory already exists.

> Integration note: the backend Dockerfile builds the real API image from the repo root and
> `dotnet build DuoVita.slnx -c Release` passes. db/api/web are healthy through Caddy; the landing
> image serves the Astro build at `/`. The worker restarts with a backend DI error:
> `Unable to resolve service for type 'DuoVita.Application.IWorldGateway' while attempting to
> activate 'DuoVita.Application.WorldService'` (backend-owned); see NOT VERIFIED.

## Production candidate

### Prerequisites

- Ubuntu LTS host, 4 vCPU / 6 GB, Docker Compose v2.
- Immutable images pushed to a registry: tag or digest, never `latest` or a bare name.
- DNS for `DUOVITA_DOMAIN` pointing to the host; ports 80/443 reachable.
- Secrets in `.env.prod` outside Git (`.env.*` is gitignored); no secrets in Compose or CI.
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
- `api` and `worker` join `backend` (DB) and `frontend` (egress/provider calls); `caddy` is only
  on `frontend`.
- All containers drop all capabilities except Caddy's `NET_BIND_SERVICE`; `no-new-privileges`,
  read-only root filesystems with tmpfs, non-root users, JSON logs with rotation.
- Caddy terminates TLS with HTTP/3, HSTS and security headers; admin API is localhost-only.
- The API image must expose `/health` on port 8080; the Compose healthcheck uses bash `/dev/tcp`
  because the .NET base image has no curl/wget.
- API and worker root filesystems are read-only. The backend must persist DataProtection keys
  (database or an approved secret volume) and use `/tmp` only for ephemeral files.
- `db` runs as uid 70 (the `postgres:17-alpine` user). Adjust the uid if a different image is pinned.
- The repo-root build context needs a root `.dockerignore` (`.git`, `node_modules`, `bin/obj`)
  once the backend Dockerfile builds from the root; otherwise image builds are slow and may copy
  local artifacts.

### Rollback

```bash
APPROVAL=yes bash scripts/ops/rollback.sh .env.prod.previous
```

The script takes a fresh encrypted logical backup (requires `BACKUP_PASSPHRASE`), switches
`API_IMAGE`/`WORKER_IMAGE`/`MIGRATIONS_IMAGE` to the previous immutable references, recreates the
services and health-checks. A destructive schema migration requires restoring the matching backup
instead of an image-only rollback.

## Backup and restore

See `infra/backup/README.md`. Production uses pgBackRest with WAL archiving to an independent,
encrypted S3-compatible repository; the passphrase and keys live in a secret manager. The local
`scripts/ops/restore-drill.sh` verifies logical dump/encrypt/decrypt/restore with synthetic data.
The pgBackRest/offsite restore itself is not verified yet.

## Provider and provisioning

The provider is not selected. `infra/tofu` defines the adapter interface and a placeholder; no
provider block, credentials or resources are fabricated. After a legal/region/provider decision,
implement `infra/tofu/providers/<provider>.tf` and apply only with human approval. Provision the
host with `infra/ansible/playbook.yml` (SSH, ufw, unattended-upgrades, Docker, fail2ban).

## CI

`.github/workflows/ci.yml` runs: agent catalog, .NET build/test, web typecheck/test/build,
Playwright (chromium, firefox), OpenAPI drift, Docker build + Trivy image scan, Compose smoke,
k6 smoke, CodeQL (.NET and web), Trivy filesystem scan and dependency review. Actions are pinned
to major release tags; SHA pinning is a follow-up for the release gate. No secrets are used.
Jobs that use `docker compose up --build` now build and start db/api/web; the worker job stays
red until the backend registers `IWorldGateway` for the worker host.

## Metrics and alerts

See `infra/monitoring/README.md`: `/health`, optional `/metrics`, external uptime monitoring,
log rotation, alert thresholds. No self-hosted observability stack on the small VPS.

## NOT VERIFIED / blockers

- No Linux VM, cloud provider, DNS, domain, ACME account or production secrets exist.
- Worker runtime is **BLOCKED**: `DuoVita.Worker` exits 139 in a restart loop with
  `Unable to resolve service for type 'DuoVita.Application.IWorldGateway' while attempting to
  activate 'DuoVita.Application.WorldService'`. Backend slice owns the worker DI registration.
- db/api/web are healthy with the real images; the full stack is not all-healthy until the worker
  is fixed. Playwright e2e remains NOT VERIFIED (frontend slice concurrent).
- `compose.prod.yaml` `up` was not executed locally: the worker/migrations images and domain
  are not available yet; only `docker compose config` and deploy guard scripts were validated.
- pgBackRest/WAL offsite backup and restore were not executed against a real provider.
- The Ansible playbook was not executed against a host (YAML parsed; Ansible not installed).
- OpenTofu provider is not selected; no plan/apply was run (OpenTofu not installed).
- Playwright e2e was not run: the frontend slice is concurrent and the worker is blocked.
- GitHub Actions was not executed; the workflow is validated locally for YAML/structure only.
- Caddy TLS issuance and HTTP/3 were not tested with a real domain.
- Backup age/metrics alerting is documented but not deployed.

## Evidence (local, 2026-12-19)

| Command | Result |
|---|---|
| `docker compose config` | PASS |
| `docker compose -f compose.prod.yaml --env-file infra/env.prod.example config` | PASS (template values; resource limits, non-root users, no DB port) |
| `docker compose build api` (real API) | PASS: image built (`duovita-dev-api`, 382 MB) |
| `dotnet build DuoVita.slnx -c Release` | PASS: 0 warnings, 0 errors |
| `docker compose up --build -d` (real db/api/worker/web) | PASS for db/api/web (healthy); worker restart loop (backend DI `IWorldGateway`) |
| Landing image build + `/` | PASS: Astro HTML contains `Только для совершеннолетних`; `/api/health` 200; `/health` 200 |
| Dev OpenAPI routes | PASS: `/swagger/v1/swagger.json` 200, `/openapi/v1.json` 200 (prod keeps them internal) |
| Caddy `/api/*` prefix preservation (path-echo stub) | PASS: `/api/catalog` → `/api/catalog`, `/api/auth/login` → `/api/auth/login` |
| `docker compose ps` + `docker compose logs worker` | FAIL: worker `Restarting (139)`, `IWorldGateway` DI error; db/api/web healthy |
| `.dockerignore` context check | PASS: root props + `src/**` present; `.git`, `node_modules`, `bin/obj`, `dist` excluded |
| `bash scripts/ops/restore-drill.sh` | PASS: `rows=3 total_cents=425`, `RESTORE DRILL PASS` |
| k6 full profile against real API through Caddy | PASS: 2308 checks/0 failed, `http_req_failed=0`, p(95) 13.03 ms, p(99) 18.28 ms, 1889 iterations, exit 0 |
| `OPENAPI_EXPORT_COMMAND="docker compose exec -T web wget -qO- http://api:8080/openapi/v1.json" bash scripts/ops/openapi-drift.sh` | PASS: `OpenAPI drift check: PASS` |
| `python3 scripts/check-agents.py` | PASS (20 profiles, static) |
| `caddy validate` (dev and prod Caddyfile) | PASS (`Valid configuration`) |
| Production Compose assertions (JSON config) | PASS: internal DB network, no DB ports, non-root users, read-only API, no-new-privileges |
| YAML/JSON parse (ci.yml, compose files, dependabot, Ansible, alerts) | PASS |
| `deploy.sh` without `APPROVAL=yes` | PASS: refused |
| `deploy.sh` with `API_IMAGE=...:latest` | PASS: rejected floating tag |
| `bash -n scripts/ops/*.sh` | PASS |
