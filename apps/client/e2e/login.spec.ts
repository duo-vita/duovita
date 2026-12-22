import { expect, test } from '@playwright/test';
import { installMockApi, loginAs, openFirstWorld, saveScreenshot } from './fixtures';

test.describe('synthetic sign-in', () => {
  test('alice signs in and opens the shared world', async ({ page }) => {
    const api = await installMockApi(page);

    await page.goto('/login');
    await expect(page.getByRole('heading', { name: 'Вход в демо' })).toBeVisible();
    await expect(page.getByText('Пароли не нужны', { exact: false })).toBeVisible();
    await saveScreenshot(page, '01-login-ru');

    await loginAs(page, 'alice');
    await expect(page.getByRole('heading', { name: 'Ваши миры' })).toBeVisible();
    const firstWorld = page.getByText('demo-world-1').locator('..').locator('..');
    await expect(firstWorld).toBeVisible();
    await expect(firstWorld.getByText(/1\s000\sDV/)).toBeVisible();

    const loginCall = api.calls.find((call) => call.url.endsWith('/api/auth/login'));
    expect(loginCall?.body).toEqual({ userName: 'alice' });

    await openFirstWorld(page);
    await expect(page.getByText('Домашние дела')).toBeVisible();
    await saveScreenshot(page, '02-world-room-ru');
  });

  test('the outsider mallory gets a clear 403 state', async ({ page }) => {
    await installMockApi(page);
    await loginAs(page, 'mallory');
    await expect(page.getByText('Не удалось загрузить список миров')).toBeVisible();

    await page.goto('/worlds/demo-world-1');
    await expect(
      page.getByRole('heading', { level: 1, name: 'Нет доступа к этому миру (403)' })
    ).toBeVisible();
    await saveScreenshot(page, '03-world-forbidden');
  });

  test('an expired session redirects to login with a reason instead of silently', async ({ page }) => {
    await installMockApi(page);
    await loginAs(page, 'alice');
    await expect(page.getByRole('heading', { name: 'Ваши миры' })).toBeVisible();

    // Simulate the server-side session expiring: the session cookie disappears.
    await page.context().clearCookies();
    await page.goto('/worlds/demo-world-1');

    await expect(page).toHaveURL(/\/login$/);
    await expect(page.getByRole('status')).toContainText('Сессия истекла. Войдите снова, чтобы вернуться в мир.');
    await expect(page.getByRole('heading', { level: 1, name: 'Вход в демо' })).toBeVisible();

    // The login form is the retry: signing in again returns to the worlds list.
    await page.getByRole('button', { name: 'Продолжить' }).click();
    await expect(page.getByRole('heading', { name: 'Ваши миры' })).toBeVisible();
  });
});
