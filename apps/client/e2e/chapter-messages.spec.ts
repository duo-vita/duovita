import AxeBuilder from '@axe-core/playwright';
import { expect, test, type Page } from '@playwright/test';
import { MockApi } from '@duovita/api-client/testing';
import { installMockApi, loginAsLocale, openFirstHome, saveScreenshot } from './fixtures';
import { ChapterCommunicationState, installChapterCommunicationOverlay } from './chapter-messages-mock';

test.describe.configure({ timeout: 90_000 });

const RU = {
	panelHeading: 'Сообщения главы',
	panelEmpty: 'Сообщений пока нет',
	refreshHistory: 'Обновить историю',
	refreshChapter: 'Обновить главу',
	composer: 'Новое сообщение',
	send: 'Отправить',
	counterInitial: '0 из 600 символов',
	counterOverLimit: '601 из 600 символов — сократите сообщение',
	reportFromMessage: /Сообщить о сообщении от/,
	reportOpen: 'Сообщить о проблеме',
	reportTitle: 'Сообщить о проблеме',
	reasonHarassment: 'Недоброжелательные или оскорбительные сообщения',
	reasonSpam: 'Спам и реклама',
	messageRef: 'Приложить сообщение №1',
	submitReport: 'Отправить отчёт',
	ackTitle: 'Отчёт отправлен',
	ackClose: 'Понятно',
	reportRateLimited: 'Слишком много отчётов за короткое время. Попробуйте позже.',
	sendValidationError: 'Сообщение не отправлено: проверьте длину',
	messagingUnavailable: 'Обмен сообщениями в этой главе больше недоступен.',
	blockButton: 'Заблокировать партнёра',
	blockTitle: 'Заблокировать контакт?',
	blockConfirm: 'Заблокировать',
	contactPrevented: 'Эта глава недоступна этой учётной записи (403)'
} as const;

async function openChapterWithCommunication(page: Page, api: MockApi, state: ChapterCommunicationState, locale: 'ru' | 'en', user: 'alice' | 'bob'): Promise<void> {
	await installMockApi(page, api);
	await installChapterCommunicationOverlay(page, state, api);
	await loginAsLocale(page, user, locale);
	await openFirstHome(page, locale);
}

async function messageOrderSeqs(page: Page): Promise<number[]> {
	return page.evaluate(() =>
		Array.from(document.querySelectorAll('#chapter-messages ol li')).map(
			(item) => Number((item as HTMLElement).dataset.seq ?? 0)
		)
	);
}

test('two contexts exchange chapter messages; reload reconstructs the same ordered history', async ({ browser }) => {
	const api = new MockApi();
	const state = new ChapterCommunicationState();
	const aliceContext = await browser.newContext({ locale: 'ru-RU', reducedMotion: 'reduce' });
	const bobContext = await browser.newContext({ locale: 'ru-RU', reducedMotion: 'reduce' });
	const alice = await aliceContext.newPage();
	const bob = await bobContext.newPage();
	await openChapterWithCommunication(alice, api, state, 'ru', 'alice');
	await openChapterWithCommunication(bob, api, state, 'ru', 'bob');

	// Both start from the same neutral empty state.
	await expect(alice.getByRole('heading', { name: RU.panelHeading })).toBeVisible();
	await expect(bob.getByText(RU.panelEmpty)).toBeVisible();
	await expect(alice.getByText(RU.counterInitial)).toBeVisible();

	// Alice writes the first message through the composer (submit form, not Enter-only).
	await alice.getByLabel(RU.composer).fill('Привет из главы');
	await alice.getByRole('button', { name: RU.send }).click();
	await expect(alice.getByRole('region', { name: 'История сообщений' }).getByText('Привет из главы')).toBeVisible();
	await expect(alice.getByLabel(RU.composer)).toHaveValue('');

	// No content path exists on the wire: the event is invalidation-only and carries no body (FR-109).
	const wireBodies = state.messages.map((message) => message.body);
	expect(wireBodies).toEqual(['Привет из главы']);

	// Bob reconciles the private history through the authorized GET.
	await bob.getByRole('button', { name: RU.refreshHistory }).click();
	await expect(bob.getByRole('region', { name: 'История сообщений' }).getByText('Привет из главы')).toBeVisible();

	// Bob replies; Alice reconciles and sees the authoritative ascending order.
	await bob.getByLabel(RU.composer).fill('Привет, отвечаю!');
	await bob.getByRole('button', { name: RU.send }).click();
	await expect(bob.getByRole('region', { name: 'История сообщений' }).getByText('Привет, отвечаю!')).toBeVisible();
	await alice.getByRole('button', { name: RU.refreshHistory }).click();
	await expect(alice.getByRole('region', { name: 'История сообщений' }).getByText('Привет, отвечаю!')).toBeVisible();
	expect(await messageOrderSeqs(alice)).toEqual([1, 2]);
	expect(await messageOrderSeqs(bob)).toEqual([1, 2]);

	// Reload reconstructs the same history from the server (FR-104) — no client-only history.
	await alice.reload();
	const aliceHistory = alice.getByRole('region', { name: 'История сообщений' });
	await expect(alice.getByRole('heading', { name: RU.panelHeading })).toBeVisible();
	await expect(aliceHistory.getByText('Привет из главы')).toBeVisible();
	await expect(aliceHistory.getByText('Привет, отвечаю!')).toBeVisible();
	expect(await messageOrderSeqs(alice)).toEqual([1, 2]);

	// FR-114 negative assertions: no read receipts, presence timestamps or typing indicators.
	expect(await alice.getByText(/прочитано|печатает|был\(а\) в сети/i).count()).toBe(0);

	// Accessibility of the new communication surface (same gate as the 002 flows).
	const a11y = await new AxeBuilder({ page: alice }).withTags(['wcag2a', 'wcag2aa']).analyze();
	expect(a11y.violations).toEqual([]);

	await saveScreenshot(alice, 'chapter-messages-exchange');
	await aliceContext.close();
	await bobContext.close();
});

