# Health, metrics and alerts — DuoVita

Architecture baseline: minimal metrics first. No self-hosted Prometheus/Grafana/ELK stack on the
4 vCPU/6 GB VPS. Use external uptime monitoring and, if needed, a remote Prometheus/Grafana that
scrapes the API and a node exporter. This directory documents the contract and example rules;
no monitoring stack is deployed.

## Implementation status

| Item | Status | Owner |
|---|---|---|
| `/health` liveness endpoint | verified through Caddy | backend |
| `/api/health/ready` readiness endpoint | verified through Caddy | backend |
| Prometheus `/metrics` or OTLP exporter | **NOT VERIFIED** — not implemented in the infra slice | backend |
| Remote Prometheus scrape config | example added: `prometheus.yml.example` | devops |
| Alert rules | example added: `alerts.example.yml` | devops |
| Self-hosted Prometheus/Grafana | deliberately not deployed on the small VPS | — |

The infra slice cannot expose application metrics without backend source changes. The backend must
expose Prometheus `/metrics` or an OTLP exporter endpoint, then point a remote Prometheus at
`prometheus.yml.example`. Do not claim metrics are implemented until that endpoint is verified.

## Health and readiness

| Endpoint | Purpose | Expected |
|---|---|---|
| `GET /health` | liveness (process up, always 200) | 200 |
| `GET /api/health` | liveness | 200 |
| `GET /api/health/live` | liveness | 200 |
| `GET /api/health/ready` | readiness (database + Orleans) | 200 |
| `GET https://<domain>/api/health/ready` | external readiness check | 200 |
| `docker compose -f compose.prod.yaml ps` | Container state and health | healthy/running |

Compose gates: `api` depends on `db` healthy and `migrate` completed successfully and uses
`/api/health/ready` (not liveness `/health`); `worker` depends on `api` healthy; `caddy` depends on
`api` healthy. The `migrate` service is one-shot and must exit 0 before traffic starts. The worker
has no HTTP endpoint: its healthcheck is process liveness (`grep -aq DuoVita.Worker.dll
/proc/[0-9]*/cmdline`), compatible with `init: true`; do not treat it as readiness.

## Metrics

- API: expose Prometheus `/metrics` when the backend implements it; until then this is a
  documented gap, not a verified metric.
- Node: use a node exporter installed by Ansible or an external agent; do not run a full
  observability stack on the VPS.
- Docker: `docker stats` and `docker inspect` health for ad-hoc checks; container restarts are
  visible in `docker compose ps` and logs.
- Logs: json-file driver, 10 MB × 5 files per container, rotated by Docker. Ship externally only
  with a redaction/privacy review; never log raw sensitive content.

## Alerts (minimum)

| Condition | Threshold | Severity |
|---|---|---|
| Health probe down | 2 minutes | critical |
| Container unhealthy/restarting | any restart loop | high |
| Disk free | < 20% for 10 min | high |
| Memory available | < 10% for 10 min | high |
| CPU | > 85% for 10 min | high |
| Backup age | latest verified backup > 26 h | critical |
| TLS certificate | expires < 14 days | high |
| 5xx rate | > 5% for 10 min | high |

`alerts.example.yml` contains Prometheus rules for a remote Prometheus/blackbox setup. It is an
example, not deployed configuration.

## Privacy and retention

- No raw user content, IP addresses, session IDs or prompt/response bodies in telemetry.
- Review residency before the RU pilot; no automatic cross-border replication.
- Define retention and deletion with the privacy review; keep only aggregates where possible.
