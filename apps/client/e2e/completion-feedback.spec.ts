import { expect, test, type Page } from '@playwright/test';
import { MockApi } from '@duovita/api-client/testing';
import { installMockApi, loginAsLocale, saveScreenshot } from './fixtures';
import { CompletionFeedbackState, installCompletionFeedbackOverlay } from './completion-feedback-mock';

test.describe.configure({ timeout: 90_000 });

/**
 * Feature #54 e2e (T012 client slice) against the mock overlay — no live stack required.
 * The suite is serial by runner invocation (--workers=1) and must keep the sibling 003/004
 * specs green: the overlay only ADDS the PUT /api/chapters/{id}/feedback route.
 *
 * Privacy invariants asserted here (FR-302): the wire sees only PUTs, each ack reflects the
 * caller's own state, and no surface ever shows the other participant's answer.
 */

const RU = {
	completionTitle: 'Ваш первый дом',
	feedbackTitle: 'Хотите ещё одну главу?',
	again: 'Хочу ещё главу',
	notNow: 'Пока нет',
	skip: 'Пропустить',
	recorded: 'Спасибо, ответ записан.',
	changed: 'Ответ обновлён: учитывается последний выбранный вариант.',
	skipNote: 'Хорошо — без ответа',
	closed: 'Ответы для этой главы уже закрыты — это ни на что не влияет.',
	unavailable: 'Сейчас ответ недоступен. Это не влияет на вашу главу.'
} as const;

const EN = {
	completionTitle: 'Your First Home',
	feedbackTitle: 'Would you play another chapter?',
	again: "I'd play another chapter",
	notNow: 'Not now',
	skip: 'Skip',
	recorded: 'Thanks — your answer is recorded.',
	changed: 'Answer updated: the latest choice is the one that counts.'
} as const;

const CHAPTER_URL = '/chapters/first-home-alice-bob';

/** Pre-completes the shared chapter state so navigation lands directly on the recap. */
function completeChapter(api: MockApi): void {
	const chapter = api.chapter;
	chapter.submitWishes({
		actor: 'alice',
		expectedVersion: chapter.view('alice')!.version,
		idempotencyKey: 'e2e-alice-wishes',
		selectionIds: [],
		reserveBudget: true,
		reasons: {},
		draftVersion: 1
	});
	chapter.submitWishes({
		actor: 'bob',
		expectedVersion: chapter.view('bob')!.version,
		idempotencyKey: 'e2e-bob-wishes',
		selectionIds: [],
		reserveBudget: true,
		reasons: {},
		draftVersion: 1
	});
	chapter.requestFinish({ actor: 'alice', expectedVersion: chapter.view('alice')!.version, idempotencyKey: 'e2e-finish' });
	chapter.agreeFinish({ actor: 'bob', expectedVersion: chapter.view('bob')!.version, idempotencyKey: 'e2e-agree' });
}

async function openCompletionScreen(
	page: Page,
	api: MockApi,
	state: CompletionFeedbackState,
	locale: 'ru' | 'en'
): Promise<void> {
	await installMockApi(page, api);
	await installCompletionFeedbackOverlay(page, state, api);
	await loginAsLocale(page, locale === 'ru' ? 'alice' : 'bob', locale);
	await page.goto(CHAPTER_URL);
	await expect(page.getByRole('heading', { name: locale === 'ru' ? RU.completionTitle : EN.completionTitle })).toBeVisible();
	await expect(page.getByTestId('completion-feedback').getByRole('heading', { name: locale === 'ru' ? RU.feedbackTitle : EN.feedbackTitle })).toBeVisible();
}

async function noHorizontalOverflow(page: Page): Promise<void> {
	const overflow = await page.evaluate(
		() => document.documentElement.scrollWidth - window.innerWidth
	);
	expect(overflow).toBeLessThanOrEqual(0);
}

function feedback(page: Page) {
	return page.getByTestId('completion-feedback');
}

