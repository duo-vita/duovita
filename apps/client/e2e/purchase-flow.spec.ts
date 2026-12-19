import { expect, test } from '@playwright/test';
import { MockApi } from '@duovita/api-client/testing';
import { installMockApi, loginAs, openFirstWorld, saveScreenshot } from './fixtures';

test.describe('shared purchase flow', () => {
  test.setTimeout(120_000);
  test('two sessions propose and confirm one purchase with exactly one debit', async ({ browser }) => {
    const api = new MockApi();
    const aliceContext = await browser.newContext({ locale: 'ru-RU', serviceWorkers: 'block' });
    const bobContext = await browser.newContext({ locale: 'ru-RU', serviceWorkers: 'block' });
    const alice = await aliceContext.newPage();
    const bob = await bobContext.newPage();
    await installMockApi(alice, api);
    await installMockApi(bob, api);

    await loginAs(alice, 'alice');
    await openFirstWorld(alice);
    await loginAs(bob, 'bob');
    await openFirstWorld(bob);

    // Alice proposes 2 × flowers (240 DV) — a proposal must not debit.
    const flowersCard = alice.locator('ul > li', { hasText: 'Цветы' }).first();
    await flowersCard.getByRole('button', { name: 'Предложить: Цветы' }).click();
    const dialog = alice.getByRole('dialog');
    await expect(dialog).toBeVisible();
    await dialog.getByLabel('Количество').fill('2');
    await dialog.getByRole('button', { name: 'Предложить покупку' }).click();

    await expect(alice.getByText('Предложение отправлено партнёру')).toBeVisible();
    await expect(alice.getByText(/1\s000\sDV/)).toBeVisible();
    await saveScreenshot(alice, '05-proposal-created');

    const proposeCall = api.calls.find((call) => call.method === 'POST' && call.url.endsWith('/purchases'));
    expect(proposeCall?.headers['idempotency-key']).toMatch(/^[\w-]{8,128}$/);
    expect(api.state.world.budget).toBe(1000);
    expect(api.state.world.version).toBe(2);

    // Bob refreshes (no live hub in the mocked environment) and confirms.
    await bob.getByRole('button', { name: 'Обновить данные' }).click();
    const confirmButton = bob.getByRole('button', { name: 'Подтвердить покупку: Цветы' });
    await expect(confirmButton).toBeVisible();
    await confirmButton.click();
    await expect(bob.getByText('Покупка подтверждена')).toBeVisible();
    await expect(bob.getByText(/760\sDV/)).toBeVisible();
    await saveScreenshot(bob, '06-purchase-confirmed');

    const confirmCall = api.calls.find((call) => call.url.includes('/confirm'));
    expect(confirmCall?.headers['idempotency-key']).toMatch(/^[\w-]{8,128}$/);

    // Alice refreshes and sees the same single debit.
    await alice.getByRole('button', { name: 'Обновить данные' }).click();
    await expect(alice.getByText(/760\sDV/)).toBeVisible();
    await expect(alice.getByText('Подтверждено', { exact: true })).toBeVisible();

    expect(api.state.world.budget).toBe(760);
    expect(api.state.purchases).toHaveLength(1);
    expect(api.state.purchases[0]?.status).toBe('confirmed');
    expect(api.state.world.version).toBe(3);

    await aliceContext.close();
    await bobContext.close();
  });

  test('a participant cannot confirm their own proposal', async ({ page }) => {
    const api = new MockApi();
    await installMockApi(page, api);
    await loginAs(page, 'alice');
    await openFirstWorld(page);

    const flowersCard = page.locator('ul > li', { hasText: 'Цветы' }).first();
    await flowersCard.getByRole('button', { name: 'Предложить: Цветы' }).click();
    const dialog = page.getByRole('dialog');
    await dialog.getByRole('button', { name: 'Предложить покупку' }).click();
    await expect(page.getByText('Предложение отправлено партнёру')).toBeVisible();

    await expect(page.getByRole('button', { name: /^Подтвердить покупку/ })).toHaveCount(0);
    await expect(page.getByText('Вы предложили')).toBeVisible();
    await saveScreenshot(page, '07-own-proposal-no-confirm');
  });
});
