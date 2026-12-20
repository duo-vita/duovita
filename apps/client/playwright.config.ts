import { defineConfig, devices } from '@playwright/test';

/**
 * Exactly two browser projects, as required by the 001 frontend slice:
 * chromium and firefox. The API is mocked at the network layer (e2e/fixtures.ts),
 * so no backend or real user data is required.
 */
export default defineConfig({
  testDir: './e2e',
  fullyParallel: true,
  forbidOnly: !!process.env.CI,
  retries: 0,
  reporter: [['list']],
  use: {
    baseURL: 'http://127.0.0.1:4173',
    trace: 'retain-on-failure',
    locale: 'ru-RU',
    // The production service worker would serve the app shell from Workbox precache and
    // bypass Playwright's route mocks. Unit tests cover the SW contract separately.
    serviceWorkers: 'block'
  },
  projects: [
    { name: 'chromium', use: { ...devices['Desktop Chrome'] } },
    { name: 'firefox', use: { ...devices['Desktop Firefox'] } }
  ],
  webServer: {
    command: 'pnpm build && pnpm preview',
    url: 'http://127.0.0.1:4173',
    // Reusing a local server is convenient, but in CI a stale server on the same port could
    // serve an outdated build. Never reuse in CI; always start and stop a fresh one.
    reuseExistingServer: !process.env.CI,
    timeout: 240_000
  }
});
