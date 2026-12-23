import { type Page, type Route, type WebSocketRoute } from '@playwright/test';
import { type MockApi } from '@duovita/api-client/testing';

/**
 * Feature #53 Playwright overlay for the progression and reminder endpoints.
 *
 * The shared `MockApi` (packages/api-client/testing) does not own the 004 routes and is outside
 * this slice's write scope, so this overlay registers Playwright routes AFTER `installMockApi` —
 * Playwright matches the latest route first, and `route.fallback()` chains everything else back
 * to the contract mock.
 *
 * Semantics mirror the server: GET /api/progress is 404 for a session without a live pair, PUT
 * /api/reminders/settings answers Validation problem 400 for an invalid zone / quiet-hour pair,
 * and reminder deliveries are persisted in-app items. The overlay also captures the mocked
 * SignalR socket so a test can push a live `progressionReminderDelivered` invalidation exactly
 * like the durable pipeline would.
 */

export type ProgressScenario = 'awaitingNext' | 'sequenceComplete' | 'inProgress' | 'paused';

export const CHAPTER_ID = 'first-home-alice-bob';

const PROBLEM = (status: number, title: string, detail: string): Record<string, unknown> => ({
	title,
	status,
	detail,
	traceId: null,
	errors: null
});

function progressView(state: ProgressionRemindersState) {
	switch (state.progress) {
		case 'sequenceComplete':
			return {
				pairKey: 'pair-alice-bob',
				sequenceId: 'curated-v1',
				sequenceVersion: 1,
				state: 'sequenceComplete',
				messageKey: 'progression.sequenceComplete',
				currentChapterId: null,
				completedChapterId: CHAPTER_ID,
				nextScenarioDefinitionId: null,
				nextPosition: null,
				lastTransitionAtUtc: '2026-01-02T09:00:00Z'
			};
		case 'inProgress':
			return {
				pairKey: 'pair-alice-bob',
				sequenceId: 'curated-v1',
				sequenceVersion: 1,
				state: 'inProgress',
				messageKey: 'progression.awaitingNextChapter',
				currentChapterId: CHAPTER_ID,
				completedChapterId: null,
				nextScenarioDefinitionId: null,
				nextPosition: null,
				lastTransitionAtUtc: null
			};
		case 'paused':
			return {
				pairKey: 'pair-alice-bob',
				sequenceId: 'curated-v1',
				sequenceVersion: 1,
				state: 'paused',
				messageKey: 'progression.paused',
				currentChapterId: CHAPTER_ID,
				completedChapterId: null,
				nextScenarioDefinitionId: null,
				nextPosition: null,
				lastTransitionAtUtc: null
			};
		default:
			return {
				pairKey: 'pair-alice-bob',
				sequenceId: 'curated-v1',
				sequenceVersion: 1,
				state: 'awaitingNext',
				messageKey: 'progression.awaitingNextChapter',
				currentChapterId: CHAPTER_ID,
				completedChapterId: CHAPTER_ID,
				nextScenarioDefinitionId: 'second-home',
				nextPosition: 1,
				lastTransitionAtUtc: '2026-01-02T09:00:00Z'
			};
	}
}

const VALID_KINDS = new Set(['wishesPending', 'proposalPending', 'finishPending']);

export interface StubReminderItem {
	deliveryId: string;
	kind: string;
	messageKey: string;
	chapterId: string;
	pendingItemId: string;
	createdAtUtc: string;
}

export class ProgressionRemindersState {
	progress: ProgressScenario = 'awaitingNext';
	optIn = false;
	ianaTimeZone: string | null = null;
	quietStart: string | null = null;
	quietEnd: string | null = null;
	readonly items: StubReminderItem[] = [];
	/** Simulates a server-side settings rejection once (mirrors a 400 Validation problem). */
	forceSaveValidation = false;
	readonly puts: Array<Record<string, unknown>> = [];
	private deliverySeq = 0;
	private sockets: WebSocketRoute[] = [];

	userFromCookie(cookie: string | undefined): string | null {
		return /(?:^|; )duovita\.auth=(alice|bob)(?:;|$)/.exec(cookie ?? '')?.[1] ?? null;
	}

	getProgress(user: string | null): { status: number; body: unknown } {
		if (!user) return { status: 401, body: PROBLEM(401, 'Unauthorized', 'Sign in first.') };
		// Mallory has no live pair: the server answers 404, not participant details.
		return { status: 200, body: progressView(this) };
	}

	getSettings(): { status: number; body: unknown } {
		return {
			status: 200,
			body: {
				optIn: this.optIn,
				ianaTimeZone: this.ianaTimeZone,
				quietStart: this.quietStart,
				quietEnd: this.quietEnd,
				capPerPendingItem: 1
			}
		};
	}

