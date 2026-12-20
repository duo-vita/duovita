import { expect, test } from '@playwright/test';
import AxeBuilder from '@axe-core/playwright';
import { installMockApi, loginAs, openFirstWorld } from './fixtures';

test.describe('accessibility', () => {
  test.setTimeout(90_000);

  test('login and world room have no automatic WCAG A/AA violations', async ({ page }) => {
    await installMockApi(page);

    await page.goto('/login');
    const loginScan = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']).analyze();
    expect(loginScan.violations, JSON.stringify(loginScan.violations, null, 2)).toEqual([]);

    await loginAs(page, 'alice');
    await openFirstWorld(page);
    const roomScan = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']).analyze();
    expect(roomScan.violations, JSON.stringify(roomScan.violations, null, 2)).toEqual([]);
  });

  test('keyboard focus reaches the main controls', async ({ page }) => {
    await installMockApi(page);
    await page.goto('/login');

    // Parallel workers can leave the window without OS focus; make focus deterministic.
    await page.bringToFront();
    await page.evaluate(() => window.focus());

    // First tabbable element is the skip link, second is the brand button in the header.
    await page.keyboard.press('Tab');
    await expect(page.getByRole('link', { name: 'Перейти к содержанию' })).toBeFocused();

    await page.keyboard.press('Tab');
    await expect(page.getByRole('button', { name: 'DuoVita' })).toBeFocused();

    // Shift+Tab returns to the skip link, proving real navigation rather than a one-off focus.
    await page.keyboard.press('Shift+Tab');
    await expect(page.getByRole('link', { name: 'Перейти к содержанию' })).toBeFocused();
    await expect(page.getByRole('heading', { name: 'Вход в демо' })).toBeVisible();
  });

  for (const theme of ['light', 'dark'] as const) {
    test(`${theme} theme has no WCAG A/AA violations across desktop, narrow and landscape viewports`, async ({ page }) => {
      await installMockApi(page);
      // Seed the persisted theme before the app boots: Capacitor Preferences prefixes web keys
      // with "CapacitorStorage." and the index.html boot script reads the same key (no theme flash).
      await page.addInitScript(
        (value) => window.localStorage.setItem('CapacitorStorage.duovita.theme', value),
        theme
      );

      const viewports = [
        { width: 1280, height: 800 },
        { width: 390, height: 800 },
        { width: 360, height: 800 },
        { width: 568, height: 320 }
      ];

      await page.goto('/login');
      for (const viewport of viewports) {
        await page.setViewportSize(viewport);
        await expect(page.locator('html')).toHaveAttribute('data-theme', theme);
        const scan = await new AxeBuilder({ page })
          .withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa'])
          .analyze();
        expect(scan.violations, `${theme} login ${viewport.width}x${viewport.height}: ${JSON.stringify(scan.violations, null, 2)}`).toEqual([]);
      }

      await page.setViewportSize({ width: 1280, height: 800 });
      await loginAs(page, 'alice');
      await openFirstWorld(page);
      for (const viewport of viewports) {
        await page.setViewportSize(viewport);
        await expect(page.locator('html')).toHaveAttribute('data-theme', theme);
        const scan = await new AxeBuilder({ page })
          .withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa'])
          .analyze();
        expect(scan.violations, `${theme} world ${viewport.width}x${viewport.height}: ${JSON.stringify(scan.violations, null, 2)}`).toEqual([]);
      }
    });
  }
});
