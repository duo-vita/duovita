import AxeBuilder from '@axe-core/playwright';
import { expect, test } from '@playwright/test';
import { FIRST_HOME_CHAPTER_ID, MockApi } from '@duovita/api-client/testing';
import { installMockApi, loginAsLocale, openFirstHome } from './fixtures';

test.describe.configure({ timeout: 90_000 });

test('two contexts complete the first-home flow across RU/EN with recovery and reload', async ({ browser }) => {
	const api = new MockApi();
	api.cookieFallbackEnabled = false;
	const aliceContext = await browser.newContext({
		viewport: { width: 360, height: 800 },
		reducedMotion: 'reduce',
		locale: 'ru-RU'
	});
	const bobContext = await browser.newContext({
		viewport: { width: 1440, height: 900 },
		reducedMotion: 'reduce',
		locale: 'en-US'
	});
	const alice = await aliceContext.newPage();
	const bob = await bobContext.newPage();
	await installMockApi(alice, api);
	await installMockApi(bob, api);
	await loginAsLocale(alice, 'alice', 'ru');
	await loginAsLocale(bob, 'bob', 'en');

	await Promise.all([openFirstHome(alice, 'ru'), openFirstHome(bob, 'en')]);
	const aliceA11y = await new AxeBuilder({ page: alice }).withTags(['wcag2a', 'wcag2aa']).analyze();
	expect(aliceA11y.violations).toEqual([]);
	for (const button of await alice.locator('button:visible').all()) {
		const box = await button.boundingBox();
		expect(Math.round(box?.height ?? 0)).toBeGreaterThanOrEqual(44);
		expect(Math.round(box?.width ?? 0)).toBeGreaterThanOrEqual(44);
	}

	await alice.getByRole('button', { name: 'Осмотреть комнату' }).click();
	await expect(alice.locator('#chapter-room')).toBeFocused();
	await alice.getByRole('button', { name: 'Посмотреть каталог' }).click();
	await expect(alice.getByRole('heading', { name: 'Каталог предметов комнаты' })).toBeVisible();
	await expect(alice.getByRole('button', { name: /^Предложить:/ })).toHaveCount(0);
	await alice.getByRole('button', { name: 'Вернуться к прибытию' }).click();

	const chooseAlice = alice.getByRole('button', { name: 'Выбрать, что мне важно' });
	await chooseAlice.focus();
	await chooseAlice.press('Enter');
	await alice.getByRole('button', { name: 'Выбрать: Стол и кухня' }).click();
	api.unknownNextChapterResult = true;
	await alice.getByRole('button', { name: 'Отправить конфиденциально' }).click();
	await expect(alice.getByText('Ваши пожелания готовы')).toBeVisible();
	await alice.reload();
	await expect(alice.getByText('Ваши пожелания готовы')).toBeVisible();

	await bob.getByRole('button', { name: 'Refresh chapter' }).click();
	await bob.getByRole('button', { name: 'Choose what matters to you' }).click();
	await bob.getByRole('button', { name: 'Select Sofa for shared evenings' }).click();
	await bob.getByRole('button', { name: 'Submit privately' }).click();
	await expect(bob.getByText('Your wishes have been revealed to each other')).toBeVisible();
	await alice.getByRole('button', { name: 'Обновить главу' }).click();
	await expect(alice.getByText('Ваши пожелания теперь открыты друг другу')).toBeVisible();
	await expect(alice.getByText('Пожелания партнёра')).toBeVisible();

	await alice.getByRole('button', { name: 'Выбрать предмет для предложения' }).click();
	await bob.getByRole('button', { name: 'Choose an item to propose' }).click();
	await alice.getByRole('button', { name: 'Предложить: Стол и кухня' }).click();
	await expect(alice.getByText('По этому предложению ещё ничего не списано.')).toBeVisible();

	// Bob still has the pre-proposal expected version; the stale proposal is rejected safely and refetched.
	await bob.getByRole('button', { name: 'Propose Sofa for shared evenings' }).click();
	await expect(bob.getByText('The action did not complete. Try again; if the problem persists, share the technical details with support.')).toBeVisible();
	await expect(bob.getByRole('button', { name: 'Confirm purchase' })).toBeVisible();
	await bob.getByRole('button', { name: 'Confirm purchase' }).click();
	await alice.getByRole('button', { name: 'Обновить главу' }).click();
	await expect(alice.getByText(/800 DV/)).toBeVisible();
	await expect(alice.getByText('Стол и кухня').first()).toBeVisible();

	await alice.getByRole('button', { name: 'Предложить завершить' }).click();
	await bob.getByRole('button', { name: 'Refresh chapter' }).click();
	await expect(bob.getByRole('button', { name: 'Agree to finish' })).toBeVisible();
	await bob.getByRole('button', { name: 'Agree to finish' }).click();
	await alice.reload();
	await bob.reload();
	await expect(alice.getByRole('heading', { name: 'Ваш первый дом' })).toBeVisible();
	await expect(bob.getByRole('heading', { name: 'Your First Home' })).toBeVisible();
	await expect(alice.getByText(/800 DV/)).toBeVisible();

	await aliceContext.close();
	await bobContext.close();
});

