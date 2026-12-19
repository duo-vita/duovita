import { expect, test } from '@playwright/test';
import { installMockApi, saveScreenshot } from './fixtures';

test.describe('RU/EN switch', () => {
  test('switches the interface to English and persists the choice after reload', async ({ page }) => {
    await installMockApi(page);

    await page.goto('/login');
    await expect(page.getByRole('heading', { name: 'Вход в демо' })).toBeVisible();
    await expect(page.locator('html')).toHaveAttribute('lang', 'ru');

    await page.getByRole('button', { name: 'EN — English' }).click();
    await expect(page.getByRole('heading', { name: 'Demo sign-in' })).toBeVisible();
    await expect(page.locator('html')).toHaveAttribute('lang', 'en');
    await saveScreenshot(page, '04-login-en');

    await page.reload();
    await expect(page.getByRole('heading', { name: 'Demo sign-in' })).toBeVisible();
    await expect(page.locator('html')).toHaveAttribute('lang', 'en');
  });

  test('switches back to Russian without losing the session screen', async ({ page }) => {
    await installMockApi(page);
    await page.goto('/login');
    await page.getByRole('button', { name: 'EN — English' }).click();
    await expect(page.getByRole('heading', { name: 'Demo sign-in' })).toBeVisible();

    await page.getByRole('button', { name: 'RU — Русский' }).click();
    await expect(page.getByRole('heading', { name: 'Вход в демо' })).toBeVisible();
    await expect(page.locator('html')).toHaveAttribute('lang', 'ru');
  });
});
