import { expect, test, type Page } from '@playwright/test';
import { MockApi } from '@duovita/api-client/testing';
import { installMockApi, loginAsLocale, saveScreenshot } from './fixtures';
import {
	CHAPTER_ID,
	ProgressionRemindersState,
	installProgressionRemindersOverlay
} from './progression-reminders-mock';

test.describe.configure({ timeout: 90_000 });

/**
 * Feature #53 e2e (T011-T013) against the mock overlay — no live stack required. The suite is
 * serial by config (--workers=1) and must keep the sibling 003 chapter-messages specs green:
 * the overlay only ADDS routes for /api/progress and /api/reminders*.
 */

const RU = {
	worldsTitle: 'Ваши миры',
	progressionTitle: 'Прогресс истории',
	nextStep: 'Следующая глава вашей общей истории готова к началу',
	sequenceComplete: 'Запланированная последовательность глав завершена',
	continueChapter: 'Продолжить главу',
	reminderTitle: 'Напоминания',
	systemIdentity: 'Агент жизни (система)',
	wishesPending: 'выбрать пожелания для общего дома',
	remindersOff: 'Напоминания выключены',
	settingsLink: 'Настройки напоминаний',
	settingsTitle: 'Настройки напоминаний',
	intro: 'только по вашему явному согласию',
	optInLabel: 'Присылать мне напоминания',
	zoneLabel: 'Часовой пояс (IANA)',
	zonePlaceholder: 'Выберите часовой пояс',
	quietFrom: 'Тишина с',
	quietUntil: 'Тишина до',
	save: 'Сохранить',
	saved: 'Настройки сохранены.',
	savedOff: 'Напоминания выключены. Ваша история продолжается как обычно.',
	zoneError: 'Выберите действительный часовой пояс IANA.',
	quietError: 'Тишина задаётся двумя значениями'
} as const;

const EN = {
	worldsTitle: 'Your worlds',
	progressionTitle: 'Story progress',
	nextStep: 'The next chapter of your shared story is ready to begin',
	sequenceComplete: 'The planned sequence of chapters is complete',
	reminderTitle: 'Reminders',
	systemIdentity: 'Life Agent (system)',
	wishesPending: 'choose your wishes for the shared home',
	settingsTitle: 'Reminder settings',
	optInLabel: 'Send me reminders',
	zoneLabel: 'Time zone (IANA)',
	save: 'Save',
	saved: 'Settings saved.'
} as const;

async function openWorldsWithOverlay(
	page: Page,
	api: MockApi,
	state: ProgressionRemindersState,
	locale: 'ru' | 'en'
): Promise<void> {
	await installMockApi(page, api);
	await installProgressionRemindersOverlay(page, state, api);
	await loginAsLocale(page, 'alice', locale);
	await expect(page.getByRole('heading', { name: locale === 'ru' ? RU.worldsTitle : EN.worldsTitle })).toBeVisible();
}

async function noHorizontalOverflow(page: Page): Promise<void> {
	const overflow = await page.evaluate(
		() => document.documentElement.scrollWidth - window.innerWidth
	);
	expect(overflow).toBeLessThanOrEqual(0);
}

test('progress view renders the authoritative next step in both locales, then the neutral sequence-complete state', async ({ browser }) => {
	const api = new MockApi();
	const state = new ProgressionRemindersState();
	const ruContext = await browser.newContext({ locale: 'ru-RU', reducedMotion: 'reduce' });
	const enContext = await browser.newContext({ locale: 'en-US', reducedMotion: 'reduce' });
	const ruPage = await ruContext.newPage();
	const enPage = await enContext.newPage();
	await openWorldsWithOverlay(ruPage, api, state, 'ru');
	await openWorldsWithOverlay(enPage, api, state, 'en');

	// Both participants see the same authoritative next step (US1-1), localized, no urgency.
	await expect(ruPage.getByRole('heading', { name: RU.progressionTitle })).toBeVisible();
	await expect(enPage.getByRole('heading', { name: EN.progressionTitle })).toBeVisible();
	await expect(ruPage.getByText(RU.nextStep)).toBeVisible();
	await expect(enPage.getByText(EN.nextStep)).toBeVisible();
	expect(await ruPage.getByText(/секунд|осталось \d|до \d{2}:\d{2}:/).count()).toBe(0);

	await noHorizontalOverflow(ruPage);
	await saveScreenshot(ruPage, 'progression-next-step');

	// The curated sequence exhausts: both locales render the neutral sequence-complete state.
	state.progress = 'sequenceComplete';
	// A reload is the deterministic authoritative refetch in the mock harness.
	await ruPage.reload();
	await enPage.reload();
	await expect(ruPage.getByText(RU.sequenceComplete)).toBeVisible();
	await expect(enPage.getByText(EN.sequenceComplete)).toBeVisible();
	// No fabricated scenario: the progression panel itself offers no chapter action link for an
	// exhausted sequence (the worlds card below keeps its own continue entry point).
	await expect(ruPage.getByTestId('progression-panel').getByRole('link')).toHaveCount(0);

	await ruContext.close();
	await enContext.close();
});