test('chapter screens have no horizontal overflow at 360px (PM-57-02 regression)', async ({ page }) => {
	const api = new MockApi();
	await installMockApi(page, api);
	await page.setViewportSize({ width: 360, height: 800 });
	await loginAsLocale(page, 'alice', 'ru');
	await openFirstHome(page, 'ru');

	const overflow = async () =>
		await page.evaluate(() => document.documentElement.scrollWidth - window.innerWidth);

	// Arrival (header with refresh + pause + leave safety controls).
	expect(await overflow()).toBeLessThanOrEqual(0);

	// Private wish editor.
	await page.getByRole('button', { name: 'Выбрать, что мне важно' }).click();
	await expect(page.getByRole('heading', { name: 'Что вам хотелось бы видеть дома?' })).toBeVisible();
	expect(await overflow()).toBeLessThanOrEqual(0);

	// Waiting state after submitting.
	await page.getByRole('button', { name: 'Выбрать: Стол и кухня' }).click();
	await page.getByRole('button', { name: 'Отправить конфиденциально' }).click();
	await expect(page.getByText('Ваши пожелания готовы')).toBeVisible();
	expect(await overflow()).toBeLessThanOrEqual(0);

	// Pause screen keeps safety controls visible without overflow.
	await page.getByRole('button', { name: 'Поставить на паузу' }).click();
	await expect(page.getByRole('heading', { name: 'Глава на паузе' })).toBeVisible();
	expect(await overflow()).toBeLessThanOrEqual(0);
	const leaveVisible = await page.getByRole('button', { name: 'Покинуть главу' }).first().isVisible();
	expect(leaveVisible).toBe(true);

	// EN waiting copy at the same viewport.
	await page.getByRole('button', { name: 'Вернуться в главу' }).click();
	await page.getByRole('button', { name: /EN/ }).click();
	expect(await overflow()).toBeLessThanOrEqual(0);
});
test('invitation token stays manual and never enters a navigation URL', async ({ page }) => {
	const api = new MockApi();
	await installMockApi(page, api);
	await loginAsLocale(page, 'alice', 'ru');
	await page.goto('/pair-invitations/synthetic-invitation?token=url-secret');

	const token = page.getByLabel('Одноразовый токен приглашения');
	await expect(token).toHaveAttribute('type', 'password');
	await expect(token).toHaveValue('');
	await token.fill('entered-secret');
	await page.getByRole('checkbox', { name: 'Я подтверждаю, что мне исполнилось 18 лет.' }).check();
	await page.getByRole('checkbox', { name: 'Я ознакомился(лась) с уведомлением о приватности синтетического демо.' }).check();
	const accepted = page.waitForRequest((request) => request.url().includes('/pair-invitations/synthetic-invitation/accept'));
	await page.getByRole('button', { name: 'Принять приглашение' }).click();
	const request = await accepted;
	expect(request.postDataJSON()).toMatchObject({ token: 'entered-secret' });
	await expect(page).toHaveURL(/\/chapters\/first-home-alice-bob$/);
	expect(page.url()).not.toContain('entered-secret');
});

test('pause and terminal leave remain explicit and produce no later chapter writes', async ({ page }) => {
	const api = new MockApi();
	await installMockApi(page, api);
	await loginAsLocale(page, 'alice', 'ru');
	await openFirstHome(page, 'ru');

	await page.getByRole('button', { name: 'Поставить на паузу' }).click();
	await expect(page.getByRole('heading', { name: 'Глава на паузе' })).toBeVisible();
	await page.getByRole('button', { name: 'Вернуться в главу' }).click();

	await page.getByRole('button', { name: 'Покинуть главу' }).first().click();
	await page.getByRole('dialog').getByRole('button', { name: 'Покинуть главу' }).click();
	await expect(page.getByRole('heading', { name: 'Вы покинули главу' })).toBeVisible();
	await expect.poll(() => api.calls.filter((call) => call.method !== 'GET' && call.url.includes(FIRST_HOME_CHAPTER_ID)).length).toBe(1);
});
