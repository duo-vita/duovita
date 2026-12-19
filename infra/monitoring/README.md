# Health, metrics and alerts — DuoVita

Architecture baseline: minimal metrics first. No self-hosted Prometheus/Grafana/ELK stack on the
4 vCPU/6 GB VPS. Use external uptime monitoring and, if needed, a remote Prometheus/Grafana that
scrapes the API and a node exporter. This directory documents the contract and example rules;
no monitoring stack is deployed.

## Health and readiness

| Endpoint | Purpose | Expected |
|---|---|---|
| `GET /health` | API liveness/readiness (Caddy routes it) | 200 |
| `GET https://<domain>/health` | External uptime check | 200 |
| `docker compose -f compose.prod.yaml ps` | Container state and health | healthy/running |

Compose gates: `api` depends on `db` healthy and `migrate` completed successfully; `worker`
depends on `api` healthy; `caddy` depends on `api` healthy. The `migrate` service is one-shot and
must exit 0 before traffic starts.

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
