import { expect, test } from '@playwright/test';
import { loginAs, openFirstWorld } from './fixtures';

/**
 * HIGH-7: the only e2e that exercises the REAL API instead of the route mock.
 *
 * Opt-in; never runs in the default suite and never touches real data (synthetic alice/bob only):
 *
 *   docker compose up -d --build            # Compose stack, web front on http://127.0.0.1:8080
 *   LIVE_SMOKE=1 VITE_API_PROXY_TARGET=http://127.0.0.1:8080 pnpm --filter @duovita/client e2e live-api-smoke
 *
 * `vite preview` proxies /api and /hubs to VITE_API_PROXY_TARGET (same origin, so the HttpOnly
 * session cookie works). State is relative (before/after) because the real database persists
 * between runs. Mocked specs keep covering the UI states deterministically.
 */
const live = process.env.LIVE_SMOKE === '1';

test.skip(!live, 'Opt-in live smoke: set LIVE_SMOKE=1 and VITE_API_PROXY_TARGET to the Compose web front.');

interface WorldSnapshot {
  worldId: string;
  version: number;
  budget: number;
  inventory: Array<{ itemId: string; quantity: number }>;
}

interface PurchaseSnapshot {
  purchaseId: string;
  itemId: string;
  quantity: number;
  totalCost: number;
  status: string;
  note: string | null;
}

test.describe('live API smoke (real backend, no route mocks)', () => {
  test.setTimeout(120_000);

  test('health, auth, world and catalog respond per the approved contract', async ({ request }) => {
    const health = await request.get('/api/health');
    expect(health.status()).toBe(200);
    expect((await health.json()).status).toBe('ok');

    const anonymous = await request.get('/api/auth/me');
    expect(anonymous.status()).toBe(401);

    const login = await request.post('/api/auth/login', { data: { userName: 'alice' } });
    expect(login.status()).toBe(204);
    const me = await request.get('/api/auth/me');
    expect(me.status()).toBe(200);
    expect(await me.json()).toMatchObject({ userName: 'alice', isAuthenticated: true });

    const worlds = await request.get('/api/worlds');
    expect(worlds.status()).toBe(200);
    // Alice is a member of the legacy world and the seeded first-home chapter world;
    // outsiders (mallory below) must not see either chapter entry.
    expect(await worlds.json()).toEqual([
      expect.objectContaining({ worldId: 'demo-world-1', scenarioId: null }),
      expect.objectContaining({ worldId: 'first-home-alice-bob', scenarioId: 'first-home' })
    ]);

    const catalog = await request.get('/api/catalog');
    expect(catalog.status()).toBe(200);
    expect((await catalog.json()).items.map((item: { itemId: string }) => item.itemId)).toContain('flowers');

    const outsider = await request.post('/api/auth/login', { data: { userName: 'mallory' } });
    expect(outsider.status()).toBe(204);
    const forbidden = await request.get('/api/worlds/demo-world-1');
    expect(forbidden.status()).toBe(403);
  });

  test('two sessions propose and confirm one purchase through the UI with exactly one debit', async ({ browser }) => {
    const aliceContext = await browser.newContext({ locale: 'ru-RU', serviceWorkers: 'block' });
    const bobContext = await browser.newContext({ locale: 'ru-RU', serviceWorkers: 'block' });
    const alice = await aliceContext.newPage();
    const bob = await bobContext.newPage();

    await loginAs(alice, 'alice');
    await loginAs(bob, 'bob');
    const before = (await (await alice.request.get('/api/worlds/demo-world-1')).json()) as WorldSnapshot;
    expect(before.worldId).toBe('demo-world-1');

    // Alice proposes 1 x flowers with a run-unique note so the proposal can be located deterministically.
    const marker = `live-smoke-${Date.now()}`;
    await openFirstWorld(alice);
    // The persisted real world may already list flowers in the inventory, so address the catalog
    // button by its unique accessible name instead of "the first li containing Цветы".
    await alice.getByRole('button', { name: 'Предложить: Цветы' }).click();
    const dialog = alice.getByRole('dialog');
    await dialog.getByLabel('Комментарий (необязательно)').fill(marker);
    await dialog.getByRole('button', { name: 'Предложить покупку' }).click();
    await expect(alice.getByText('Предложение отправлено партнёру')).toBeVisible();

    const proposed = ((await (await alice.request.get('/api/worlds/demo-world-1/purchases')).json()) as PurchaseSnapshot[]).find(
      (purchase) => purchase.note === marker
    );
    expect(proposed, 'the real API must list the new proposal').toMatchObject({ itemId: 'flowers', status: 'proposed' });
    const afterPropose = (await (await alice.request.get('/api/worlds/demo-world-1')).json()) as WorldSnapshot;
    expect(afterPropose.budget).toBe(before.budget);
    expect(afterPropose.version).toBe(before.version + 1);

    // Bob confirms from his own session: exactly one debit and one inventory merge.
    await openFirstWorld(bob);
    // Locate the proposal card by its run-unique note, then confirm from that card.
    const proposalCard = bob.locator('li').filter({ hasText: marker }).filter({ has: bob.getByRole('button', { name: 'Подтвердить покупку: Цветы' }) }).first();
    await expect(proposalCard).toBeVisible();
    await proposalCard.getByRole('button', { name: 'Подтвердить покупку: Цветы' }).click();
    await expect(bob.getByText('Покупка подтверждена')).toBeVisible();

    const confirmed = ((await (await alice.request.get('/api/worlds/demo-world-1/purchases')).json()) as PurchaseSnapshot[]).find(
      (purchase) => purchase.purchaseId === proposed?.purchaseId
    );
    expect(confirmed?.status).toBe('confirmed');
    const afterConfirm = (await (await alice.request.get('/api/worlds/demo-world-1')).json()) as WorldSnapshot;
    expect(afterConfirm.budget).toBe(before.budget - (proposed?.totalCost ?? 0));
    expect(afterConfirm.version).toBe(before.version + 2);
    expect(afterConfirm.inventory.find((entry) => entry.itemId === 'flowers')?.quantity).toBe(
      (before.inventory.find((entry) => entry.itemId === 'flowers')?.quantity ?? 0) + 1
    );

    await alice.getByRole('button', { name: 'Обновить данные' }).click();
    await expect(alice.getByText(new RegExp(`${afterConfirm.budget}\\sDV`)).first()).toBeVisible();

    await aliceContext.close();
    await bobContext.close();
  });
});
