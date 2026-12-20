# k6 load smoke

Targets the synthetic stack on a 4 vCPU / 6 GB VPS. Thresholds are smoke-level gates, not a
capacity guarantee; measure the real VPS before any pilot.

## Local Docker Desktop (Windows/macOS)

Start the synthetic stack, then run k6 on the Compose network:

```bash
docker compose up --build -d
docker run --rm --network duovita-dev_frontend \
  -v "$(pwd)/tests/load/k6:/scripts:ro" \
  -e BASE_URL=http://web:80 \
  -e PROFILE=full \
  grafana/k6:1.0.0 run /scripts/smoke.js
```

Health-only profile when the backend API is not ready:

```bash
docker run --rm --network duovita-dev_frontend \
  -v "$(pwd)/tests/load/k6:/scripts:ro" \
  -e BASE_URL=http://web:80 \
  -e PROFILE=health \
  grafana/k6:1.0.0 run /scripts/smoke.js
```

## Linux CI / host networking

```bash
docker run --rm --network host \
  -v "$PWD/tests/load/k6:/scripts:ro" \
  -e BASE_URL=http://127.0.0.1:8080 \
  -e PROFILE=full \
  grafana/k6:1.0.0 run --summary-export=/tmp/k6-summary.json /scripts/smoke.js
```

## Thresholds

- `http_req_failed`: rate < 1%
- `http_req_duration`: p(95) < 500 ms, p(99) < 1000 ms
- `checks`: rate > 99%

## Scenarios

- `health`: GET `/health`, 5 VUs, 30 s
- `catalog`: GET `/api/catalog`, 5 VUs, 30 s (full profile)
- `authenticated`: POST `/api/auth/login` as `alice`, GET `/api/worlds`, 3 VUs, 30 s (full profile)

The script uses only synthetic identities from `contracts/openapi.json` (`alice`, `bob`,
`mallory`, `admin`). No real user data.

## Local verification (2026-12-19)

`PROFILE=health` was run against the Compose stack with a labeled stub API image:
740 iterations, 0 failed checks, p(95) 6.28 ms, 0 failed requests. This validates the k6 image,
script, network path and thresholds only. The full profile and the real API are **NOT VERIFIED**
until the backend image builds.