test('composer enforces the 600-character contract and surfaces server rejections locally', async ({ browser }) => {
	const api = new MockApi();
	const state = new ChapterCommunicationState();
	const context = await browser.newContext({ locale: 'ru-RU', reducedMotion: 'reduce' });
	const alice = await context.newPage();
	await openChapterWithCommunication(alice, api, state, 'ru', 'alice');

	await expect(alice.getByRole('heading', { name: RU.panelHeading })).toBeVisible();

	// Over-limit drafts are visible through the counter and cannot be submitted (FR-102).
	await alice.getByLabel(RU.composer).fill('а'.repeat(601));
	await expect(alice.getByText(RU.counterOverLimit)).toBeVisible();
	await expect(alice.getByRole('button', { name: RU.send })).toBeDisabled();

	// Whitespace-only drafts stay disabled.
	await alice.getByLabel(RU.composer).fill('   ');
	await expect(alice.getByRole('button', { name: RU.send })).toBeDisabled();

	// Disallowed-content classes are decided by the server; the UI explains neutrally (FR-103).
	await alice.getByLabel(RU.composer).fill('Смотри http://spam.example');
	await alice.getByRole('button', { name: RU.send }).click();
	await expect(alice.getByText(RU.sendValidationError)).toBeVisible();
	expect(state.messages).toHaveLength(0);

	// A valid message still goes through after the rejection.
	await alice.getByLabel(RU.composer).fill('Нормальное сообщение');
	await alice.getByRole('button', { name: RU.send }).click();
	await expect(alice.getByRole('region', { name: 'История сообщений' }).getByText('Нормальное сообщение')).toBeVisible();
	await expect(state.messages).toHaveLength(1);

	await context.close();
});

test('report flow acknowledges the reporter and rate-limits neutrally (keyboard accessible)', async ({ browser }) => {
	const api = new MockApi();
	const state = new ChapterCommunicationState();
	const context = await browser.newContext({ locale: 'ru-RU', reducedMotion: 'reduce' });
	const alice = await context.newPage();
	await openChapterWithCommunication(alice, api, state, 'ru', 'alice');

	// Seed one message so the message-context entry point exists.
	await alice.getByLabel(RU.composer).fill('Сообщение для отчёта');
	await alice.getByRole('button', { name: RU.send }).click();
	await expect(alice.getByRole('region', { name: 'История сообщений' }).getByText('Сообщение для отчёта')).toBeVisible();

	// Keyboard path: focus the per-message report control and activate it with Enter.
	const messageReport = alice.getByRole('button', { name: RU.reportFromMessage });
	await messageReport.focus();
	await messageReport.press('Enter');
	const dialog = alice.getByRole('dialog', { name: RU.reportTitle });
	await expect(dialog).toBeVisible();
	await dialog.getByRole('radio', { name: RU.reasonHarassment }).check();
	await dialog.getByRole('checkbox', { name: RU.messageRef }).check();
	await dialog.getByRole('button', { name: RU.submitReport }).click();
	// The accessible name of the dialog becomes the ack title once the server acknowledged.
	const ackDialog = alice.getByRole('dialog', { name: RU.ackTitle });
	await expect(ackDialog).toBeVisible();
	await ackDialog.getByRole('button', { name: RU.ackClose }).click();

	// Rate limiting (409) is explained without blame and without disabling the flow forever.
	state.rateLimitReports = true;
	await alice.getByRole('button', { name: RU.reportOpen }).click();
	const secondDialog = alice.getByRole('dialog', { name: RU.reportTitle });
	await secondDialog.getByRole('radio', { name: RU.reasonSpam }).check();
	await secondDialog.getByRole('button', { name: RU.submitReport }).click();
	await expect(secondDialog.getByText(RU.reportRateLimited)).toBeVisible();
	await alice.keyboard.press('Escape');

	await saveScreenshot(alice, 'chapter-messages-report-ack');
	await context.close();
});

