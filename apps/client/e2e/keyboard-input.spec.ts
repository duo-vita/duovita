import { expect, test, type Page } from '@playwright/test';
import { installMockApi, loginAs, openFirstWorld } from './fixtures';

/**
 * HIGH-4 / HIGH-3 / MEDIUM-1 regression coverage:
 * - the Phaser scene must never swallow keys that belong to inputs or to page scrolling;
 * - the proposal dialog must fit a 568x320 landscape viewport (reflow, WCAG 1.4.10);
 * - closing the dialog returns focus to the button that opened it.
 */
test.describe('keyboard, inputs and dialog reflow', () => {
  test.setTimeout(120_000);

  async function openProposal(page: Page) {
    const flowersCard = page.locator('ul > li', { hasText: 'Цветы' }).first();
    const trigger = flowersCard.getByRole('button', { name: 'Предложить: Цветы' });
    await trigger.click();
    const dialog = page.getByRole('dialog');
    await expect(dialog).toBeVisible();
    return { dialog, trigger };
  }

  test('page-level keys outside the game are not cancelled and still scroll the page', async ({ page }) => {
    await page.setViewportSize({ width: 800, height: 600 });
    await installMockApi(page);
    await loginAs(page, 'alice');
    await openFirstWorld(page);
    await expect(page.getByRole('application', { name: /2D-сцена квартиры/ })).toBeVisible();

    // Cancelled key events are what break scrolling: with the scene mounted, none of the
    // page-level navigation keys may be default-prevented on the document.
    const cancelled = await page.evaluate(() =>
      [' ', 'ArrowDown', 'ArrowUp', 'PageDown'].map((key) => {
        const event = new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true });
        document.body.dispatchEvent(event);
        return event.defaultPrevented;
      })
    );
    expect(cancelled).toEqual([false, false, false, false]);

    await page.locator('h1').click();
    await expect(page.getByRole('application', { name: /2D-сцена квартиры/ })).not.toBeFocused();
    const before = await page.evaluate(() => window.scrollY);
    await page.keyboard.press('ArrowDown');
    await page.keyboard.press('Space');
    await expect.poll(() => page.evaluate(() => window.scrollY)).toBeGreaterThan(before);
  });

  test('multi-word notes and arrow-key quantity edits work while the scene is mounted', async ({ page }) => {
    await installMockApi(page);
    await loginAs(page, 'alice');
    await openFirstWorld(page);
    await expect(page.getByRole('application', { name: /2D-сцена квартиры/ })).toBeVisible();

    const { dialog } = await openProposal(page);
    const note = dialog.getByLabel('Комментарий (необязательно)');
    await note.pressSequentially('Цветы на стол', { delay: 15 });
    await expect(note).toHaveValue('Цветы на стол');

    const quantity = dialog.getByLabel('Количество');
    await quantity.focus();
    await page.keyboard.press('ArrowUp');
    await expect(quantity).toHaveValue('2');
    await page.keyboard.press('ArrowDown');
    await expect(quantity).toHaveValue('1');

    await dialog.getByRole('button', { name: 'Предложить покупку' }).click();
    await expect(dialog).toBeHidden();
    // The purchase card shows the note verbatim (spaces preserved); the textarea (which also holds
    // the text while the dialog exits) is excluded by matching the "Комментарий:" prefix.
    await expect(page.getByText('Комментарий: Цветы на стол')).toBeVisible();
  });

  test('Escape closes the dialog and returns focus to the trigger', async ({ page }) => {
    await installMockApi(page);
    await loginAs(page, 'alice');
    await openFirstWorld(page);

    const { dialog, trigger } = await openProposal(page);
    await page.keyboard.press('Escape');
    await expect(dialog).toBeHidden();
    await expect(trigger).toBeFocused();
  });

  test('the dialog reflows inside a 568x320 landscape viewport', async ({ page }) => {
    await page.setViewportSize({ width: 568, height: 320 });
    await installMockApi(page);
    await loginAs(page, 'alice');
    await openFirstWorld(page);

    const { dialog } = await openProposal(page);
    const box = await dialog.boundingBox();
    expect(box).not.toBeNull();
    expect(box?.y).toBeGreaterThanOrEqual(0);
    expect(box?.y).toBeLessThanOrEqual(16);
    expect((box?.y ?? 0) + (box?.height ?? 0)).toBeLessThanOrEqual(320);

    const submit = dialog.getByRole('button', { name: 'Предложить покупку' });
    await submit.scrollIntoViewIfNeeded();
    await expect(submit).toBeInViewport();
    await submit.click();
    await expect(dialog).toBeHidden();
    await expect(page.getByText('Предложение отправлено партнёру')).toBeVisible();
  });
});
