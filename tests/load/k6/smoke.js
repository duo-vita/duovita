// k6 smoke profile for the DuoVita synthetic stack.
// Target: 4 vCPU / 6 GB VPS. Thresholds are deliberately conservative for a smoke run;
// they are not a capacity guarantee. Run from tests/load/k6/README.md.
import http from 'k6/http';
import { check, group, sleep } from 'k6';

const BASE_URL = __ENV.BASE_URL || 'http://127.0.0.1:8080';
const PROFILE = __ENV.PROFILE || __ENV.SMOKE_PROFILE || 'full';
const FULL = PROFILE === 'full';

export const options = {
  scenarios: {
    health: {
      executor: 'constant-vus',
      vus: 5,
      duration: '30s',
      exec: 'health',
    },
    ...(FULL && {
      catalog: {
        executor: 'constant-vus',
        vus: 5,
        duration: '30s',
        exec: 'catalog',
      },
      authenticated: {
        executor: 'constant-vus',
        vus: 3,
        duration: '30s',
        exec: 'authenticated',
      },
    }),
  },
  thresholds: {
    http_req_failed: ['rate<0.01'],
    http_req_duration: ['p(95)<500', 'p(99)<1000'],
    checks: ['rate>0.99'],
  },
  summaryTrendStats: ['avg', 'p(95)', 'p(99)', 'max'],
};

export function health() {
  const res = http.get(`${BASE_URL}/health`, { tags: { name: 'health' } });
  check(res, { 'health 200': (r) => r.status === 200 });
  sleep(0.2);
}

export function catalog() {
  const res = http.get(`${BASE_URL}/api/catalog`, { tags: { name: 'catalog' } });
  check(res, { 'catalog 200': (r) => r.status === 200 });
  sleep(0.2);
}

export function authenticated() {
  group('synthetic session', () => {
    const login = http.post(
      `${BASE_URL}/api/auth/login`,
      JSON.stringify({ userName: 'alice' }),
      { headers: { 'Content-Type': 'application/json' }, tags: { name: 'auth-login' } },
    );
    check(login, { 'login 204': (r) => r.status === 204 });

    const worlds = http.get(`${BASE_URL}/api/worlds`, { tags: { name: 'worlds' } });
    check(worlds, { 'worlds 200': (r) => r.status === 200 });
  });
  sleep(0.2);
}

function rateOf(metric) {
  if (!metric) return 'n/a';
  if (metric.values && metric.values.rate !== undefined) return metric.values.rate;
  return metric.value !== undefined ? metric.value : 'n/a';
}

export function handleSummary(data) {
  return {
    stdout: `
k6 smoke summary (${PROFILE})
  http_req_failed: ${rateOf(data.metrics.http_req_failed)}
  http_req_duration p(95): ${data.metrics.http_req_duration ? data.metrics['http_req_duration'].values['p(95)'] : 'n/a'} ms
  checks: ${rateOf(data.metrics.checks)}
`,
  };
}