test('completion feedback is optional, private and changeable in both locales; latest answer wins', async ({ browser }) => {
	const api = new MockApi();
	completeChapter(api);
	const state = new CompletionFeedbackState();
	const ruContext = await browser.newContext({ locale: 'ru-RU', reducedMotion: 'reduce' });
	const enContext = await browser.newContext({ locale: 'en-US', reducedMotion: 'reduce' });
	const ruPage = await ruContext.newPage();
	const enPage = await enContext.newPage();
	await openCompletionScreen(ruPage, api, state, 'ru');
	await openCompletionScreen(enPage, api, state, 'en');

	// Exactly the three approved choices, localized, nothing pre-selected.
	for (const page of [ruPage, enPage]) {
		const locale = page === ruPage ? RU : EN;
		await expect(feedback(page).getByRole('button', { name: locale.again })).toBeVisible();
		await expect(feedback(page).getByRole('button', { name: locale.notNow })).toBeVisible();
		await expect(feedback(page).getByRole('button', { name: locale.skip })).toBeVisible();
		await expect(feedback(page).getByRole('button', { pressed: true })).toHaveCount(0);
	}

	// Alice answers "another chapter" and sees her own neutral recorded state.
	await feedback(ruPage).getByRole('button', { name: RU.again }).click();
	await expect(feedback(ruPage).getByText(RU.recorded)).toBeVisible();
	expect(state.requests.filter((request) => request.method === 'PUT' && request.user === 'alice')).toHaveLength(1);
	expect(state.requests.at(-1)?.body).toMatchObject({ choice: 'another_chapter' });
	expect(state.answers.get('alice')).toBe('another_chapter');
	await noHorizontalOverflow(ruPage);
	await saveScreenshot(ruPage, 'completion-feedback-recorded-ru');

	// Bob (EN) sees no trace of Alice's answer: his own control is untouched and unselected.
	await expect(feedback(enPage).getByRole('button', { pressed: true })).toHaveCount(0);
	await expect(feedback(enPage).getByText(EN.recorded)).toHaveCount(0);
	await expect(feedback(enPage).getByText(RU.recorded)).toHaveCount(0);

	// Changing the answer resubmits and the latest choice wins on the wire.
	await feedback(ruPage).getByRole('button', { name: RU.notNow }).click();
	await expect(feedback(ruPage).getByText(RU.changed)).toBeVisible();
	expect(state.answers.get('alice')).toBe('not_now');
	const alicePuts = state.requests.filter((request) => request.method === 'PUT' && request.user === 'alice');
	expect(alicePuts).toHaveLength(2);
	expect(alicePuts.at(-1)?.body).toMatchObject({ choice: 'not_now' });

	// Bob answers in English; his ack reflects only his own state.
	await feedback(enPage).getByRole('button', { name: EN.again }).click();
	await expect(feedback(enPage).getByText(EN.recorded)).toBeVisible();
	const bobPuts = state.requests.filter((request) => request.method === 'PUT' && request.user === 'bob');
	expect(bobPuts).toHaveLength(1);
	expect(bobPuts.at(-1)?.body).toMatchObject({ choice: 'another_chapter' });

	// Privacy on the wire: ONLY PUTs ever hit the feedback endpoint — there is no read path,
	// so no client code can fetch (or show) the other participant's answer.
	expect(state.requests.every((request) => request.method === 'PUT')).toBe(true);
	await noHorizontalOverflow(enPage);
	await saveScreenshot(enPage, 'completion-feedback-recorded-en');

	await ruContext.close();
	await enContext.close();
});

test('skip records nothing, stays neutral and never blocks the participant', async ({ browser }) => {
	const api = new MockApi();
	completeChapter(api);
	const state = new CompletionFeedbackState();
	const context = await browser.newContext({ locale: 'ru-RU', reducedMotion: 'reduce' });
	const page = await context.newPage();
	await openCompletionScreen(page, api, state, 'ru');

	// Explicit Skip: no PUT, no answer row, neutral confirmation without guilt copy.
	await feedback(page).getByRole('button', { name: RU.skip }).click();
	await expect(feedback(page).getByText(RU.skipNote)).toBeVisible();
	expect(state.requests.filter((request) => request.method === 'PUT')).toHaveLength(0);
	expect(state.answers.size).toBe(0);

	// Non-blocking: the participant can still answer on the same screen afterwards.
	await feedback(page).getByRole('button', { name: RU.again }).click();
	await expect(feedback(page).getByText(RU.recorded)).toBeVisible();
	expect(state.requests.filter((request) => request.method === 'PUT' && request.user === 'alice')).toHaveLength(1);
	await saveScreenshot(page, 'completion-feedback-skip');

	await context.close();
});

test('closed (409) and contact-prevented (403) feedback render neutral localized states in both locales', async ({ browser }) => {
	const api = new MockApi();
	completeChapter(api);
	const state = new CompletionFeedbackState();
	const ruContext = await browser.newContext({ locale: 'ru-RU', reducedMotion: 'reduce' });
	const enContext = await browser.newContext({ locale: 'en-US', reducedMotion: 'reduce' });
	const ruPage = await ruContext.newPage();
	const enPage = await enContext.newPage();
	await openCompletionScreen(ruPage, api, state, 'ru');
	await openCompletionScreen(enPage, api, state, 'en');

	// Retention closed: the server 409 retires the control with one neutral localized line.
	state.retentionClosed = true;
	await feedback(ruPage).getByRole('button', { name: RU.again }).click();
	await expect(feedback(ruPage).getByText(RU.closed)).toBeVisible();
	await expect(feedback(ruPage).getByRole('button')).toHaveCount(0);
	expect(await feedback(ruPage).getByText('Feedback retention has closed for this chapter.').count()).toBe(0);

	await feedback(enPage).getByRole('button', { name: EN.again }).click();
	await expect(feedback(enPage).getByText(/Answers for this chapter are closed/)).toBeVisible();
	await expect(feedback(enPage).getByRole('button')).toHaveCount(0);

	// Contact prevention: the neutral unavailable line, never the raw problem detail.
	state.retentionClosed = false;
	state.contactPrevented = true;
	await ruPage.reload();
	await enPage.reload();
	await expect(feedback(ruPage).getByRole('button', { name: RU.again })).toBeVisible();
	await feedback(ruPage).getByRole('button', { name: RU.again }).click();
	await expect(feedback(ruPage).getByText(RU.unavailable)).toBeVisible();
	await expect(feedback(ruPage).getByRole('button')).toHaveCount(0);
	expect(await feedback(ruPage).getByText('Contact is prevented for this chapter.').count()).toBe(0);

	await feedback(enPage).getByRole('button', { name: EN.again }).click();
	await expect(feedback(enPage).getByText('Feedback is unavailable right now. This does not affect your chapter.')).toBeVisible();
	await expect(feedback(enPage).getByRole('button')).toHaveCount(0);

	await ruContext.close();
	await enContext.close();
});