test('reminder settings round-trip incl. server validation error, and opting out stays neutral', async ({ browser }) => {
	const api = new MockApi();
	const state = new ProgressionRemindersState();
	const context = await browser.newContext({ locale: 'ru-RU', reducedMotion: 'reduce' });
	const page = await context.newPage();
	await openWorldsWithOverlay(page, api, state, 'ru');

	// Entry point: the unobtrusive settings link on the reminders surface.
	await page.getByRole('link', { name: RU.settingsLink }).click();
	await expect(page.getByRole('heading', { name: RU.settingsTitle })).toBeVisible();
	await expect(page.getByText(RU.intro)).toBeVisible();

	// Default is OFF (FR-204): the toggle starts unchecked.
	const toggle = page.getByRole('checkbox', { name: RU.optInLabel });
	await expect(toggle).not.toBeChecked();

	// Round-trip: opt in with an IANA zone and quiet hours, then save.
	await toggle.check();
	await page.getByRole('combobox', { name: RU.zoneLabel }).selectOption('Europe/Moscow');
	await page.getByLabel(RU.quietFrom).fill('22:00');
	await page.getByLabel(RU.quietUntil).fill('07:00');
	await page.getByRole('button', { name: RU.save }).click();
	await expect(page.getByText(RU.saved)).toBeVisible();
	expect(state.puts).toEqual([
		{ optIn: true, ianaTimeZone: 'Europe/Moscow', quietStart: '22:00', quietEnd: '07:00' }
	]);

	// Server-side 400 (invalid zone scenario) maps to the localized neutral line, never the raw English detail.
	state.forceSaveValidation = true;
	await page.getByRole('button', { name: RU.save }).click();
	await expect(page.getByText(RU.zoneError)).toBeVisible();
	expect(page.getByText('Opting in requires a valid IANA time zone.')).toHaveCount(0);

	// Recovery: the same save succeeds after the transient rejection.
	await page.getByRole('button', { name: RU.save }).click();
	await expect(page.getByText(RU.saved)).toBeVisible();

	// Opting out is presented as a normal setting that never reads as failure (FR-211).
	await toggle.uncheck();
	await page.getByRole('button', { name: RU.save }).click();
	await expect(page.getByText(RU.savedOff)).toBeVisible();
	expect(state.puts.at(-1)).toMatchObject({ optIn: false });
	await saveScreenshot(page, 'reminder-settings-optout');

	await context.close();
});

test('in-app reminders render with the explicit system identity and disappear after opting out', async ({ browser }) => {
	const api = new MockApi();
	const state = new ProgressionRemindersState();
	const context = await browser.newContext({ locale: 'ru-RU', reducedMotion: 'reduce' });
	const page = await context.newPage();
	await openWorldsWithOverlay(page, api, state, 'ru');

	// Opted out by default: the surface shows the neutral off state, never penalty copy.
	await expect(page.getByText(RU.remindersOff)).toBeVisible();

	// Opt in through the real settings surface, then deliver one reminder live.
	await page.getByRole('link', { name: RU.settingsLink }).click();
	await page.getByRole('checkbox', { name: RU.optInLabel }).check();
	await page.getByRole('combobox', { name: RU.zoneLabel }).selectOption('Europe/Moscow');
	await page.getByRole('button', { name: RU.save }).click();
	await expect(page.getByText(RU.saved)).toBeVisible();
	await page.goBack();

	// The durable pipeline delivers one item AND pushes the live invalidation (FR-210).
	const delivered = state.deliver('wishesPending');
	expect(delivered).not.toBeNull();
	await expect(page.getByRole('heading', { name: RU.reminderTitle })).toBeVisible();
	await expect(page.getByText(RU.systemIdentity)).toBeVisible();
	await expect(page.getByText(RU.wishesPending)).toBeVisible();

	// The reminder is clearly the system speaking — no partner attribution inside the reminders
	// surface (participant names legitimately appear elsewhere, e.g. world cards and the header).
	expect(await page.getByTestId('reminders-panel').getByText(/Алиса|Боб|партнёр ждёт/i).count()).toBe(0);
	await noHorizontalOverflow(page);
	await saveScreenshot(page, 'reminder-system-identity');

	// Persisted rendering survives a reload (the delivery is in-app application state).
	await page.reload();
	await expect(page.getByText(RU.systemIdentity)).toBeVisible();
	await expect(page.getByText(RU.wishesPending)).toBeVisible();

	// Opting out hides the reminders again (opt-out stops the in-app surface, FR-204).
	await page.getByRole('link', { name: RU.settingsLink }).click();
	await page.getByRole('checkbox', { name: RU.optInLabel }).uncheck();
	await page.getByRole('button', { name: RU.save }).click();
	await expect(page.getByText(RU.savedOff)).toBeVisible();
	await page.goto('/');
	await expect(page.getByText(RU.remindersOff)).toBeVisible();
	expect(await page.getByText(RU.systemIdentity).count()).toBe(0);

	await context.close();
});

test('progression and reminder surfaces are keyboard accessible (axe, 360px viewport)', async ({ browser }) => {
	const { AxeBuilder } = await import('@axe-core/playwright');
	const api = new MockApi();
	const state = new ProgressionRemindersState();
	const context = await browser.newContext({ locale: 'ru-RU', reducedMotion: 'reduce', viewport: { width: 360, height: 800 } });
	const page = await context.newPage();
	await openWorldsWithOverlay(page, api, state, 'ru');

	state.optIn = true;
	state.ianaTimeZone = 'Europe/Moscow';
	state.items.push({
		deliveryId: 'delivery-seed',
		kind: 'proposalPending',
		messageKey: 'reminder.proposalPending',
		chapterId: CHAPTER_ID,
		pendingItemId: 'pending-seed',
		createdAtUtc: '2026-01-02T10:00:00Z'
	});
	await page.reload();

	await expect(page.getByRole('heading', { name: RU.reminderTitle })).toBeVisible();
	await noHorizontalOverflow(page);

	// Keyboard path into the settings surface.
	await page.getByRole('link', { name: RU.settingsLink }).focus();
	await page.keyboard.press('Enter');
	await expect(page.getByRole('heading', { name: RU.settingsTitle })).toBeVisible();
	await expect(page.getByRole('checkbox', { name: RU.optInLabel })).toBeChecked();

	const a11y = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa']).analyze();
	expect(a11y.violations).toEqual([]);

	await context.close();
});