test('block applies terminal contact prevention and both sides see the neutral state', async ({ browser }) => {
	const api = new MockApi();
	const state = new ChapterCommunicationState();
	const aliceContext = await browser.newContext({ locale: 'ru-RU', reducedMotion: 'reduce' });
	const bobContext = await browser.newContext({ locale: 'ru-RU', reducedMotion: 'reduce' });
	const alice = await aliceContext.newPage();
	const bob = await bobContext.newPage();
	await openChapterWithCommunication(alice, api, state, 'ru', 'alice');
	await openChapterWithCommunication(bob, api, state, 'ru', 'bob');

	// Alice blocks through the explicit safety dialog.
	await alice.getByRole('button', { name: RU.blockButton }).click();
	const blockDialog = alice.getByRole('dialog', { name: RU.blockTitle });
	await expect(blockDialog).toBeVisible();
	await blockDialog.getByRole('button', { name: RU.blockConfirm }).click();

	// The authoritative chapter read is now 403 for BOTH participants: neutral state, no details.
	await expect(alice.getByText(RU.contactPrevented)).toBeVisible();

	// Bob first reconciles only the private history: the panel itself reports the neutral end
	// of messaging without revealing anything about the other side.
	await bob.getByRole('button', { name: RU.refreshHistory }).click();
	await expect(bob.getByText(RU.messagingUnavailable)).toBeVisible();
	await expect(bob.getByLabel(RU.composer)).toHaveCount(0);

	// Then the chapter-level refresh surfaces the neutral contact-prevented state.
	await bob.getByRole('button', { name: RU.refreshChapter }).click();
	await expect(bob.getByText(RU.contactPrevented)).toBeVisible();

	// Nothing was persisted after the block: the message count stays frozen.
	const messagesAfter = state.messages.length;
	await bob.reload();
	await expect(bob.getByText(RU.contactPrevented)).toBeVisible();
	expect(state.messages).toHaveLength(messagesAfter);

	await saveScreenshot(alice, 'chapter-messages-contact-prevented');
	await aliceContext.close();
	await bobContext.close();
});

test('chapter communication has no horizontal overflow at 360px (PM-57-02 regression pattern)', async ({ page }) => {
	const api = new MockApi();
	const state = new ChapterCommunicationState();
	await page.setViewportSize({ width: 360, height: 800 });
	await openChapterWithCommunication(page, api, state, 'ru', 'alice');

	const overflow = async () =>
		await page.evaluate(() => document.documentElement.scrollWidth - window.innerWidth);

	// Panel with empty state, composer and counter.
	await expect(page.getByRole('heading', { name: RU.panelHeading })).toBeVisible();
	expect(await overflow()).toBeLessThanOrEqual(0);

	// With messages and an in-progress draft.
	await page.getByLabel(RU.composer).fill('Сообщение на узком экране');
	await page.getByRole('button', { name: RU.send }).click();
	await expect(page.getByRole('region', { name: 'История сообщений' }).getByText('Сообщение на узком экране')).toBeVisible();
	expect(await overflow()).toBeLessThanOrEqual(0);

	// Report dialog at the same viewport.
	await page.getByRole('button', { name: RU.reportOpen }).click();
	const dialog = page.getByRole('dialog', { name: RU.reportTitle });
	await expect(dialog).toBeVisible();
	expect(await overflow()).toBeLessThanOrEqual(0);
	await page.keyboard.press('Escape');

	// Safety menu with the block control.
	await expect(page.getByRole('button', { name: RU.blockButton })).toBeVisible();
	expect(await overflow()).toBeLessThanOrEqual(0);
});