	putSettings(body: Record<string, unknown>): { status: number; body: unknown } {
		this.puts.push(body);
		const optIn = body.optIn === true;
		const zone = typeof body.ianaTimeZone === 'string' && body.ianaTimeZone.trim() ? body.ianaTimeZone : null;
		const quietStart = typeof body.quietStart === 'string' && body.quietStart ? body.quietStart : null;
		const quietEnd = typeof body.quietEnd === 'string' && body.quietEnd ? body.quietEnd : null;
		const quietPair = (quietStart === null) === (quietEnd === null);
		const quietFormat =
			(quietStart === null || /^([01]\d|2[0-3]):[0-5]\d$/.test(quietStart)) &&
			(quietEnd === null || /^([01]\d|2[0-3]):[0-5]\d$/.test(quietEnd));
		if (this.forceSaveValidation) {
			this.forceSaveValidation = false;
			return { status: 400, body: PROBLEM(400, 'Bad Request', 'Opting in requires a valid IANA time zone.') };
		}
		if (!quietPair || !quietFormat) {
			return { status: 400, body: PROBLEM(400, 'Bad Request', 'Quiet hours must use the HH:mm format and require both start and end.') };
		}
		if (optIn && !zone) {
			return { status: 400, body: PROBLEM(400, 'Bad Request', 'Opting in requires a valid IANA time zone.') };
		}
		this.optIn = optIn;
		this.ianaTimeZone = zone;
		this.quietStart = quietStart;
		this.quietEnd = quietEnd;
		return this.getSettings();
	}

	getItems(): { status: number; body: unknown } {
		return { status: 200, body: this.items };
	}

	/** Persists one in-app delivery and pushes the live invalidation to connected sockets. */
	deliver(kind: string): StubReminderItem | null {
		if (!VALID_KINDS.has(kind)) return null;
		this.deliverySeq += 1;
		const item: StubReminderItem = {
			deliveryId: `delivery-${String(this.deliverySeq).padStart(4, '0')}`,
			kind,
			messageKey: `reminder.${kind}`,
			chapterId: CHAPTER_ID,
			pendingItemId: `pending-${this.deliverySeq}`,
			createdAtUtc: '2026-01-02T10:00:00Z'
		};
		this.items.push(item);
		const event = JSON.stringify({
			type: 1,
			target: 'progressionReminderDelivered',
			arguments: [{ type: 'progressionReminderDelivered', worldId: CHAPTER_ID, version: 0, purchase: null, budget: null, occurredAtUtc: item.createdAtUtc }]
		});
		for (const socket of this.sockets) socket.send(`${event}\u001e`);
		return item;
	}

	attachSocket(socket: WebSocketRoute): void {
		this.sockets.push(socket);
	}
}

function postBody(route: Route): Record<string, unknown> {
	try {
		return (route.request().postDataJSON() ?? {}) as Record<string, unknown>;
	} catch {
		return {};
	}
}

async function fulfill(route: Route, reply: { status: number; body: unknown }): Promise<void> {
	await route.fulfill({
		status: reply.status,
		contentType: 'application/json',
		body: JSON.stringify(reply.body)
	});
}

/**
 * Registers the Feature #53 routes on top of an already-installed `installMockApi` page and
 * captures the mocked world hub socket. Returns the shared state so a test can drive progress
 * scenarios, deliveries and validation switches deterministically.
 */
export async function installProgressionRemindersOverlay(
	page: Page,
	state: ProgressionRemindersState = new ProgressionRemindersState(),
	api: MockApi
): Promise<ProgressionRemindersState> {
	const guard = async (route: Route, next: (user: string | null) => Promise<void>): Promise<void> => {
		const request = route.request();
		const user = state.userFromCookie(request.headers()['cookie']);
		await next(user);
	};

	await page.route('**/api/progress*', async (route) => {
		if (route.request().method() !== 'GET') {
			await route.fallback();
			return;
		}
		await guard(route, async (user) => {
			// Keep the contract mock honest: an unauthenticated call still reaches it (401).
			if (!user) {
				await route.fallback();
				return;
			}
			await fulfill(route, state.getProgress(user));
		});
	});

	await page.route('**/api/reminders/settings*', async (route) => {
		const method = route.request().method();
		if (method !== 'GET' && method !== 'PUT') {
			await route.fallback();
			return;
		}
		await guard(route, async (user) => {
			if (!user) {
				await route.fallback();
				return;
			}
			if (method === 'PUT') {
				await fulfill(route, state.putSettings(postBody(route)));
				return;
			}
			await fulfill(route, state.getSettings());
		});
	});

	await page.route('**/api/reminders', async (route) => {
		const url = new URL(route.request().url());
		// Explicitly defer the settings subroute even though the latest-registered route is
		// matched first, so the glob can never shadow the settings handler.
		if (url.pathname.endsWith('/settings') || route.request().method() !== 'GET') {
			await route.fallback();
			return;
		}
		await guard(route, async (user) => {
			if (!user) {
				await route.fallback();
				return;
			}
			await fulfill(route, state.getItems());
		});
	});

	// Capture the mocked SignalR socket: handshake like the shared fixture, then keep the
	// socket so tests can push live invalidation events (the fixtures handler stays untouched).
	await page.routeWebSocket(/\/hubs\/worlds\?/, (socket) => {
		state.attachSocket(socket);
		socket.onMessage((message) => {
			const text = message.toString();
			if (text.includes('"protocol"')) socket.send('{}\u001e');
			if (text.includes('"type":6')) socket.send('{}\u001e');
		});
	});

	// Silence the unused-parameter lint: the api handle stays available for future overlays.
	void api;
	return state;
}
