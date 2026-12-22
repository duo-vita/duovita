import { expect, type Page, type Route } from '@playwright/test';
import { MockApi, headersToRecord } from '@duovita/api-client/testing';
import { mkdirSync } from 'node:fs';
import { join } from 'node:path';

/**
 * Installs the contract-faithful synthetic API at the network layer.
 * Playwright intercepts every /api request, so the suite needs no backend and no real data.
 */
export async function installMockApi(page: Page, api: MockApi = new MockApi()): Promise<MockApi> {
  // Playwright contexts have a real cookie jar: the synthetic session cookie must be the
  // only source of identity, otherwise two contexts in one test would share a session.
  api.cookieFallbackEnabled = false;
  await page.route('**/api/**', async (route: Route) => {
    const request = route.request();
    let body: unknown;
    try {
      body = request.postDataJSON();
    } catch {
      body = undefined;
    }
    const response = await api.handle({
      method: request.method(),
      url: request.url(),
      headers: headersToRecord(request.headers()),
      body
    });
    await route.fulfill({
      status: response.status,
      headers: { ...(response.headers ?? {}), 'access-control-allow-origin': '*' },
      body: response.body === undefined ? '' : JSON.stringify(response.body)
    });
  });

  // Provide a minimal SignalR handshake so the browser exercises the same connected state as
  // the product. Chapter changes still use the contract mock and explicit authoritative refresh.
  await page.route('**/hubs/worlds/negotiate**', async (route) => {
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({
        negotiateVersion: 1,
        connectionId: 'playwright-world-hub',
        connectionToken: 'playwright-world-token',
        availableTransports: [{ transport: 'WebSockets', transferFormats: ['Text'] }]
      })
    });
  });
  await page.routeWebSocket(/\/hubs\/worlds\?/, (socket) => {
    socket.onMessage((message) => {
      const text = message.toString();
      if (text.includes('"protocol"')) socket.send('{}\u001e');
    });
  });

  return api;
}

/** Signs in as a synthetic participant through the real UI. */
export async function loginAs(page: Page, userName: 'alice' | 'bob' | 'mallory'): Promise<void> {
  await page.goto('/login');
  // The native radio input is visually hidden inside a clickable label (avatar card).
  await page.locator('label').filter({ hasText: new RegExp(userName, 'i') }).click();
  await expect(page.getByRole('radio', { name: new RegExp(userName, 'i') })).toBeChecked();
  await page.getByRole('button', { name: 'Продолжить' }).click();
}

/** Opens the first world card from the worlds list. */
export async function openFirstWorld(page: Page): Promise<void> {
  await expect(page.getByText('Ваши миры')).toBeVisible();
  await page.getByRole('link', { name: 'Открыть мир' }).first().click();
  await expect(page.getByRole('heading', { name: 'Общий бюджет' })).toBeVisible();
}

export async function loginAsLocale(
  page: Page,
  userName: 'alice' | 'bob',
  locale: 'ru' | 'en'
): Promise<void> {
  await loginAs(page, userName);
  if (locale === 'en') await page.getByRole('button', { name: /EN/ }).click();
}

export async function openFirstHome(page: Page, locale: 'ru' | 'en'): Promise<void> {
  await page.goto('/chapters/first-home-alice-bob');
  await expect(page.getByRole('heading', { name: locale === 'ru' ? 'Наш первый дом' : 'Our First Home', exact: true })).toBeVisible();
}

/**
 * Saves a deterministic screenshot for evidence into `e2e-artifacts/screenshots`, which is
 * git-ignored (`apps/client/.gitignore`) and is NOT Playwright's output directory: Playwright
 * wipes `test-results` at the start of every run, so evidence kept there would not survive the
 * next run. E2E runs therefore never dirty the worktree with generated PNGs.
 */
export async function saveScreenshot(page: Page, name: string): Promise<string> {
  const directory = join(process.cwd(), 'e2e-artifacts', 'screenshots');
  mkdirSync(directory, { recursive: true });
  const file = join(directory, `${name}.png`);
  await page.screenshot({ path: file, fullPage: true });
  return file;
}
